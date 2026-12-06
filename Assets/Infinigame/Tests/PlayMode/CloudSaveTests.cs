using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Infinigame.Tests
{
    [Category("PlatformServices")]
    public class CloudSaveTests
    {
        const string Phone = "{\"version\":5,\"seed\":21,\"stage\":1,\"depth\":1}";
        const string Mac = "{\"version\":5,\"seed\":42,\"stage\":2,\"depth\":1}";
        const string Next = "{\"version\":5,\"seed\":42,\"stage\":3,\"depth\":1}";
        readonly Dictionary<(string, int), CloudSaves.Copy> records = new Dictionary<(string, int), CloudSaves.Copy>();
        string directory, account;
        bool offline, atTitle;
        Action uploading;
        CloudSaves service;

        Task<CloudSaves.Copy> Exchange(int slot, string expected, string tag, string contents)
        {
            records.TryGetValue((account, slot), out var record);
            if (offline) return Task.FromResult<CloudSaves.Copy>(null);
            if (expected != null)
            {
                uploading?.Invoke();
                if (expected != account || tag != (record?.tag ?? "")) return Task.FromResult<CloudSaves.Copy>(null);
                record = new CloudSaves.Copy { account = account, tag = Guid.NewGuid().ToString(), contents = contents };
                records[(account, slot)] = record;
            }
            return Task.FromResult(record ?? new CloudSaves.Copy { account = account, tag = "", contents = "" });
        }

        [SetUp] public void Begin()
        {
            directory = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString());
            Directory.CreateDirectory(directory);
            account = "Apple Account A"; offline = false; atTitle = true; uploading = null;
            records.Clear();
            service = new CloudSaves(directory, Exchange);
        }
        [TearDown] public void End() => Directory.Delete(directory, true);
        string Slot(int i) => Path.Combine(service.DirectoryPath, i == 0 ? "save.json" : $"save{i + 1}.json");
        void Sync(int slot = 0) => service.Sync(slot, Slot, () => atTitle, _ => { }, () => true).GetAwaiter().GetResult();
        void Remote(string json, int slot = 0) => records[(account, slot)] = new CloudSaves.Copy { account = account, contents = json, tag = Guid.NewGuid().ToString() };

        [Test] public void EmptyAccountsDoNotAccumulateDirectories()
        {
            for (int i = 0; i < 8; i++) { account = "visitor" + i; Sync(); }
            Assert.IsEmpty(Directory.GetDirectories(directory, "icloud-*"));
            Remote(Phone); Sync();
            Assert.AreEqual(Phone, File.ReadAllText(Slot(0)));
        }

        [Test] public void CleanupReclaimsAbandonedFilesAndKeepsSavesAndUnrelatedFiles()
        {
            string accountFolder = Directory.CreateDirectory(Path.Combine(directory, "icloud-" + new string('A', 64))).FullName;
            string stage = Path.Combine(accountFolder, "save3.json." + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(stage, Phone);
            File.SetLastWriteTimeUtc(stage, DateTime.UtcNow.AddDays(-2));
            File.WriteAllText(Slot(0), Mac);
            File.WriteAllText(Slot(0) + ".ancestor", "ancestor");
            File.WriteAllText(Slot(0) + ".tmp", "in progress");
            File.WriteAllText(Path.Combine(directory, "companion-state.json"), "obsolete");
            string foreign = Path.Combine(directory, "notes.tmp");
            File.WriteAllText(foreign, "keep"); File.SetLastWriteTimeUtc(foreign, DateTime.UtcNow.AddDays(-2));
            CloudSaves.CleanLocalData(directory);
            Assert.IsFalse(Directory.Exists(accountFolder));
            Assert.IsFalse(File.Exists(Path.Combine(directory, "companion-state.json")));
            Assert.AreEqual(Mac, File.ReadAllText(Slot(0)));
            Assert.AreEqual("ancestor", File.ReadAllText(Slot(0) + ".ancestor"));
            Assert.AreEqual("in progress", File.ReadAllText(Slot(0) + ".tmp"));
            Assert.IsTrue(File.Exists(foreign));
        }

        [Test] public void ModelCacheReclaimsOldRequestsAndOnlyRecognisedLegacyBriefs()
        {
            string owned = Directory.CreateDirectory(Path.Combine(directory, "Infinigame-Oracle")).FullName;
            string old = Directory.CreateDirectory(Path.Combine(owned, int.MaxValue + "-" + Guid.NewGuid().ToString("N"))).FullName;
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            string active = Directory.CreateDirectory(Path.Combine(owned, process.Id + "-" + Guid.NewGuid().ToString("N"))).FullName;
            File.WriteAllText(Path.Combine(old, "instructions.txt"), "old");
            Directory.SetLastWriteTimeUtc(active, DateTime.UtcNow.AddDays(-2));
            string legacy = Directory.CreateDirectory(Path.Combine(directory, "oracle")).FullName;
            string brief = Path.Combine(legacy, "123abc45.txt"), foreign = Path.Combine(legacy, "abc12345.txt");
            File.WriteAllText(brief, "You are Pip, the traveller's Foundry recovery robot and copilot.");
            File.WriteAllText(foreign, "unrelated");
            foreach (string file in new[] { brief, foreign }) File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2));
            Oracle.CleanToolCache(directory);
            Assert.IsFalse(Directory.Exists(old)); Assert.IsTrue(Directory.Exists(active));
            Assert.IsFalse(File.Exists(brief)); Assert.IsTrue(File.Exists(foreign));
        }

        [Test] public void FailedReplaceDiscardsOnlyItsOwnStagingFile()
        {
            string path = Path.Combine(directory, "occupied");
            Directory.CreateDirectory(path);
            Assert.Throws<IOException>(() => CloudSaves.Replace(path, Mac));
            Assert.IsEmpty(Directory.GetFiles(directory));
            Assert.IsTrue(Directory.Exists(path));
        }

        [Test] public void ThreeSlotsMigrateOfflineRetryAndDeleteIndependently()
        {
            File.WriteAllText(Slot(0), Mac); Remote(Phone, 1); Remote(Next, 2);
            offline = true; Sync(); Assert.AreEqual(Mac, File.ReadAllText(Slot(0)));
            service = new CloudSaves(directory, Exchange);
            offline = false; Sync(); Sync(1); Sync(2);
            Assert.AreEqual(Mac, records[(account, 0)].contents);
            Assert.AreEqual(Phone, File.ReadAllText(Slot(1)));
            Assert.AreEqual(Next, File.ReadAllText(Slot(2)));
            service.Delete(Slot(1)); Sync(1);
            Assert.IsNull(records[(account, 1)].contents);
            Remote(null); Sync(); Assert.IsFalse(File.Exists(Slot(0)));
            Assert.AreEqual(Next, File.ReadAllText(Slot(2)));
        }

        [TestCase(true)] [TestCase(false)]
        public void SimultaneousEditsWaitForThePlayersChoice(bool useCloud)
        {
            File.WriteAllText(Slot(0), Mac); Sync();
            File.WriteAllText(Slot(0), Next); Remote(Phone);
            service = new CloudSaves(directory, Exchange);
            Sync(); Assert.AreEqual(Phone, service.Conflicts[0].contents);
            Assert.AreEqual(Next, File.ReadAllText(Slot(0)));
            service.Choose(0, Slot(0), useCloud); Sync();
            Assert.AreEqual(useCloud ? Phone : Next, records[(account, 0)].contents);
            Assert.AreEqual(records[(account, 0)].contents, File.ReadAllText(Slot(0)));
        }

        [Test] public void TwoInstallationsResumeResolveOfflineProgressAndDeleteTheSameSlot()
        {
            var phoneRoot = Directory.CreateDirectory(Path.Combine(directory, "phone")).FullName;
            var phone = new CloudSaves(phoneRoot, Exchange);
            string phoneSave = Path.Combine(phoneRoot, "save.json");
            void SyncPhone() => phone.Sync(0, _ => phoneSave, () => true, _ => { }, () => true).GetAwaiter().GetResult();

            File.WriteAllText(Slot(0), Mac); Sync(); SyncPhone();
            Assert.AreEqual(Mac, File.ReadAllText(phoneSave));
            offline = true;
            File.WriteAllText(phoneSave, Phone); SyncPhone();
            File.WriteAllText(Slot(0), Next); Sync();
            offline = false;
            SyncPhone(); Sync();
            Assert.AreEqual(Phone, service.Conflicts[0].contents);
            Assert.AreEqual(Next, File.ReadAllText(Slot(0)));
            service.Choose(0, Slot(0), false); Sync(); SyncPhone();
            Assert.AreEqual(Next, File.ReadAllText(phoneSave));
            phone.Delete(phoneSave); SyncPhone(); Sync();
            Assert.IsFalse(File.Exists(Slot(0)));
        }

        [Test] public void DeletionOfALegacySaveDoesNotEraseAnotherDevicesWork()
        {
            File.WriteAllText(Slot(0), Mac); service.Delete(Slot(0));
            Remote(Phone); Sync();
            Assert.AreEqual(Phone, service.Conflicts[0].contents);
            Assert.AreEqual(Phone, records[(account, 0)].contents);
        }

        [Test] public void RetryUsesTheCheckpointActuallyUploaded()
        {
            File.WriteAllText(Slot(0), Mac);
            uploading = () => File.WriteAllText(Slot(0), Next);
            Sync(); Assert.AreEqual(Mac, records[(account, 0)].contents);
            uploading = null; Sync(); Assert.AreEqual(Next, records[(account, 0)].contents);
        }

        [Test] public void RemoteCheckpointWaitsForTitleAndAccountsKeepSeparateSaves()
        {
            Remote(Phone); atTitle = false; Sync(); Assert.IsFalse(File.Exists(Slot(0)));
            atTitle = true; Sync(); Assert.AreEqual(Phone, File.ReadAllText(Slot(0)));
            account = "Apple Account B"; atTitle = false; Sync();
            Assert.IsFalse(records.ContainsKey((account, 0)));
            Remote(Mac); atTitle = true; Sync(); Assert.AreEqual(Mac, File.ReadAllText(Slot(0)));
            service = new CloudSaves(directory, Exchange);
            Assert.AreEqual(Mac, File.ReadAllText(Slot(0)));
            account = "Apple Account A"; Sync(); Assert.AreEqual(Phone, File.ReadAllText(Slot(0)));
        }

        [Test] public void UnreadableCloudSaveLeavesTheLocalCheckpointAlone()
        {
            File.WriteAllText(Slot(0), Mac); Sync(); Remote("{\"version\":99,\"seed\":7,\"depth\":1}");
            Sync(); Assert.IsTrue(service.Unreadable[0]); Assert.AreEqual(Mac, File.ReadAllText(Slot(0)));
        }
    }

    public partial class PlayTests
    {
        [UnityTest, Category("PlatformServices")] public IEnumerator CloudSaveChoiceReloadsTheSelectedExpedition()
        {
            string scratch = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString());
            Directory.CreateDirectory(scratch);
            File.WriteAllText(Path.Combine(scratch, "test-save.json"), "{\"version\":5,\"seed\":11,\"depth\":1}");
            var fetch = new CloudSaves(scratch, (slot, owner, tag, json) => Task.FromResult(new CloudSaves.Copy
                { account = "test", contents = slot == 0 ? "{\"version\":5,\"seed\":22,\"stage\":1,\"depth\":1}" : "", tag = slot == 0 ? "revision" : "" }));
            var original = Game.OpenCloud;
            try
            {
                Game.OpenCloud = _ => fetch;
                yield return SceneManager.LoadSceneAsync("Main");
                game = UnityEngine.Object.FindAnyObjectByType<Game>();
                while (!game.Ready) yield return null;
                Player.controls = () => input;
                yield return null;
                Assert.IsTrue(game.Title);
                Assert.AreEqual(11u, game.Seed);
                StringAssert.Contains("CHOOSE SAVE COPY", game.Items[0]);
                yield return Press(new Controls { confirm = true });
                Assert.AreEqual("Choose slot copy", game.Page);
                yield return Pick(game.Items[1]);
                while (!game.Ready) yield return null;
                Assert.AreEqual(22u, game.Seed);
                Assert.AreEqual(1, game.Stage);
                yield return Press(new Controls { confirm = true });
                Assert.IsFalse(game.Title);
            }
            finally
            {
                Game.OpenCloud = original;
                Directory.Delete(scratch, true);
            }
        }
    }

}
