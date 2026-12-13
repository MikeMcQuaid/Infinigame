using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Infinigame.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Infinigame.Tests
{
    public partial class PlayTests
    {
        [Serializable] class Join { public int protocol = Game.Protocol, generator = Game.Generator; public string name = "Pilot", id = Guid.NewGuid().ToString("N"); }
        [Serializable] class Opening { public bool buried; public int hands, phase; public float elapsed; }
        [Serializable] class Welcome { public bool cheated, invulnerable; public int missionReset, mends, refits; public float3 hole, homeBerth, robot, robotFacing; public Opening recovery; public uint seed; public int stage, kit, depth, left; public Game.Pilot host, returning; public Moonfall fall; public Presence presence; public List<Ruin> ruins; public List<Colony> colonies; }
        [Serializable] class StoredParty { public Welcome party; }
        [Serializable] class Ground { public int world; public Blast[] marks; }
        [Serializable] class NetworkShot { public int slot, world; public float3 from, aim; }
        [Serializable] class View { public Opening recovery; public bool paused; public int world, stage, left; public double clock; public Game.Pilot[] pilots; public Foe[] foes; public Bolt[] bolts; public int[] doors; }
        static IEnumerator Exchange(NearbyLink socket, Func<bool> until)
        {
            float deadline = Time.realtimeSinceStartup + 15;
            while (!until() && Time.realtimeSinceStartup < deadline) { socket.Poll(); yield return null; }
            Assert.IsTrue(until(), "Timed out waiting for expedition message: " + socket.Error);
        }

        IEnumerator HostExpedition()
        {
            yield return Press(new Controls { menu = true });
            yield return Pick("Multiplayer");
            if (game.Page == "Player name")
            {
                CollectionAssert.DoesNotContain(game.Items, "Start hosting");
                yield return Press(new Controls { replaceText = "Skye", confirm = true });
            }
            Assert.False(game.InParty);
            yield return Pick("Start hosting");
            Assert.True(game.InParty);
        }

        [UnityTest]
        public IEnumerator PersonalEscortsStandDownWhenAGuestActuallyJoins()
        {
            game.Jump(Campaign.ThirdBurrow);
            yield return HostExpedition();
            Assert.IsTrue(game.Frontier.CanCallDogs);
            using var peer = new NearbyLink();
            peer.Join("127.0.0.1");
            yield return Exchange(peer, () => peer.Connected);
            peer.Send(0, "H" + JsonUtility.ToJson(new Join()));
            yield return Exchange(peer, () => game.HasCrewmate);
            Assert.IsFalse(game.Frontier.CanCallDogs);
            yield return null; yield return null;
            Assert.IsNull(game.Frontier.FollowingDog);
            game.Jump(Campaign.Tower + 1);
            yield return null; yield return null;
            Assert.IsNull(GameObject.Find("Fleet escort"));
            peer.Dispose();
            yield return Exchange(peer, () => !game.HasCrewmate);
            yield return Until(() => GameObject.Find("Fleet escort") != null);
        }

        [UnityTest]
        public IEnumerator NearbyHostAndGuestShareOneConfirmedName()
        {
            yield return Choose(Game.Settings);
            yield return Pick("Player name");
            yield return Press(new Controls { replaceText = "N" });
            yield return Press(new Controls { erase = true });
            Assert.AreEqual("", game.Items[0]);
            yield return Press(new Controls { replaceText = "Nova", confirm = true });
            yield return Pick("Back");
            yield return Pick("Multiplayer");
            yield return Pick("Player name");
            Assert.AreEqual("Player name", game.Page);
            Assert.AreEqual("Nova", game.Items[0]);
            yield return ReworkShot("multiplayer-player-name");
            Assert.False(game.InParty);
            yield return Press(new Controls { replaceText = "   ", confirm = true });
            Assert.AreEqual("Player name", game.Page);
            Assert.False(game.InParty);
            yield return Press(new Controls { replaceText = "Discarded" });
            yield return Press(new Controls { menu = true });
            Assert.AreEqual("Multiplayer", game.Page);
            Assert.False(game.InParty);
            yield return Pick("Player name");
            Assert.AreEqual("Nova", game.Items[0]);
            yield return Press(new Controls { replaceText = "Skye" });
            yield return Pick("Save");
            yield return Pick("Start hosting");
            Assert.True(game.InParty);
            Assert.False(game.Paused);
            yield return Choose("Multiplayer");
            yield return Pick("Stop hosting");
            yield return Pick("Back");
            yield return Pick("Quit to title");
            yield return Pick("Join multiplayer");
            Assert.AreEqual("Player name", game.Page);
            Assert.AreEqual("Skye", game.Items[0]);
        }

        [UnityTest]
        public IEnumerator NearbyHostChecksVersionsAndCreditsTheFinishingPilotsDifficulty()
        {
            yield return HostExpedition();
            using var client = new NearbyLink();
            string rejection = null;
            Welcome welcome = null;
            View view = null;
            Game.GuestBook book = null;
            client.Message += (_, text) => {
                if (text[0] == '!') rejection = text.Substring(1);
                if (text[0] == 'W') welcome = JsonUtility.FromJson<Welcome>(text.Substring(1));
                if (text[0] == 'F') view = JsonUtility.FromJson<View>(text.Substring(1));
                if (text[0] == 'C') book = JsonUtility.FromJson<Game.GuestBook>(text.Substring(1));
            };
            client.Join("127.0.0.1");
            yield return Exchange(client, () => client.Connected);
            client.Send(0, "H{\"protocol\":0,\"generator\":1}");
            yield return Exchange(client, () => rejection != null);
            StringAssert.Contains("Incompatible", rejection);
            string hello = "H" + JsonUtility.ToJson(new Join { name = "Guest" });
            client.Dispose();
            yield return null;
            client.Join("127.0.0.1");
            yield return Exchange(client, () => client.Connected);
            client.Send(0, hello);
            yield return Exchange(client, () => welcome != null);
            Assert.AreEqual(game.Seed, welcome.seed);
            Assert.AreEqual("Skye", welcome.host.name);
            // Use a position away from the mission shield so the test only measures the weapon.
            float3 up = math.normalizesafe(Player.Position);
            var pilot = new Game.Pilot { world = Solar.Reference, name = "Guest", at = Player.Position + up * 30, rotation = quaternion.identity, health = 48, hull = 65, difficulty = Difficulty.Creative };
            var target = Combat.Spawn(FoeKind.Drone, pilot.at + up * 2, -up, 1, 771u);
            target.health = target.maximumHealth = 9999; target.size = 1;
            game.Battle.Foes.Add(target);
            client.Send(0, "P" + JsonUtility.ToJson(pilot));
            client.Send(0, "S" + JsonUtility.ToJson(new NetworkShot { world = pilot.world, from = pilot.at, aim = up }));
            yield return Exchange(client, () => book?.experience > 0);
            Assert.AreEqual(Difficulty.Normal, game.Challenge);
            Assert.False(game.Battle.Foes.Any(f => f.seed == 771 && f.health > 0));
            Assert.AreEqual(1, game.Teammates.Count());
            yield return Press(new Controls { menu = true });
            yield return Exchange(client, () => view != null && view.paused);
            double frozen = Solar.Clock;
            yield return Seconds(0.3f);
            Assert.AreEqual(frozen, Solar.Clock, 0.001);
            client.Dispose();
            yield return Exchange(client, () => !game.Teammates.Any());
            book = null; client.Join("127.0.0.1");
            yield return Exchange(client, () => client.Connected);
            client.Send(0, hello);
            yield return Exchange(client, () => book != null);
            Assert.AreEqual(10, book.experience);
            Assert.AreEqual(pilot.at, welcome.returning.at);
            Assert.AreEqual(48, welcome.returning.health);
        }

        [UnityTest]
        public IEnumerator NearbyHostAppliesCheatsToEverySeat()
        {
            yield return HostExpedition();
            using var first = new NearbyLink();
            using var second = new NearbyLink();
            using var third = new NearbyLink();
            var peers = new[] { first, second, third };
            var worlds = new Welcome[peers.Length];
            for (int i = 0; i < peers.Length; i++)
            {
                int slot = i;
                peers[i].Message += (_, text) => { if (text[0] == 'W') worlds[slot] = JsonUtility.FromJson<Welcome>(text.Substring(1)); };
                peers[i].Join("127.0.0.1");
                yield return Exchange(peers[i], () => peers[slot].Connected);
                peers[i].Send(0, "H" + JsonUtility.ToJson(new Join()));
                yield return Exchange(peers[i], () => worlds[slot] != null);
            }
            yield return Press(new Controls { menu = true });
            yield return Press(new Controls { typed = "idgaf" });
            yield return Pick(Game.Cheats);
            yield return Pick("INVULNERABLE");
            Assert.True(game.GodMode);
            for (int i = 0; i < peers.Length; i++)
            {
                int slot = i;
                yield return Exchange(peers[i], () => worlds[slot].cheated);
                Assert.True(worlds[i].invulnerable);
            }
            third.Dispose();
            yield return null;
            worlds[2] = null;
            third.Join("127.0.0.1");
            yield return Exchange(third, () => third.Connected);
            third.Send(0, "H" + JsonUtility.ToJson(new Join()));
            yield return Exchange(third, () => worlds[2] != null);
            Assert.True(worlds[2].invulnerable, "A late arrival inherits active cheats");
            yield return Pick("Take every weapon");
            yield return Choose(Game.Cheats);
            Player.health = Player.hull = 15;
            yield return Pick("Mend suit");
            Assert.AreEqual(Player.MaxHealth, Player.health, 0.01f);
            yield return Choose(Game.Cheats);
            yield return Pick("Choose mission");
            yield return Pick("1. ");
            for (int i = 0; i < peers.Length; i++)
            {
                int slot = i;
                yield return Exchange(peers[i], () => worlds[slot].stage == Campaign.Buried && worlds[slot].missionReset == 1);
                Assert.AreEqual(1, worlds[i].refits);
                Assert.AreEqual(1, worlds[i].mends);
                Assert.True(worlds[i].recovery.buried);
            }
            yield return Choose(Game.Cheats);
            yield return Pick("Choose mission");
            yield return Pick($"{Campaign.Won + 2}. ");
            yield return Exchange(first, () => worlds[0].missionReset == 2 && worlds[0].fall.active);
            Assert.True(worlds[0].host.flying);
            yield return Press(new Controls { menu = true });
            yield return Press(new Controls { typed = "idgaf" });
            yield return Exchange(first, () => !worlds[0].invulnerable);
            Assert.True(worlds[0].cheated);
            yield return Press(new Controls { typed = "idgaf" });
            yield return Pick(Game.Cheats);
            yield return Pick("Next system");
            yield return Exchange(second, () => worlds[1].seed == game.Seed && worlds[1].depth == 2);
        }

        [UnityTest]
        public IEnumerator NearbyFourPilotsShareOneDemolitionAndCanFightOnDifferentWorlds()
        {
            game.Jump(Campaign.FirstBurrow);
            yield return null;
            var charge = game.Outpost.Prize;
            game.Outpost.Killed(FoeKind.Mind);
            yield return HostExpedition();
            var clients = Enumerable.Range(0, 3).Select(_ => new NearbyLink()).ToArray();
            var views = new View[3];
            try
            {
                for (int i = 0; i < clients.Length; i++)
                {
                    int slot = i;
                    clients[i].Message += (_, text) => { if (text[0] == 'F') views[slot] = JsonUtility.FromJson<View>(text.Substring(1)); };
                    clients[i].Join("127.0.0.1");
                    yield return Exchange(clients[i], () => clients[slot].Connected);
                    clients[i].Send(0, "H" + JsonUtility.ToJson(new Join()));
                    yield return Exchange(clients[i], () => views[slot] != null);
                }
                var pilot = new Game.Pilot { missionReset = views[0].pilots[0].missionReset, world = Home, name = "Visitor", at = charge, rotation = quaternion.identity };
                foreach (var client in clients)
                {
                    client.Send(0, "P" + JsonUtility.ToJson(pilot));
                    client.Send(0, "A1");
                    client.Poll();
                }
                yield return Exchange(clients[0], () => game.Outpost.Demolition > 0);
                double deadline = game.Ruins.Single(r => r.stage == game.Stage).detonates;
                foreach (var client in clients) { client.Send(0, "A1"); client.Poll(); }
                yield return Seconds(0.2f);
                Assert.AreEqual(deadline, game.Ruins.Single(r => r.stage == game.Stage).detonates);
                Assert.AreEqual(3, game.Teammates.Count());
                game.Battle.quiet = false;
                int[] worlds = Solar.Descriptor.bodies.Select((b, i) => b.kind == BodyKind.Rock && i != Home ? i : -1).Where(i => i >= 0).Take(3).ToArray();
                for (int i = 0; i < clients.Length; i++)
                {
                    pilot.world = worlds[i];
                    pilot.at = math.up() * Solar.Descriptor.bodies[pilot.world].GroundRadius(math.up());
                    clients[i].Send(0, "P" + JsonUtility.ToJson(pilot)); clients[i].Poll();
                }
                for (int i = 0; i < clients.Length; i++)
                {
                    int slot = i;
                    yield return Exchange(clients[i], () => views[slot].world == worlds[slot] && views[slot].foes?.Length > 0);
                    Assert.AreEqual(4, views[i].pilots.Length);
                }
                Assert.AreEqual(Home, Solar.Reference);
            }
            finally { foreach (var client in clients) client.Dispose(); }
        }

        [UnityTest]
        public IEnumerator ObsoleteMultiplayerCheckpointLeavesTheSoloSave()
        {
            uint CheckpointSeed() => JsonUtility.FromJson<StoredParty>(
                File.ReadAllText(Path.Combine(Application.persistentDataPath, Game.SaveFile))).party?.seed ?? 0;

            game.Jump(Campaign.FirstBurrow);
            yield return HostExpedition();
            yield return Choose("Multiplayer");
            yield return Pick("Stop hosting");
            Assert.AreEqual(game.Seed, CheckpointSeed(), "The current mission can resume offline");
            game.Jump(Campaign.SecondBurrow);
            game.Write();
            Assert.Zero(CheckpointSeed(), "The old mission's terrain and encounters are no longer usable");
        }

        [UnityTest]
        public IEnumerator NearbyHostCanReopenThePausedCheckpoint()
        {
            game.Jump(Campaign.FirstBurrow);
            yield return null;
            yield return HostExpedition();
            game.Outpost.Killed(FoeKind.Mind);
            game.Outpost.ArmDemolition();
            float3 up = math.normalizesafe(Player.Position);
            float3 point = Walker.Project(up + math.right(), up);
            point = math.normalizesafe(up + point * 0.15f);
            point *= Body.GroundRadius(point);
            Assert.True(Solar.Bodies[Home].Dig(point, 8));
            Player.health = 47;
            yield return Press(new Controls { menu = true });
            double paused = Solar.Clock;
            float remaining = game.Outpost.Demolition;
            int craters = Body.blasts.Length;
            uint seed = game.Seed;
            Assert.Greater(remaining, 0);
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Main");
            game = UnityEngine.Object.FindAnyObjectByType<Game>();
            yield return Until(() => game.Ready, 60);
            Assert.AreEqual(seed, game.Seed);
            Assert.AreEqual(47, Player.health, 0.1f);
            Assert.AreEqual(paused, Solar.Clock, 0.15);
            Assert.AreEqual(remaining, game.Outpost.Demolition, 0.15f);
            Assert.AreEqual(craters, Body.blasts.Length);
            Player.controls = () => input;
            yield return Press(new Controls { confirm = true });
            yield return HostExpedition();
            Assert.True(game.InParty);
            Assert.Zero(game.Outpost.Left);
        }

        [UnityTest]
        public IEnumerator NearbyHostMakesThreeDistinctHolesAndKeepsPartialRecoveryOnReopen()
        {
            game.Jump(Campaign.Buried);
            yield return Press(new Controls { fire = true });
            yield return HostExpedition();
            var holes = new List<float3> { Player.Position };
            var guests = Enumerable.Range(0, 3).Select(_ => new NearbyLink()).ToArray();
            try
            {
                foreach (var peer in guests)
                {
                    Welcome welcome = null;
                    peer.Message += (_, text) => { if (text[0] == 'W' && welcome == null) welcome = JsonUtility.FromJson<Welcome>(text.Substring(1)); };
                    peer.Join("127.0.0.1");
                    yield return Exchange(peer, () => peer.Connected);
                    peer.Send(0, "H" + JsonUtility.ToJson(new Join { name = "Guest" }));
                    yield return Exchange(peer, () => welcome != null);
                    Assert.True(welcome.recovery.buried);
                    Assert.AreEqual(1, welcome.recovery.hands);
                    Assert.Less(math.distance(holes[0], welcome.hole), 35);
                    foreach (var other in holes) Assert.Greater(math.distance(other, welcome.hole), 16);
                    var up = math.normalize(welcome.hole);
                    Assert.AreEqual(Body.GroundRadius(up), math.length(welcome.hole), 0.02f);
                    Assert.Greater(Body.GroundRadius(up, true) - math.length(welcome.hole), 2);
                    Assert.Less(math.distance(welcome.homeBerth, welcome.hole), 0.1f);
                    Assert.Less(math.distance(welcome.robot, game.Hermit.Position), 0.1f);
                    holes.Add(welcome.hole);
                }
                yield return Press(new Controls { menu = true });
            }
            finally { foreach (var peer in guests) peer.Dispose(); }
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Main");
            game = UnityEngine.Object.FindAnyObjectByType<Game>();
            yield return Until(() => game.Ready, 60);
            Assert.True(game.Buried);
            Assert.AreEqual(1, game.Dug);
        }

        [UnityTest]
        public IEnumerator NearbyGuestRecoversInItsOwnHoleOnTheHostsClock()
        {
            yield return Choose("Quit to title");
            using var host = new NearbyLink();
            host.Open();
            var descriptor = SolarSystemDescriptor.Generate(game.Seed);
            var body = descriptor.bodies[Home];
            var up = Campaign.Site(descriptor, 0);
            body.Dig(up, 8);
            var leader = new Game.Pilot { world = Home, name = "Leader", at = up * body.GroundRadius(up), rotation = quaternion.identity };
            var glance = Quaternion.Euler(-12, 45, 16);
            leader.suit = new TrackedSuit { tracked = true, feet = quaternion.LookRotationSafe(math.normalizesafe(math.cross(up, math.right())), up),
                head = glance, left = new TrackedSuit.Hand { tracked = true, at = new float3(-0.45f, 1.4f, 0.35f),
                    rotation = Quaternion.Euler(-8, -25, 40), fingers = 0xf0f0f } };
            Assert.That(JsonUtility.ToJson(leader).Length, Is.LessThan(2048));
            var side = math.normalizesafe(math.cross(math.normalizesafe(leader.at), math.forward()));
            var direction = math.normalize(leader.at + side * 20);
            body.Dig(direction, 8);
            var hole = direction * body.GroundRadius(direction);
            var opening = new Opening { buried = true, hands = 2 };
            var world = new Welcome { seed = game.Seed, stage = Campaign.Buried, depth = 1, host = leader, hole = hole, homeBerth = hole, robot = leader.at + math.forward() * 14, robotFacing = -math.forward(), recovery = opening,
                fall = new Moonfall(), presence = new Presence(), colonies = new List<Colony>(), ruins = new List<Ruin>() };
            var state = new View { pilots = new[] { leader }, world = Home, stage = world.stage, recovery = opening,
                foes = Array.Empty<Foe>(), bolts = Array.Empty<Bolt>(), doors = Array.Empty<int>() };
            host.Message += (seat, text) => {
                if (text[0] == 'H')
                {
                    host.Send(seat, "W" + JsonUtility.ToJson(world));
                    host.Send(seat, "T" + JsonUtility.ToJson(new Ground { world = Home, marks = body.blasts }));
                }
                host.Send(seat, "F" + JsonUtility.ToJson(state));
            };
            game.JoinNearby("127.0.0.1", Difficulty.Easy);
            yield return Exchange(host, () => game.Visiting && game.Ready && game.Teammates.Any());
            yield return null;
            var figure = game.HostFigure;
            var glove = figure.Find("Torso/Left arm/Elbow/Gauntlet");
            Assert.That(Vector3.Distance(figure.InverseTransformPoint(glove.position), leader.suit.left.at), Is.LessThan(0.02f));
            Assert.That(Quaternion.Angle(Quaternion.Inverse(figure.rotation) * figure.Find("Torso/Head").rotation, glance), Is.LessThan(1));
            Assert.AreEqual(0xf0f0f, glove.GetComponent<GauntletFingers>().PackedCurls);
            leader.suit.left.tracked = false;
            host.Send(1, "F" + JsonUtility.ToJson(state));
            yield return Exchange(host, () => glove.GetComponent<GauntletFingers>().PackedCurls != 0xf0f0f);
            Assert.Less(Vector3.Distance(glove.localPosition, new Vector3(0, -0.33f, 0.03f)), 0.01f);
            Assert.AreEqual(0, game.Dug);
            Assert.Less(math.distance(hole, Player.Position), 1);
            Assert.Greater(math.dot(Player.walker.forward, math.normalizesafe(Walker.Project(world.robot - hole, math.normalize(hole)))), 0.99f);
            Assert.Greater(math.distance(Player.ship.position, math.normalize(leader.at) * math.length(Player.ship.position)), 16);
            var rubble = GameObject.Find("Burial rubble");
            Assert.NotNull(rubble);
            Assert.True(rubble.transform.GetChild(0).gameObject.activeSelf);
            Assert.True(rubble.transform.GetChild(1).gameObject.activeSelf);
            yield return Press(new Controls { fire = true, move = Vector2.up });
            Assert.AreEqual(1, game.Dug);
            Assert.True(game.Buried);
            state.stage = world.stage = Campaign.Stranger;
            opening.buried = false; opening.hands = 3; opening.phase = 2; opening.elapsed = 2.25f;
            host.Send(1, "W" + JsonUtility.ToJson(world));
            yield return Exchange(host, () => game.Stage == Campaign.Stranger);
            Assert.True(game.Buried, "The host escaping must not clear another player’s rubble");
            yield return Press(new Controls { fire = true });
            yield return Exchange(host, () => !game.Buried && game.Tutorial.Repairing);
            Assert.AreEqual(0.5f, game.Tutorial.RepairProgress, 0.01f);
            var controls = new Controls { move = Vector2.up, look = Vector2.right };
            game.Tutorial.Filter(ref controls);
            Assert.AreEqual(Vector2.zero, controls.look);
            Assert.AreEqual(Vector2.zero, controls.move);
            opening.phase = 4;
            host.Send(1, "F" + JsonUtility.ToJson(state));
            yield return Exchange(host, () => !game.Tutorial.Repairing);
            controls = new Controls { move = Vector2.up };
            game.Tutorial.Filter(ref controls);
            Assert.AreEqual(Vector2.up, controls.move);
            Assert.True(game.Tutorial.Locked);
            Assert.IsEmpty(game.Battle.Foes);
        }

        [UnityTest]
        public IEnumerator NearbyHostReplicatesTheSweepAndNuclearDetonation()
        {
            yield return HostExpedition();
            using var peer = new NearbyLink();
            Welcome world = null;
            bool sixRays = false, explosion = false;
            float damage = 0;
            peer.Message += (_, message) => {
                if (message[0] == 'W') world = JsonUtility.FromJson<Welcome>(message.Substring(1));
                if (message[0] == 'V')
                {
                    var volley = JsonUtility.FromJson<RayBundle>(message.Substring(1));
                    sixRays |= volley.sweep?.Length == 6;
                    if (volley.bolts?.Length > 0) damage = volley.bolts[0].damage;
                }
                if (message[0] == 'I') explosion |= JsonUtility.FromJson<ImpactReport>(message.Substring(1)).kind == Game.Impact.Nuke;
            };
            peer.Join("127.0.0.1");
            yield return Exchange(peer, () => peer.Connected);
            peer.Send(0, "H" + JsonUtility.ToJson(new Join()));
            yield return Exchange(peer, () => world != null);
            var up = math.normalize(Player.Position);
            var pilot = new Game.Pilot { name = "Gale", world = Home, at = Player.Position + up * 10, rotation = quaternion.identity };
            peer.Send(0, "P" + JsonUtility.ToJson(pilot));
            yield return Exchange(peer, () => game.Teammates.Any());
            yield return Press(new Controls { select = 5 });
            yield return Press(new Controls { fire = true });
            yield return Exchange(peer, () => sixRays);
            pilot.flying = true;
            pilot.perks.Add(Perk.GlassCannon);
            peer.Send(0, "P" + JsonUtility.ToJson(pilot));
            peer.Send(0, "S" + JsonUtility.ToJson(new NetworkShot { world = Home, slot = Combat.Arms.Length + Array.FindIndex(Combat.Guns, gun => gun.needs == Gear.Nukes), from = pilot.at, aim = -up }));
            yield return Exchange(peer, () => explosion);
            Assert.AreEqual(Combat.Guns.Last().damage * 1.4f, damage, 0.01f);
        }
        [UnityTest]
        public IEnumerator NearbyObserversSeeEverySuitAndShipWeapon()
        {
            yield return HostExpedition();
            using var observer = new NearbyLink();
            RayBundle shot = null;
            observer.Message += (_, message) => { if (message[0] == 'V') shot = JsonUtility.FromJson<RayBundle>(message.Substring(1)); };
            observer.Join("127.0.0.1");
            yield return Exchange(observer, () => observer.Connected);
            observer.Send(0, "H" + JsonUtility.ToJson(new Join()));
            var pilot = new Game.Pilot { name = "Observer", world = Home, at = Player.Position, rotation = quaternion.identity };
            observer.Send(0, "P" + JsonUtility.ToJson(pilot));
            yield return Exchange(observer, () => game.Teammates.Any());
            int slot = 0;
            foreach (var weapon in Combat.Arms.Concat(Combat.Guns))
            {
                if (slot == Combat.Arms.Length) HoverAt(Player.Position + math.normalize(Player.Position) * 90);
                Player.Wield(weapon.needs); Player.energy = Player.MaxEnergy; game.Battle.Rearm();
                yield return null;
                yield return Press(new Controls { fire = true });
                if (weapon.rail)
                {
                    input.fire = true;
                    yield return Until(() => game.Battle.RailCharge >= 0.6f);
                    input = default;
                    yield return null;
                }
                yield return Exchange(observer, () => shot?.slot == slot);
                if (weapon.sweep) Assert.AreEqual(6, shot.sweep.Length);
                if ((weapon.beam || weapon.rail) && Player.flying) Assert.Greater(math.distance(shot.from, shot.otherPort), 3);
                if (!weapon.melee && !weapon.sweep && !weapon.beam && !weapon.rail)
                    Assert.AreEqual(weapon.pellets, shot.bolts.Length, weapon.name);
                slot++;
            }
        }

        [Serializable] class RayBundle { public int seat, world, slot; public float3 from, to, otherPort; public float3[] sweep; public Bolt[] bolts; }
        [Serializable] class ImpactReport { public int world; public Game.Impact kind; public float3 at, normal; public float size; }

        [UnityTest]
        public IEnumerator NearbyGuestAppliesHostCheatsOnceAndLeavesThemInTheExpedition()
        {
            yield return Choose("Quit to title");
            using var host = new NearbyLink();
            host.Open();
            var leader = new Game.Pilot { name = "Leader", world = Home, at = Player.Position, rotation = quaternion.identity };
            var world = new Welcome { seed = game.Seed, depth = 1, stage = Campaign.ThirdBurrow, kit = Campaign.Kit(Campaign.ThirdBurrow),
                host = leader, fall = new Moonfall(), presence = new Presence(), colonies = new List<Colony>(), ruins = new List<Ruin>() };
            var state = new View { world = Home, stage = world.stage, pilots = new[] { leader }, foes = Array.Empty<Foe>(), bolts = Array.Empty<Bolt>() };
            host.Message += (seat, text) => {
                if (text[0] == 'H') host.Send(seat, "W" + JsonUtility.ToJson(world));
                host.Send(seat, "F" + JsonUtility.ToJson(state));
            };
            game.JoinNearby("127.0.0.1", Difficulty.Realistic);
            yield return Exchange(host, () => game.Visiting && game.Ready && game.Teammates.Any());
            yield return Press(new Controls { menu = true });
            yield return Press(new Controls { typed = "idgaf" });
            Assert.False(game.Items.Contains(Game.Cheats));
            yield return Press(new Controls { menu = true });
            world.cheated = world.invulnerable = true;
            world.kit = Campaign.Kit(Campaign.Citadel);
            world.refits++;
            world.homeBerth = Player.Position + 32 * Player.walker.forward;
            Player.fitted = 0;
            host.Send(1, "W" + JsonUtility.ToJson(world));
            yield return Exchange(host, () => game.Feats == null);
            Assert.True(game.GodMode);
            Assert.AreEqual(Suit.Default(world.kit), Player.fitted);
            Assert.Less(math.distance(math.normalize(world.homeBerth) * math.length(Player.ship.position), Player.ship.position), 0.1f);
            leader.hasShip = true; leader.shipAt = leader.at; leader.shipRotation = leader.rotation;
            host.Send(1, "F" + JsonUtility.ToJson(state));
            yield return Exchange(host, () => game.Teammates.Any(pilot => pilot.hasShip));
            Assert.Greater(math.distance(Player.ship.position, leader.shipAt), 12);
            yield return Press(new Controls { select = 5 });
            Player.energy = Player.MaxEnergy;
            yield return Press(new Controls { fire = true });
            var beams = game.Battle.GetComponentsInChildren<LineRenderer>().Where(line => line.name == "Hemisphere ray" && line.enabled).ToArray();
            Assert.AreEqual(6, beams.Length);
            Assert.Less(Vector3.Distance(beams[0].GetPosition(0), Player.BackpackPort - Solar.Anchor), 0.1f);
            var bundle = new RayBundle { world = Home, slot = 4, from = leader.at, sweep = Enumerable.Range(0, 6).Select(i => leader.at + Combat.SweepDirection(i, 6, math.normalize(leader.at)) * 20).ToArray() };
            host.Send(1, "V" + JsonUtility.ToJson(bundle));
            yield return Exchange(host, () => game.GetComponentsInChildren<LineRenderer>().Count(line => line.name == "Expedition weapon trail" && line.enabled) == 6);
            host.Send(1, "I" + JsonUtility.ToJson(new ImpactReport { world = Home, kind = Game.Impact.Nuke, at = leader.at, normal = math.normalize(leader.at), size = 96 }));
            var clouds = (Array)typeof(Effects).GetField("clouds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(game.Effects);
            yield return Exchange(host, () => clouds.Cast<object>().Any(cloud => (float)cloud.GetType().GetField("size").GetValue(cloud) == 96));
            float health = Player.health;
            Player.Hurt(40, "Test impact");
            Assert.AreEqual(health, Player.health);
            Player.hull = 12;
            world.mends++;
            host.Send(1, "W" + JsonUtility.ToJson(world));
            yield return Exchange(host, () => Player.health == Player.MaxHealth && Player.hull == Player.MaxHull);
            Player.health = 39;
            Player.fitted &= ~(1 << (int)Gear.Rail);
            world.invulnerable = false;
            host.Send(1, "W" + JsonUtility.ToJson(world));
            yield return Exchange(host, () => !game.GodMode);
            Assert.Less(Player.health, 40, "Another world update must not repeat a repair");
            Assert.False(Player.Has(Gear.Rail), "An update must not repeat the refit either");
            Assert.IsNull(game.Feats);
            Player.Hurt(10000, "Test impact");
            yield return Exchange(host, () => game.Dead);
            var oldWorld = Solar.Descriptor;
            world.missionReset++;
            float3 destination = -math.normalize(world.host.at);
            world.host.at = destination * Body.GroundRadius(destination);
            host.Send(1, "W" + JsonUtility.ToJson(world));
            yield return Exchange(host, () => game.Ready && Solar.Descriptor != oldWorld);
            yield return Exchange(host, () => math.distance(Player.Position, world.host.at) < 12);
            Assert.False(game.Dead);
            Assert.False(game.Buried, "A downed guest restarts at the host’s mission, clear of their old respawn hole");
            Assert.AreEqual(Difficulty.Realistic, game.Challenge);
            world.invulnerable = true;
            host.Send(1, "W" + JsonUtility.ToJson(world));
            yield return Exchange(host, () => game.GodMode);
            yield return Choose("Multiplayer");
            yield return Pick("Leave expedition");
            Assert.True(game.Title);
            Assert.False(game.GodMode);
        }

        [UnityTest]
        public IEnumerator NearbyGuestKeepsItsSoloSlotAndCanLeaveAnInterruptedHost()
        {
            game.Write();
            string file = Path.Combine(Application.persistentDataPath, Game.SaveFile);
            yield return Press(new Controls { menu = true });
            yield return Pick("Quit to title");
            string solo = File.ReadAllText(file);
            using var host = new NearbyLink();
            host.Open();
            var leader = new Game.Pilot { seat = 0, name = "Leader", world = Home, at = Player.Position, rotation = quaternion.identity };
            var world = new Welcome { seed = 777, stage = Campaign.ThirdBurrow, kit = Campaign.Kit(Campaign.ThirdBurrow),
                depth = 1, left = 1, host = leader, fall = new Moonfall(), presence = new Presence(), colonies = new List<Colony>(), ruins = new List<Ruin>() };
            var state = new View { pilots = new[] { leader }, world = Home, stage = world.stage, left = 1, paused = true,
                clock = 473, foes = Array.Empty<Foe>(), bolts = Array.Empty<Bolt>(), doors = Array.Empty<int>() };
            bool welcomed = false;
            string hello = null;
            host.Message += (seat, text) => {
                if (text[0] == 'H') { hello = text; host.Send(seat, "W" + JsonUtility.ToJson(world)); welcomed = true; }
                host.Send(seat, "F" + JsonUtility.ToJson(state));
            };
            yield return Pick("Join multiplayer");
            Assert.AreEqual("Player name", game.Page);
            yield return Press(new Controls { replaceText = "Nova" });
            yield return Press(new Controls { confirm = true });
            yield return Pick("Join by address");
            Assert.False(game.Items.Contains("1"));
            yield return Press(new Controls { replaceText = "127.1", confirm = true });
            Assert.AreEqual("Join by address", game.Page);
            yield return Press(new Controls { replaceText = "127.0.0.1", confirm = true });
            Assert.AreEqual("Expedition difficulty", game.Page);
            Assert.False(welcomed);
            yield return Pick("Realistic");
            yield return Exchange(host, () => welcomed && game.Visiting && game.Ready && game.Teammates.Any());
            StringAssert.Contains("\"name\":\"Nova\"", hello);
            Assert.AreEqual(777, game.Seed);
            Assert.AreEqual(Difficulty.Realistic, game.Challenge);
            Assert.True(game.WaitingForHost);
            state.paused = false;
            host.Send(1, "F" + JsonUtility.ToJson(state));
            yield return Exchange(host, () => !game.WaitingForHost);
            Player.health = 90; Player.energy = 0;
            host.Send(1, "D5");
            yield return Exchange(host, () => Player.health < 89);
            Assert.Less(Player.health, 90 - Combat.Incoming(5, Difficulty.Normal));
            game.Frontier.BuildFactory(0);
            Assert.IsEmpty(game.Colonies);
            game.Write();
            Assert.AreEqual(solo, File.ReadAllText(file));
            host.Dispose();
            yield return Seconds(0.3f);
            yield return Press(new Controls { menu = true });
            yield return Pick("Multiplayer");
            yield return Pick("Leave expedition");
            Assert.True(game.Title);
            Assert.False(game.Visiting);
            Assert.AreEqual(solo, File.ReadAllText(file));
            yield return Pick(Game.Settings);
            yield return Pick("Player name");
            Assert.AreEqual("Nova", game.Items[0]);
            yield return Press(new Controls { replaceText = "Skye", confirm = true });
            Assert.AreEqual(Game.Settings, game.Page);
            yield return Pick("Back");
            yield return Pick("Join multiplayer");
            Assert.AreEqual("Skye", game.Items[0]);
        }
    }
}
