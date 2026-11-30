using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
using Infinigame.Core;
using Unity.Mathematics;

namespace Infinigame.Tests
{
    [Category("PlatformServices")]
    public class AchievementTests
    {
        [Test] public void EachWeaponNeedsItsOwnKill()
        {
            var book = new Achievements();
            foreach (var gun in Combat.Arms.Concat(Combat.Guns))
            {
                book.Kill(gun.needs, false, false);
                book.Kill(gun.needs, false, false);
            }
            Assert.AreEqual(5, book.Count(Feat.ToolsOfTheTrade));
            Assert.AreEqual(5, book.Count(Feat.WeaponsCheck));
            Assert.AreEqual(10, book.Count(Feat.BootsOnTheGround));
            Assert.AreEqual(0, book.Count(Feat.ClearSkies));
        }

        [Test] public void EscortAssistOnlyCountsTowardsShipKills()
        {
            var book = new Achievements();
            book.Kill(null, true, true);
            book.Kill(null, true, false);
            Assert.AreEqual(1, book.Count(Feat.ClearSkies));
            Assert.AreEqual(0, book.Count(Feat.WeaponsCheck));
        }

        [Test] public void OfflineDevicesMergeCountersAndWeaponChecklistsOnce()
        {
            var phone = new Achievements { Device = "phone" };
            var mac = new Achievements { Device = "mac" };
            phone.Kill(Gear.Suit, false, false);
            mac.Merge(phone);
            mac.Kill(Gear.Beams, false, false);
            phone.Kill(Gear.Rail, false, false);
            phone.Merge(mac);
            mac.Merge(phone);
            mac.Merge(phone);
            Assert.AreEqual(3, mac.Count(Feat.BootsOnTheGround));
            Assert.AreEqual(3, mac.Count(Feat.ToolsOfTheTrade));
        }

        [Test] public void ShorterSavedCounterArraysCanStillEarnNewGoals()
        {
            var book = new Achievements { Device = "mac", counts = new int[1] };
            book.contributions.Add(new Achievements.Contribution { device = "mac", counts = new int[1] });
            book.Add(Feat.Groundbreaking);
            var other = new Achievements();
            other.Merge(book);
            Assert.AreEqual(1, other.Count(Feat.Groundbreaking));
        }

        [Test] public void NuclearGroundImpactCreditsItsWeaponToTheCraterAndSplashKill()
        {
            var body = SolarSystemDescriptor.Generate(12).bodies[SolarSystemDescriptor.Home];
            float3 surface = new float3(0, body.GroundRadius(new float3(0, 1, 0)), 0);
            var foes = new List<Foe> { new Foe { health = 10, size = 1, position = surface + new float3(12, 0, 0) } };
            var shots = new List<Bolt>();
            var random = new Random(7);
            Combat.Fire(Combat.Guns[4], surface + new float3(0, 2, 0), new float3(0, -1, 0), float3.zero, ref random, shots);
            var hits = new List<Strike>();
            Combat.Step(shots, foes, body, surface + 100, float3.zero, 1, 0.02f, hits);
            Assert.IsTrue(hits.Single().ground);
            Assert.AreEqual(Gear.Nukes, hits[0].weapon);
            Assert.That(hits[0].blast * 2, Is.GreaterThanOrEqualTo(20));
            Assert.AreEqual(Gear.Nukes, foes[0].finishingWeapon);
        }

        [Test] public void CatalogueHasStableUniqueIdsAndTenSecrets()
        {
            Assert.AreEqual(22, Achievements.Catalogue.Length);
            Assert.AreEqual(22, Achievements.Catalogue.Select(a => a.id).Distinct().Count());
            Assert.AreEqual(10, Achievements.Catalogue.Count(a => a.secret));
        }

        [Test] public void RingEntryIncludesSkimmingAlongAndFlyingThroughTheBand()
        {
            var body = new BodyDescriptor { ringInner = 10, ringOuter = 15, ringThick = 1 };
            Assert.IsTrue(Rings.EntersBand(body, new float3(20, 0, 0), new float3(13, 0, 0)));
            Assert.IsTrue(Rings.EntersBand(body, new float3(12, 4, 0), new float3(12, -4, 0)));
            Assert.IsFalse(Rings.EntersBand(body, new float3(2, 4, 0), new float3(2, -4, 0)));
            Assert.IsFalse(Rings.EntersBand(body, new float3(20, 2, 0), new float3(12, 2, 0)));
        }
    }
}
