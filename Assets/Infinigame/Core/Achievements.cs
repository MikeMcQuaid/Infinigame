using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Infinigame.Core
{
    // Append new entries. Save files store progress in this order.
    public enum Feat
    {
        Daylight, LastOneOut, FirstShift, HomeNetwork, CatchARide, ThroughTheShield, NowYouSeeMe, EmergencyExit,
        EngineTest, DifferentSky, PercussiveMaintenance, BootsOnTheGround, Groundbreaking, FieldNotes, ToolsOfTheTrade,
        FieldTested, ClearSkies, WeaponsCheck, Specialist, ThreadTheRings, LeaveAMark, AllRounder
    }

    [Serializable]
    public sealed class Achievements
    {
        public static readonly (string id, string title, string description, int target, bool secret)[] Catalogue =
        {
            ("daylight", "Daylight", "Emerge from the opening rubble.", 1, true),
            ("last_one_out", "Last One Out", "Escape the first burrow demolition alive.", 1, true),
            ("first_shift", "First Shift", "Build your first robodog factory.", 1, true),
            ("home_network", "Home Network", "Establish factories in all three Earth regions.", 1, true),
            ("catch_a_ride", "Catch a Ride", "Board the empty ship above Earth.", 1, true),
            ("through_the_shield", "Through the Shield", "Enter the lunar field after disabling its Spine defence.", 1, true),
            ("now_you_see_me", "Now You See Me", "Recover the cloak on Venus.", 1, true),
            ("emergency_exit", "Emergency Exit", "Escape the collapsing citadel.", 1, true),
            ("engine_test", "That’s No Engine Test", "Reach safe distance and witness moon-engine ignition.", 1, true),
            ("different_sky", "A Different Sky", "Reach the next solar system.", 1, true),
            ("percussive_maintenance", "Percussive Maintenance", "Restore health or energy with three powered punches.", 3, false),
            ("boots_on_the_ground", "Boots on the Ground", "Defeat 30 hostiles on foot.", 30, false),
            ("groundbreaking", "Groundbreaking", "Blast five craters in the terrain with your weapons.", 5, false),
            ("field_notes", "Field Notes", "Add five different entries to one expedition’s scanner journal.", 5, false),
            ("tools_of_the_trade", "Tools of the Trade", "Get one kill with each suit weapon.", 5, false),
            ("field_tested", "Field Tested", "Reach suit level five.", 5, false),
            ("clear_skies", "Clear Skies", "Down five hostile ships. Your wingmate can finish a ship you hit.", 5, false),
            ("weapons_check", "Weapons Check", "Get one kill with each ship weapon. Surface targets count.", 5, false),
            ("specialist", "Specialist", "Put three upgrade points into one suit attribute.", 3, false),
            ("thread_the_rings", "Thread the Rings", "Enter Saturn’s rings.", 1, false),
            ("leave_a_mark", "Leave a Mark", "Blast a crater at least 20 metres across in a single hit.", 1, false),
            ("all_rounder", "All-Rounder", "Put at least one upgrade point into each of the five attributes.", 5, false),
        };

        public int[] counts = new int[Catalogue.Length];
        public int suitMask, shipMask;
        [Serializable] public class Contribution { public string device; public int[] counts = new int[Catalogue.Length]; }
        public List<Contribution> contributions = new List<Contribution>();
        [NonSerialized] public string Device;
        [NonSerialized] public Action<Feat, bool> Changed;

        public int Count(Feat feat) => (int)feat < (counts?.Length ?? 0) ? counts[(int)feat] : 0;
        public void Record(Feat feat, int value = 1)
        {
            int i = (int)feat;
            value = Math.Min(value, Catalogue[i].target);
            if (Count(feat) >= value) return;
            if ((counts?.Length ?? 0) < Catalogue.Length) Array.Resize(ref counts, Catalogue.Length);
            counts[i] = value;
            Changed?.Invoke(feat, value == Catalogue[i].target);
        }
        Contribution ForDevice(string id)
        {
            contributions ??= new List<Contribution>();
            var part = contributions.Find(c => c.device == id);
            if (part == null) { part = new Contribution { device = id }; contributions.Add(part); }
            if ((part.counts?.Length ?? 0) < Catalogue.Length) Array.Resize(ref part.counts, Catalogue.Length);
            return part;
        }

        public void Add(Feat feat)
        {
            if (Count(feat) == Catalogue[(int)feat].target) return;
            if (Device != null) ForDevice(Device).counts[(int)feat]++;
            Record(feat, Count(feat) + 1);
        }

        public void Kill(Gear? weapon, bool shipTarget, bool wingmateAssist)
        {
            if (!weapon.HasValue)
            {
                if (shipTarget && wingmateAssist) Add(Feat.ClearSkies);
                return;
            }
            int i = Array.FindIndex(Combat.Arms, gun => gun.needs == weapon);
            if (i >= 0)
            {
                Add(Feat.BootsOnTheGround);
                MarkWeapon(Feat.ToolsOfTheTrade, ref suitMask, 1 << i);
            }
            else
            {
                i = Array.FindIndex(Combat.Guns, gun => gun.needs == weapon);
                if (i < 0) return;
                if (shipTarget) Add(Feat.ClearSkies);
                MarkWeapon(Feat.WeaponsCheck, ref shipMask, 1 << i);
            }
        }

        void MarkWeapon(Feat feat, ref int mask, int bits)
        {
            if ((mask | bits) == mask) return;
            mask |= bits;
            int count = math.countbits((uint)mask);
            if (count > Count(feat)) Record(feat, count);
            else Changed?.Invoke(feat, false); // A remote percentage doesn't identify the individual weapons.
        }

        public void Merge(Achievements other)
        {
            if (other?.counts == null) return;
            if (ReferenceEquals(this, other)) return;
            // Offline installations can both add kills before their saves meet.
            foreach (var source in other.contributions ?? new List<Contribution>())
            {
                var part = ForDevice(source.device);
                for (int i = 0; i < Math.Min(Catalogue.Length, source.counts?.Length ?? 0); i++)
                    part.counts[i] = Math.Max(part.counts[i], source.counts[i]);
            }
            MarkWeapon(Feat.ToolsOfTheTrade, ref suitMask, other.suitMask);
            MarkWeapon(Feat.WeaponsCheck, ref shipMask, other.shipMask);
            for (int i = 0; i < Catalogue.Length; i++)
            {
                int sum = 0;
                if (contributions != null)
                    foreach (var part in contributions)
                        if (i < (part.counts?.Length ?? 0)) sum += part.counts[i];
                Record((Feat)i, Math.Max(sum, other.Count((Feat)i)));
            }
        }
    }
}
