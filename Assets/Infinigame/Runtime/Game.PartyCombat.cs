using System;
using System.Collections.Generic;
using System.Linq;
using Infinigame.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Infinigame
{
    public partial class Game
    {
        sealed class Encounter
        {
            public readonly List<Foe> foes;
            public readonly List<Bolt> bolts;
            public Encounter(List<Foe> foes = null, List<Bolt> bolts = null)
            {
                this.foes = foes ?? new List<Foe>();
                this.bolts = bolts ?? new List<Bolt>();
            }
        }
        readonly Dictionary<int, Encounter> away = new Dictionary<int, Encounter>();
        readonly float[,] recoveries = new float[NearbyLink.Places, Combat.Arms.Length + Combat.Guns.Length];
        readonly float[] batteries = new float[NearbyLink.Places], chargedAt = new float[NearbyLink.Places], sweepUntil = new float[NearbyLink.Places];
        readonly float[] patrolAt = new float[NearbyLink.Places];
        readonly List<Strike> partyStrikes = new List<Strike>();
        Unity.Mathematics.Random partyRandom = new Unity.Mathematics.Random(371921);
        int encounterWorld = -1;
        readonly bool[] creditChanged = new bool[NearbyLink.Places];
        readonly LineRenderer[] shotTrails = new LineRenderer[NearbyLink.Places * 6];
        readonly float[] trailEnds = new float[NearbyLink.Places * 6], lastTrace = new float[NearbyLink.Places];
        [Serializable] class ShotTrace { public int seat, world, slot; public float3 from, to, otherPort, otherHit; public float3[] sweep; public Bolt[] bolts; }
        public void ShareShot(int seat, int slot, float3 from, float3 to, float3 otherPort = default, float3 otherHit = default, float3[] sweep = null, int firstBolt = -1)
        {
            if (!link.Hosting || link.Count == 0) return;
            var gun = slot < Combat.Arms.Length ? Combat.Arms[slot] : Combat.Guns[slot - Combat.Arms.Length];
            if (gun.beam)
            {
                if (Time.time < lastTrace[seat]) return;
                lastTrace[seat] = Time.time + 0.07f;
            }
            var trace = new ShotTrace { seat = seat, slot = slot, world = CombatWorld, from = from, to = to, otherPort = otherPort, otherHit = otherHit, sweep = sweep };
            if (firstBolt >= 0 && firstBolt < Battle.Bolts.Count)
            {
                trace.bolts = new Bolt[Battle.Bolts.Count - firstBolt];
                Battle.Bolts.CopyTo(firstBolt, trace.bolts, 0, trace.bolts.Length);
            }
            if (seat != 0) ShowShot(trace);
            for (int i = 1; i < pilots.Length; i++)
                if ((i != seat || trace.bolts != null) && pilots[i]?.world == trace.world && math.distancesq(pilots[i].at, from) < 4000f * 4000f) Send(i, 'V', trace);
        }
        void ShowShot(ShotTrace trace)
        {
            if (trace.world != System.Reference || (uint)trace.seat >= pilots.Length || (uint)trace.slot >= recoveries.GetLength(1)) return;
            bool flying = trace.slot >= Combat.Arms.Length;
            var gun = flying ? Combat.Guns[trace.slot - Combat.Arms.Length] : Combat.Arms[trace.slot];
            if (guest && trace.bolts != null)
            {
                // A shot can start and finish between snapshots. Preserve wire order if a frame is queued.
                if (latest?.world == trace.world) latest.bolts = latest.bolts.Concat(trace.bolts).ToArray();
                else Battle.Bolts.AddRange(trace.bolts);
            }
            if (trace.seat != link.Seat && !gun.beam) Sounds.Shot(gun.voice, 0.45f / (1 + math.distancesq(Player.Position, trace.from) / 2500));
            if (!gun.rail && !gun.beam && !gun.sweep) return;
            int count = gun.sweep ? math.min(6, trace.sweep?.Length ?? 0) : math.any(trace.otherPort != 0) ? 2 : 1;
            for (int i = 0; i < count; i++)
            {
                int index = trace.seat * 6 + i;
                ref var line = ref shotTrails[index];
                if (line == null)
                {
                    line = new GameObject("Expedition weapon trail").AddComponent<LineRenderer>();
                    line.transform.SetParent(transform, false); line.positionCount = 2;
                }
                Battle.StyleRay(line, gun, flying);
                line.SetPosition(0, (gun.sweep || i == 0 ? trace.from : trace.otherPort) - System.Anchor);
                line.SetPosition(1, (gun.sweep ? trace.sweep[i] : i == 0 ? trace.to : trace.otherHit) - System.Anchor);
                line.enabled = true; trailEnds[index] = Time.time + (gun.sweep ? 0.25f : 0.12f);
            }
        }

        [Serializable] struct Wreck { public int world; public Foe foe; }
        public void PartyWreck(Foe foe)
        {
            if (CombatWorld == System.Reference) Battle.ShowWreck(foe);
            if (link.Hosting)
                for (int i = 1; i < pilots.Length; i++)
                    if (pilots[i]?.world == CombatWorld && math.distancesq(pilots[i].at, foe.position) < 4000f * 4000f)
                        Send(i, 'X', new Wreck { world = CombatWorld, foe = foe });
        }

        public enum Impact { Sparks, Beam, Hit, Flesh, Explosion, Steam, Nuke, Shield, Crackle }
        [Serializable] struct StrikeEffect { public Impact kind; public int world; public float3 at, normal, velocity; public float size; }
        public void WeaponImpact(Impact kind, float3 at, float3 normal = default, float size = 1, float3 velocity = default)
        {
            var effect = new StrikeEffect { kind = kind, world = CombatWorld, at = at, normal = normal, size = size, velocity = velocity };
            ShowImpact(effect);
            if (link.Hosting)
                for (int i = 1; i < pilots.Length; i++)
                    if (pilots[i]?.world == effect.world && (kind == Impact.Nuke || math.distancesq(pilots[i].at, at) < 4000f * 4000f)) Send(i, 'I', effect);
        }
        void ShowImpact(StrikeEffect effect)
        {
            if (effect.world != System.Reference) return;
            switch (effect.kind)
            {
                case Impact.Nuke: Effects.Mushroom(effect.at, effect.normal, effect.size); Sounds.Nuke(); break;
                case Impact.Explosion: Effects.Explode(effect.at, effect.velocity, effect.size); break;
                case Impact.Steam: Effects.Steam(effect.at, effect.normal, effect.size); break;
                case Impact.Flesh: Effects.Flesh(effect.at, effect.normal, effect.size, effect.velocity); break;
                case Impact.Hit: Effects.Hit(effect.at, effect.normal, effect.size, effect.velocity); break;
                case Impact.Shield: Outpost.Flash(); break;
                case Impact.Crackle: Effects.Crackle(effect.at); break;
                default: Effects.Impact(effect.at, effect.normal, effect.size, effect.kind == Impact.Beam); break;
            }
        }
        public int CombatWorld => encounterWorld < 0 ? System.Reference : encounterWorld;

        Encounter EncounterAt(int world)
        {
            if (world == System.Reference) return new Encounter(Battle.Foes, Battle.Bolts);
            if (!away.TryGetValue(world, out var place)) away[world] = place = new Encounter();
            return place;
        }
        void ResetPartyMission()
        {
            save.missionReset++;
            Array.Clear(pilots, 0, pilots.Length);
            ClearEncounters();
        }
        void ClearEncounters()
        {
            away.Clear(); sentTerrain.Clear(); storeKill = false;
            Array.Clear(creditChanged, 0, creditChanged.Length);
            Array.Clear(recoveries, 0, recoveries.Length);
            Array.Clear(patrolAt, 0, patrolAt.Length);
        }
        public bool SwitchEncounter(int from, int to)
        {
            if (!link.Hosting && SavedParty == null) return false;
            away[from] = new Encounter(Battle.Foes, Battle.Bolts);
            if (!away.TryGetValue(to, out var place)) place = new Encounter();
            away.Remove(to);
            Battle.Foes = place.foes; Battle.Bolts = place.bolts;
            return true;
        }
        void InEncounter(int world, Action action)
        {
            if (world == System.Reference) { action(); return; }
            var place = EncounterAt(world);
            var local = (Battle.Foes, Battle.Bolts);
            encounterWorld = world;
            try { Battle.Foes = place.foes; Battle.Bolts = place.bolts; action(); }
            finally { (Battle.Foes, Battle.Bolts) = local; encounterWorld = -1; }
        }
        public Pilot NearerPilot(float3 from, float3 target)
        {
            if (!link.Hosting) return null;
            Pilot closest = null;
            float distance = math.distancesq(from, target);
            for (int i = 1; i < pilots.Length; i++)
            {
                var p = pilots[i];
                if (p == null || p.world != CombatWorld || p.idle) continue;
                float d = math.distancesq(p.at, from);
                if (d < distance) { closest = p; distance = d; }
            }
            return closest;
        }
        public (float3 position, float3 velocity) MissileTarget(float3 from)
        {
            float3 host = CombatWorld == System.Reference ? Player.Position : new float3(1e16f);
            var pilot = NearerPilot(from, host);
            return pilot == null ? (host, Player.Velocity) : (pilot.at, pilot.velocity);
        }
        public void RequestDemolition() { if (guest && link.Connected) link.Send(0, "A1"); }
        public void FireNearby(int slot, float3 muzzle, float3 aim, Weapon weapon)
        {
            if (!link.Connected || weapon.beam && Time.time < nextShot) return;
            if (weapon.beam) nextShot = Time.time + 0.09f;
            Send(0, 'P', LocalPilot());
            Send(0, 'S', new Shot { slot = slot, from = muzzle, aim = aim, world = System.Reference });
        }
        void RemoteShot(int seat, Pilot p, Shot shot)
        {
            if (shot == null || p.world != shot.world || shot.slot < 0 || shot.slot >= recoveries.GetLength(1) || p.flying != (shot.slot >= Combat.Arms.Length)
                || !math.all(math.isfinite(shot.from)) || !math.all(math.isfinite(shot.aim)) || math.abs(math.lengthsq(shot.aim) - 1) > 0.1f
                || math.distance(p.at, shot.from) > (p.flying ? 20 : 5) + math.min(120, math.length(p.velocity) * 0.35f)
                || Time.time < recoveries[seat, shot.slot]) return;
            var weapon = p.flying ? Combat.Guns[shot.slot - Combat.Arms.Length] : Combat.Arms[shot.slot];
            if (!Campaign.Has(save.kit, weapon.needs)) return;
            if (weapon.melee && !Campaign.Has(save.kit, Gear.Beams)) { weapon.damage = 18; weapon.blast = 0; }
            var perks = p.perks ??= new List<Perk>();
            weapon = Progression.Modify(weapon, perks, math.length(p.velocity));
            float period = weapon.beam ? 0.09f : weapon.sweep ? 0.24f : weapon.melee ? 0.07f : weapon.period;
            float now = Time.time;
            batteries[seat] = math.min(Suit.Capacity + 50 + Progression.EnergyBonus(perks),
                batteries[seat] + Suit.Recharge * Progression.ChargeRate(perks) * math.max(0, now - chargedAt[seat]));
            chargedAt[seat] = now;
            bool sweeping = weapon.sweep && sweepUntil[seat] > now;
            if (!sweeping && !Suit.Spend(ref batteries[seat], weapon.energy * (weapon.beam ? period : 1))) return;
            if (weapon.sweep && !sweeping) sweepUntil[seat] = now + 3;
            recoveries[seat, shot.slot] = now + (weapon.sweep && now + period >= sweepUntil[seat] ? weapon.period : period) * 0.85f / (1 + 0.12f * math.clamp(p.rateRank, 0, 20));
            weapon.damage *= 1 + 0.15f * math.clamp(p.damageRank, 0, 20);
            string id = crewBooks[seat].id;
            if (p.world == Outpost.World && math.distancesq(p.at, Outpost.Position) < 1500f * 1500f) crewBooks[seat].helpedStage = Stage;
            InEncounter(p.world, () =>
            {
                var body = System.Descriptor.bodies[p.world];
                float3 direction = math.normalize(shot.aim);
                partyStrikes.Clear();
                var second = p.flying && weapon.pellets == 2 ? shot.from + math.rotate(p.rotation, new float3(-2 * Models.WingPort.x, 0, 0)) : float3.zero;
                if (weapon.sweep)
                {
                    Combat.Sweep(Battle.Foes, body, shot.from, weapon.damage, Outpost.Shield, Outpost.Visible, partyStrikes, p.difficulty, id);
                    ShareShot(seat, shot.slot, shot.from, shot.from + direction, sweep: Battle.SweepRays(shot.from, direction, weapon.damage, true, partyStrikes));
                }
                else if (weapon.melee || weapon.rail || weapon.beam)
                {
                    float reach = weapon.melee ? 4.5f : weapon.rail ? 2000 : p.flying ? 3000 : 250;
                    float3 far = shot.from + direction * reach;
                    if (!Outpost.Visible(shot.from, far))
                    {
                        float lo = 0, hi = reach;
                        for (int i = 0; i < 16; i++)
                        {
                            float mid = (lo + hi) / 2;
                            if (Outpost.Visible(shot.from, shot.from + direction * mid)) lo = mid; else hi = mid;
                        }
                        reach = lo;
                        if (!Outpost.Shield.Blocks(shot.from, direction * hi, out _))
                            Outpost.Breach(shot.from + direction * hi, weapon.damage * (weapon.beam ? period : 1));
                    }
                    else if (weapon.melee) Outpost.PunchWall(shot.from, far, weapon.damage);
                    float3 hit = Combat.Ray(Battle.Foes, body, shot.from, direction, reach, weapon.damage * (weapon.beam ? period : 1),
                        weapon.rail, Outpost.Shield, partyStrikes, level: p.difficulty, weapon: weapon.needs, pilot: id);
                    float3 otherHit = default;
                    if (p.flying && weapon.pellets == 2)
                    {
                        float3 otherDirection = math.normalizesafe(hit - second, direction);
                        otherHit = Combat.Ray(Battle.Foes, body, second, otherDirection, Battle.WallRange(second, otherDirection, weapon.rail ? 2000 : 3000),
                            weapon.damage * (weapon.beam ? period : 1), weapon.rail, Outpost.Shield, partyStrikes, level: p.difficulty, weapon: weapon.needs, pilot: id);
                    }
                    ShareShot(seat, shot.slot, shot.from, hit, second, otherHit);
                    if (weapon.melee && Campaign.Has(save.kit, Gear.Beams)) WeaponImpact(Impact.Hit, hit, -direction, 2);
                    if (math.distance(shot.from, hit) < reach && math.length(hit) <= body.GroundRadius(math.normalizesafe(hit)) + 1)
                        GuestDig(id, p.world, hit, weapon.melee ? 1.4f : math.max(1.4f, weapon.blast));
                }
                else
                {
                    int before = Battle.Bolts.Count;
                    if (p.flying && weapon.pellets == 2)
                    {
                        weapon.pellets = 1;
                        Combat.Fire(weapon, second, direction, p.velocity, ref partyRandom, Battle.Bolts);
                    }
                    Combat.Fire(weapon, shot.from, direction, p.velocity, ref partyRandom, Battle.Bolts,
                        launchUp: weapon.needs == Gear.BackMissiles ? math.normalizesafe(p.at) : float3.zero);
                    for (int i = before; i < Battle.Bolts.Count; i++)
                    {
                        var bolt = Battle.Bolts[i]; bolt.pilot = id; bolt.difficulty = p.difficulty; Battle.Bolts[i] = bolt;
                    }
                    ShareShot(seat, shot.slot, shot.from, shot.from + direction, firstBolt: before);
                }
                foreach (var hit in partyStrikes) Battle.PresentStrike(hit, weapon, p.flying);
            });
        }
        void GuestDig(string id, int world, float3 point, float size)
        {
            if (Buried || !System.Bodies[world].Dig(point, size) || Feats == null) return;
            var book = save.guests?.Find(b => b.id == id);
            if (book == null) return;
            book.credit.Add(Feat.Groundbreaking);
            if (size * 2 >= 20) book.credit.Record(Feat.LeaveAMark);
            int seat = Array.IndexOf(crewBooks, book);
            if (seat > 0) Send(seat, 'C', book);
        }
        public void CreditGuest(Foe foe)
        {
            if (foe.friendly) return;
            var book = save.guests?.Find(b => b.id == foe.finisher);
            if (book == null) return;
            if (Stage >= Campaign.FirstBurrow) book.experience += foe.kind == FoeKind.Mind ? 35 : foe.kind == FoeKind.Raider ? 20 : 10;
            if (Feats != null) book.credit.Kill(foe.finishingWeapon, foe.kind == FoeKind.Raider && !foe.stationary, false);
            int seat = Array.IndexOf(crewBooks, book);
            if (seat > 0) creditChanged[seat] = true;
            storeKill = true;
        }
        bool storeKill;
        void SaveKills()
        {
            if (!storeKill) return;
            storeKill = false; Write();
            for (int i = 1; i < creditChanged.Length; i++)
            {
                if (creditChanged[i] && crewBooks[i] != null) Send(i, 'C', crewBooks[i]);
                creditChanged[i] = false;
            }
        }
        bool TookPart(int seat)
        {
            var pilot = pilots[seat];
            return pilot != null && !pilot.idle && (crewBooks[seat].helpedStage == Stage
                || pilot.world == System.Reference && math.distancesq(pilot.at, Player.Position) < 1500f * 1500f);
        }
        public void PartyObjective(Feat feat)
        {
            if (guest) return;
            Feats?.Record(feat);
            if (!link.Hosting || Feats == null) return;
            for (int i = 1; i < crewBooks.Length; i++)
            {
                var book = crewBooks[i]; var p = pilots[i];
                if (book == null || p == null || p.idle || book.credit.Count(feat) > 0) continue;
                if (!TookPart(i) && feat != Feat.DifferentSky) continue;
                book.credit.Record(feat); Send(i, 'C', book);
            }
        }
        public void HitNearbyPilots(List<Bolt> bolts, int world, float dt)
        {
            if (!link.Hosting) return;
            for (int j = bolts.Count - 1; j >= 0; j--)
            {
                var bolt = bolts[j];
                if (!bolt.hostile) continue;
                for (int i = 1; i < pilots.Length; i++)
                {
                    var p = pilots[i];
                    if (p == null || p.idle || p.world != world) continue;
                    float3 target = p.at + (p.flying ? float3.zero : math.normalizesafe(p.at));
                    if (Outpost.Shield.Blocks(bolt.position, bolt.velocity * dt, out _) || !Outpost.Visible(bolt.position, target)) continue;
                    if (!Combat.Crosses(bolt.position, (bolt.velocity - p.velocity) * dt, target, p.flying ? Combat.ShipRadius : Combat.PersonRadius)) continue;
                    HurtPilot(i, bolt.damage); bolts.RemoveAt(j); break;
                }
            }
        }
        public void CitadelCollapse()
        {
            if (!link.Hosting) return;
            for (int i = 1; i < pilots.Length; i++)
                if (pilots[i] is Pilot p && p.world == Outpost.World && Outpost.Rooms.InsideCitadel(Outpost.Local(p.at)))
                    HurtPilot(i, 10000);
        }
        void HurtPilot(int seat, float damage)
        {
            if (!GodMode) link.Send(seat, "D" + damage.ToString(global::System.Globalization.CultureInfo.InvariantCulture));
        }

        void TickOtherEncounters()
        {
            for (int i = 1; i < pilots.Length; i++)
            {
                var p = pilots[i];
                if (p == null || p.idle || p.world == System.Reference && math.distancesq(p.at, Player.Position) < 160 * 160) continue;
                InEncounter(p.world, () =>
                {
                    if (p.world == Outpost.World) { Outpost.SpawnGuards(); Outpost.UpdateDefences(); }
                    if (Stage < Campaign.FirstBurrow || Battle.quiet || Time.time < patrolAt[i]) return;
                    patrolAt[i] = Time.time + 20;
                    if (Battle.Foes.Count >= 96 || Battle.Foes.Any(f => math.distancesq(f.position, p.at) < 120 * 120)) return;
                    var body = System.Descriptor.bodies[p.world];
                    float3 at = p.at + math.rotate(p.rotation, new float3(9, 0, 70));
                    if (!p.flying && body.kind == BodyKind.Rock) at = math.normalizesafe(at) * (body.GroundRadius(math.normalizesafe(at)) + 2);
                    Battle.Add(p.flying ? FoeKind.Raider : FoeKind.Sentry, at);
                });
            }
            float dt = math.min(Time.deltaTime, 0.1f);
            foreach (var pair in away)
            {
                int world = pair.Key;
                if (!pilots.Any(p => p != null && p.world == world && !p.idle)) continue;
                InEncounter(world, () =>
                {
                    var body = System.Descriptor.bodies[world];
                    for (int j = Battle.Foes.Count - 1; j >= 0; j--)
                    {
                        var f = Battle.Foes[j];
                        if (f.health <= 0)
                        {
                            if (!string.IsNullOrEmpty(f.finisher))
                            {
                                War.Kill(Frontier.State(world, Frontier.Region(world, f.position)), f.kind == FoeKind.Raider);
                                CreditGuest(f);
                            }
                            PartyWreck(f); Outpost.Killed(f.kind, world); Battle.Foes.RemoveAt(j); continue;
                        }
                        var target = NearerPilot(f.position, new float3(1e16f));
                        if (target == null) continue;
                        float3 before = f.position;
                        if (Combat.Hunt(ref f, body, target.at, target.velocity, Threat, dt, out var bolt) && Outpost.Visible(f.position, target.at)) Battle.Bolts.Add(bolt);
                        if (f.kind == FoeKind.Sentry)
                        {
                            float3 up = math.normalizesafe(f.position);
                            f.position = up * (body.GroundRadius(up) + Combat.SentryHeight);
                            f.position = Outpost.Resolve(before, f.position, Combat.PersonRadius, out _);
                        }
                        Battle.Foes[j] = f;
                    }
                    partyStrikes.Clear();
                    for (int i = Battle.Bolts.Count - 1; i >= 0; i--) Battle.StopAtWall(i, dt);
                    HitNearbyPilots(Battle.Bolts, world, dt);
                    Combat.Step(Battle.Bolts, Battle.Foes, body, new float3(1e16f), float3.zero, 0, dt, partyStrikes, Outpost.Shield, Outpost.Visible, missileTarget: MissileTarget);
                    foreach (var strike in partyStrikes)
                    {
                        Battle.PresentStrike(strike, default, false);
                        if (strike.shield) continue;
                        if (strike.blast > 0) Outpost.Breach(strike.at, strike.blast * 4);
                        if (strike.ground)
                        {
                            float size = math.max(1.4f, strike.blast);
                            if (!string.IsNullOrEmpty(strike.pilot)) GuestDig(strike.pilot, world, strike.at, size);
                            else System.Bodies[world].Dig(strike.at, size);
                        }
                    }
                });
            }
        }
        void RespawnCrew()
        {
            if (guest && !link.Connected) { LeaveGuest(); return; }
            Dead = false; Player.health = Player.MaxHealth; Player.hull = Player.MaxHull; Player.energy = Player.MaxEnergy;
            Battle.Rearm(); Player.Spawn();
            if (guest && pilots[0] is Pilot host && host.world == System.Reference) Arrive(host);
            Resume();
        }
    }
}
