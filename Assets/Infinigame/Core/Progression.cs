using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Infinigame.Core
{
    public enum Upgrade { Damage, FireRate, Toughness, Energy, Recovery }

    // Saved by number. Append new perks to keep existing loadouts intact.
    public enum Perk
    {
        Slipstream, Dynamo, Reserve, HeatSink, QuickRepair, Evasion,
        Brawler, Focus, Recycler, Deadeye, SnapCharge, Hunter, Broadside, Corona, Momentum, GlassCannon,
        Scavenger, Salvage, FieldResearch, Afterburner, Sprinter, Ghost, ShockGuard, EscapePod,
        Adrenaline, Barrier, Engineer, Regenerator, HotWire, Phoenix, Dreadnought, Vanguard
    }

    [Serializable]
    public class Progression
    {
        static readonly (string label, float step)[] Attributes =
        {
            ("HIT DAMAGE", 0.15f),
            ("FIRE / CHARGE RATE", 0.12f),
            ("SUIT / HULL", 0.15f),
            ("ENERGY RECHARGE", 0.18f),
            ("REPAIR / RELOAD RATE", 0.18f),
        };
        public const int Slots = 3;
        public List<Perk> perks = new List<Perk>();
        public Perk[] Offers(uint seed, int kit)
        {
            var pool = new List<Perk>();
            foreach (Perk perk in Enum.GetValues(typeof(Perk)))
            {
                if (perks.Contains(perk)) continue;
                bool available = perk switch
                {
                    Perk.Slipstream or Perk.Dynamo or Perk.Evasion or Perk.Momentum => Campaign.Has(kit, Gear.Thrusters),
                    Perk.HeatSink or Perk.Broadside or Perk.Afterburner or Perk.ShockGuard or Perk.EscapePod
                        or Perk.Dreadnought or Perk.Vanguard => Campaign.Has(kit, Gear.Ship),
                    Perk.Focus or Perk.Recycler => Campaign.Has(kit, Gear.Beams) || Campaign.Has(kit, Gear.Lance),
                    Perk.Deadeye or Perk.SnapCharge => Campaign.Has(kit, Gear.Rail) || Campaign.Has(kit, Gear.ShipRail),
                    Perk.Hunter => Campaign.Has(kit, Gear.BackMissiles) || Campaign.Has(kit, Gear.Missiles),
                    Perk.Corona => Campaign.Has(kit, Gear.Nova),
                    Perk.Ghost => Campaign.Has(kit, Gear.Stealth),
                    _ => true
                };
                if (available) pool.Add(perk);
            }
            // A separate stream keeps the draw stable across reloads and independent of world generation.
            var random = new Unity.Mathematics.Random(math.hash(new uint3(seed, (uint)level, 0xC083u)) | 1u);
            for (int i = 0; i < 3; i++)
            {
                int j = random.NextInt(i, pool.Count);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            return pool.GetRange(0, 3).ToArray();
        }

        public float ThrustCost => perks.Contains(Perk.Slipstream) ? 0.5f : 1;
        public float Recharge(bool thrusting) => Energy * ChargeRate(perks) * (!thrusting ? 1 : perks.Contains(Perk.Dynamo) ? 0.5f : 0);
        public static float ChargeRate(List<Perk> loadout) => loadout.Contains(Perk.HotWire) ? 1.5f : 1;
        public static int EnergyBonus(List<Perk> loadout) => (loadout.Contains(Perk.Reserve) ? 50 : 0) - (loadout.Contains(Perk.HotWire) ? 25 : 0);
        public int ExtraEnergy => EnergyBonus(perks);
        public float SuitStrength => Toughness * (perks.Contains(Perk.Vanguard) ? 1.5f : 1) * (perks.Contains(Perk.Dreadnought) ? 0.8f : 1);
        public float HullStrength => Toughness * (perks.Contains(Perk.Dreadnought) ? 1.5f : 1) * (perks.Contains(Perk.Vanguard) ? 0.8f : 1);
        public float ImpactDamage => perks.Contains(Perk.ShockGuard) ? 0.25f : 1;
        public int DiscoveryXP => perks.Contains(Perk.FieldResearch) ? 30 : 15;
        public float EnergyForXP(int xp) => perks.Contains(Perk.Scavenger) ? xp : 0;
        public float RepairForXP(int xp) => perks.Contains(Perk.Salvage) ? xp * 0.5f : 0;
        public float HeatDamage => perks.Contains(Perk.HeatSink) ? 0.25f : 1;
        public float RepairDelay => perks.Contains(Perk.QuickRepair) ? 2 : 6;
        public float Repairs(float integrity, bool atColony) => Recovery
            * (integrity < 0.5f && perks.Contains(Perk.Regenerator) ? 2 : 1)
            * (atColony && perks.Contains(Perk.Engineer) ? 3 : 1);

        public float Incoming(float speed, float integrity = 1, float energy = 0, bool cloaked = false) =>
            (speed > 25 && perks.Contains(Perk.Evasion) ? 0.7f : 1)
            * (perks.Contains(Perk.GlassCannon) ? 1.25f : 1)
            * (cloaked && perks.Contains(Perk.Ghost) ? 0.5f : 1)
            * (integrity < 0.3f && perks.Contains(Perk.Adrenaline) ? 0.5f : 1)
            * (energy >= 75 && perks.Contains(Perk.Barrier) ? 0.75f : 1);

        public void HitSuit(ref float health, ref float energy, float damage, bool armoured)
        {
            float absorbed = armoured ? math.min(energy, damage * 0.65f) : 0;
            health -= damage - absorbed;
            if (health <= 0 && perks.Contains(Perk.Phoenix) && Suit.Spend(ref energy, 100)) health = 1;
            else energy -= absorbed;
        }

        public static Weapon Modify(Weapon weapon, List<Perk> loadout, float speed)
        {
            foreach (var perk in loadout)
                switch (perk)
                {
                    case Perk.Brawler when weapon.melee: weapon.damage *= 1.6f; break;
                    case Perk.Focus when weapon.beam: weapon.damage *= 1.5f; weapon.energy *= 1.25f; break;
                    case Perk.Recycler when weapon.beam: weapon.energy *= 0.5f; break;
                    case Perk.Deadeye when weapon.rail: weapon.damage *= 1.75f; weapon.charge *= 1.5f; break;
                    case Perk.SnapCharge when weapon.rail: weapon.charge *= 0.5f; break;
                    case Perk.Hunter when weapon.homing > 0: weapon.homing *= 2; weapon.period *= 0.75f; break;
                    case Perk.Broadside when weapon.needs == Gear.Ship: weapon.period /= 1.5f; break;
                    case Perk.Corona when weapon.sweep: weapon.period *= 0.5f; break;
                    case Perk.Momentum when speed > 25: weapon.damage *= 1.3f; break;
                    case Perk.GlassCannon: weapon.damage *= 1.4f; break;
                }
            return weapon;
        }

        public static string Describe(Perk perk) => perk switch
        {
            Perk.Slipstream => "SLIPSTREAM   ·   Jets and boost use half the energy",
            Perk.Dynamo => "DYNAMO   ·   Recharge at half rate during thrust and boost",
            Perk.Reserve => "RESERVE CELL   ·   Store 50 extra energy",
            Perk.HeatSink => "HEAT SINK   ·   Take 75% less heat damage",
            Perk.QuickRepair => "QUICK REPAIR   ·   Repairs start after 2 seconds instead of 6",
            Perk.Evasion => "EVASION   ·   Take 30% less damage above 25 m/s",
            Perk.Brawler => "BRAWLER   ·   Punches deal 60% more damage",
            Perk.Focus => "FOCUS   ·   Beams hit 50% harder and use 25% more energy",
            Perk.Recycler => "RECYCLER   ·   Beams use half the energy",
            Perk.Deadeye => "DEADEYE   ·   Rail shots hit 75% harder but take 50% longer to charge",
            Perk.SnapCharge => "SNAP CHARGE   ·   Halve rail charge time",
            Perk.Hunter => "HUNTER   ·   Missiles turn twice as fast and reload in 25% less time",
            Perk.Broadside => "BROADSIDE   ·   Pulse cannons fire 50% faster",
            Perk.Corona => "CORONA   ·   Halve the cooldown of hemisphere lasers",
            Perk.Momentum => "MOMENTUM   ·   Deal 30% more damage above 25 m/s",
            Perk.GlassCannon => "GLASS CANNON   ·   Deal 40% more damage and take 25% more",
            Perk.Scavenger => "SCAVENGER   ·   Restore 1 energy per XP earned",
            Perk.Salvage => "SALVAGE   ·   Repair suit and hull by 1 per 2 XP earned",
            Perk.FieldResearch => "FIELD RESEARCH   ·   Double XP for new journal entries",
            Perk.Afterburner => "AFTERBURNER   ·   Boost gives 2.5× thrust instead of 2×",
            Perk.Sprinter => "SPRINTER   ·   Sprint 50% faster",
            Perk.Ghost => "GHOST   ·   Take half damage while cloaked",
            Perk.ShockGuard => "SHOCK GUARD   ·   Take 75% less hull damage in crashes",
            Perk.EscapePod => "ESCAPE POD   ·   Eject with full health and energy",
            Perk.Adrenaline => "ADRENALINE   ·   Halve damage below 30% health or hull",
            Perk.Barrier => "BARRIER   ·   Take 25% less damage at 75 energy or more",
            Perk.Engineer => "ENGINEER   ·   Repair three times as fast near a colony",
            Perk.Regenerator => "REGENERATOR   ·   Repair twice as fast below 50% health or hull",
            Perk.HotWire => "HOT WIRE   ·   Recharge 50% faster but store 25 less energy",
            Perk.Phoenix => "PHOENIX   ·   Spend 100 energy to survive a fatal suit hit at 1 health",
            Perk.Dreadnought => "DREADNOUGHT   ·   Gain 50% hull but lose 20% suit health",
            Perk.Vanguard => "VANGUARD   ·   Gain 50% suit health but lose 20% hull",
            _ => throw new ArgumentOutOfRangeException(nameof(perk))
        };

        public int experience, level = 1;
        public int[] ranks = new int[Attributes.Length];
        public int Required => 45 + (level - 1) * 20;
        public bool Pending => experience >= Required;
        public float Damage => Multiplier(Upgrade.Damage);
        public float Rate => Multiplier(Upgrade.FireRate);
        public float Toughness => Multiplier(Upgrade.Toughness);
        public float Energy => Multiplier(Upgrade.Energy);
        public float Recovery => Multiplier(Upgrade.Recovery);
        float Multiplier(Upgrade upgrade, int extra = 0) => 1 + (ranks[(int)upgrade] + extra) * Attributes[(int)upgrade].step;
        public string Describe(Upgrade upgrade, bool preview = false) =>
            $"{Attributes[(int)upgrade].label}   {Multiplier(upgrade):0%}" + (preview ? $" → {Multiplier(upgrade, 1):0%}" : "");
        public bool Improve(Upgrade upgrade, Perk? perk = null, int replace = -1)
        {
            int index = (int)upgrade;
            if (index < 0 || index >= ranks.Length || !Pending) return false;
            if (perk.HasValue)
            {
                if (perks.Contains(perk.Value)) return false;
                if (perks.Count < Slots) perks.Add(perk.Value);
                else if (replace >= 0 && replace < Slots) perks[replace] = perk.Value;
                else return false;
            }
            experience -= Required; level++;
            ranks[index]++;
            return true;
        }
        public Progression Copy() => new Progression { experience = experience, level = level, ranks = (int[])ranks.Clone(), perks = new List<Perk>(perks) };
    }
}
