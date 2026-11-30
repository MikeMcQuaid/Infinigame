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
        [UnityTest, Category("PlatformServices")] public IEnumerator OneNuclearImpactAndFlyingIntoSaturnsRingsEarnTheirAwards()
        {
            yield return HoverOver(Array.FindIndex(Solar.Descriptor.bodies, body => body.name == "Luna"), 200);
            Assert.AreEqual("Luna", Body.name);
            float3 up = math.normalizesafe(Player.Position);
            float3 surface = up * Body.GroundRadius(up);
            var random = new Unity.Mathematics.Random(22);
            Combat.Fire(Combat.Guns.Single(gun => gun.needs == Gear.Nukes), surface + up * 2, -up, float3.zero, ref random, game.Battle.Bolts);
            for (int frame = 0; frame < 60 && game.Battle.Bolts.Count > 0; frame++) yield return null;
            Assert.AreEqual(1, game.Feats.Count(Feat.Groundbreaking), $"Impact on {Body.name}: {game.Battle.Bolts.Count} projectiles, {Body.blasts.Length} terrain changes");
            Assert.AreEqual(1, game.Feats.Count(Feat.LeaveAMark));

            int saturn = Array.FindIndex(Solar.Descriptor.bodies, body => body.name == "Saturn");
            yield return HoverOver(saturn, Solar.Descriptor.bodies[saturn].radius);
            HoverAt(new float3((Body.ringInner + Body.ringOuter) / 2, 0, 0));
            yield return Seconds(0.2f);
            Assert.AreEqual(1, game.Feats.Count(Feat.ThreadTheRings));
        }

        [UnityTest, Category("PlatformServices")] public IEnumerator AchievementPagesHideTheStoryAndKeepPreviousAwardsAfterACheat()
        {
            yield return Choose("New game");
            yield return Pick("Confirm");
            yield return Pick("Creative");
            Assert.IsTrue(game.Buried);
            Assert.AreEqual(0, game.Feats.Count(Feat.Daylight));
            for (int i = 0; i < Game.Digs; i++) yield return Press(new Controls { fire = true });
            Assert.AreEqual(1, game.Feats.Count(Feat.Daylight));
            game.Jump(Campaign.Citadel);
            Assert.IsNull(game.Feats);
            yield return Choose(Game.CollectionPage);
            Assert.AreEqual(23, game.Items.Length, "All 22 achievements and Back share a screen");
            Assert.That(game.Items[0], Does.Contain("✓").And.Contain("Daylight"));
            Assert.AreEqual(9, game.Items.Count(s => s.Contains("Secret achievement")));
            var labels = GameObject.Find("HUD").GetComponentsInChildren<UnityEngine.UI.Text>();
            Assert.IsTrue(labels.Any(t => t.text == "1 / 22 ACHIEVEMENTS"));
            Assert.IsTrue(labels.Any(t => t.text.Contains("All-Rounder") && t.gameObject.activeInHierarchy));
            var counts = labels.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.text, @"^\d+/\d+$")).ToArray();
            Assert.AreEqual(Achievements.Catalogue.Count(a => a.target > 1), counts.Length, "Every unfinished counter has its own label");
            foreach (var counter in counts)
            {
                Assert.AreEqual(TextAnchor.MiddleRight, counter.alignment);
                var title = counter.transform.parent.GetComponent<UnityEngine.UI.Text>();
                Assert.Less(title.preferredWidth + counter.rectTransform.rect.width, title.rectTransform.rect.width);
            }
            var edges = counts.Select(t => Mathf.RoundToInt(t.transform.parent.parent.InverseTransformPoint(t.rectTransform.TransformPoint(t.rectTransform.rect.max)).x)).GroupBy(x => x).OrderBy(g => g.Key).ToArray();
            Assert.AreEqual(2, edges.Length, "Counters share one right edge in each column");
            Assert.AreEqual(1, edges[0].Count());
            yield return Press(new Controls { menuAcross = 1 });
            Assert.AreEqual(Game.AchievementRowsPerColumn, game.Selected);
            yield return Seconds(0.4f);
            yield return ReworkShot("achievement-collection");
            yield return Pick("Back");
            yield return Pick("Quit to title");
            yield return Pick(Game.CollectionPage);
            Assert.IsTrue(game.Items.Any(s => s.Contains("Tools of the Trade")));
            yield return Pick("Back");
            Assert.IsTrue(game.Title);
            Assert.AreEqual(Game.CollectionPage, game.Items[game.Selected]);
        }
    }

    [Category("PlatformServices")]
    public class AchievementAccountTests
    {
        [Test] public void RetryRestoreAndSwitchAccountsWithoutMovingAwards()
        {
            string dir = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString());
            Directory.CreateDirectory(dir);
            try
            {
                var updates = new Queue<AchievementCollection.Snapshot>();
                var reports = new List<string>();
                var notices = new List<string>();
                void SignIn(string name) => updates.Enqueue(new AchievementCollection.Snapshot {
                    owner = name, ready = true, entries = Array.Empty<AchievementCollection.Entry>()
                });
                AchievementCollection Open() => new AchievementCollection(dir, notices.Add,
                    () => updates.Count > 0 ? updates.Dequeue() : null,
                    (owner, batch) => reports.Add(owner + " " + batch.entries.Single().id));
                var service = Open();
                service.Book.Record(Feat.FirstShift);
                SignIn("A"); service.Tick(0);
                Assert.AreEqual(0, service.Book.Count(Feat.FirstShift));
                service.Book.Record(Feat.Daylight);
                service.Tick(9); service.Tick(18);
                CollectionAssert.AreEqual(new[] { "A com.mikemcquaid.Infinigame.daylight", "A com.mikemcquaid.Infinigame.daylight" }, reports);
                updates.Enqueue(new AchievementCollection.Snapshot { owner = "A", ready = true, entries = new[] {
                    new AchievementCollection.Entry { id = "com.mikemcquaid.Infinigame.daylight", percent = 100 }
                } });
                service.Tick(19);
                Assert.AreEqual(2, reports.Count);
                var other = service.Book;
                SignIn("B"); service.Tick(20); service.Restore("A", other);
                Assert.AreEqual(0, service.Book.Count(Feat.Daylight));
                service = Open();
                Assert.AreEqual(1, service.Book.Count(Feat.FirstShift));
                SignIn("A"); service.Tick(25);
                Assert.AreEqual(1, service.Book.Count(Feat.Daylight));
                Assert.AreEqual(2, notices.Count);
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
