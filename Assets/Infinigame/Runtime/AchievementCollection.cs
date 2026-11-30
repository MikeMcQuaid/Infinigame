using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Infinigame.Core;
using UnityEngine;

namespace Infinigame
{
    public sealed class AchievementCollection
    {
        const string Prefix = "com.mikemcquaid.Infinigame.";
        [Serializable] public class Entry { public string id; public double percent; }
        [Serializable] public class Snapshot { public string owner; public bool ready; public Entry[] entries; }

        public Achievements Book { get; private set; }
        public string Owner { get; private set; }
        readonly string directory, device;
        readonly Action<string> notify;
        readonly Func<Snapshot> poll;
        readonly Action<string, Snapshot> report;
        Snapshot remote;
        float nextReport;
        bool restoring;
        string file;

        public AchievementCollection(string directory, Action<string> notify, Func<Snapshot> poll = null, Action<string, Snapshot> report = null)
        {
            this.directory = directory;
            this.notify = notify;
            this.poll = poll;
            this.report = report;
            if (directory != null)
            {
                string path = Path.Combine(directory, "achievement-device");
                if (!File.Exists(path)) CloudSaves.Replace(path, Guid.NewGuid().ToString("N"));
                device = File.ReadAllText(path);
            }
            Select("");
        }

        void Select(string owner)
        {
            Owner = owner;
            using var hash = SHA256.Create();
            string key = owner.Length == 0 ? "guest" : BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(owner))).Replace("-", "");
            file = directory == null ? null : Path.Combine(directory, $"achievements-{key}.json");
            var book = new Achievements();
            if (file != null && File.Exists(file)) JsonUtility.FromJsonOverwrite(File.ReadAllText(file), book);
            book.Device = device;
            Book = book;
            Book.Changed = (feat, earned) => {
                if (file != null) CloudSaves.Replace(file, JsonUtility.ToJson(Book));
                var definition = Achievements.Catalogue[(int)feat];
                if (!restoring && earned) notify?.Invoke("Achievement · " + definition.title);
            };
        }

        public void Restore(string owner, Achievements saved)
        {
            if (saved == null || string.IsNullOrEmpty(owner) || owner != Owner) return;
            restoring = true;
            try
            {
                Book.Merge(saved);
                if (file != null && !ReferenceEquals(Book, saved)) CloudSaves.Replace(file, JsonUtility.ToJson(Book));
            }
            finally { restoring = false; }
        }

        public void Tick(float now)
        {
            if (poll == null) return;
            var latest = poll();
            if (latest != null)
            {
                if (latest.owner != Owner) Select(latest.owner);
                remote = latest;
                restoring = true;
                try
                {
                    foreach (var row in latest.entries)
                    {
                        int i = Array.FindIndex(Achievements.Catalogue, a => Prefix + a.id == row.id);
                        if (i < 0) continue;
                        var def = Achievements.Catalogue[i];
                        int count = row.percent >= 100 ? def.target : Math.Min(def.target - 1, (int)Math.Round(row.percent * def.target / 100));
                        Book.Record((Feat)i, count);
                    }
                }
                finally { restoring = false; }
                nextReport = now;
            }
            if (remote?.ready != true || Owner.Length == 0 || now < nextReport) return;
            nextReport = now + 8;
            var entries = new List<Entry>();
            for (int i = 0; i < Achievements.Catalogue.Length; i++)
            {
                var def = Achievements.Catalogue[i];
                int count = Book.Count((Feat)i);
                if (count == 0 || def.secret && count < def.target) continue;
                double percent = 100d * count / def.target;
                string id = Prefix + def.id;
                if (percent > (remote.entries.FirstOrDefault(e => e.id == id)?.percent ?? 0) + 0.000001)
                    entries.Add(new Entry { id = id, percent = percent });
            }
            if (entries.Count > 0) report(Owner, new Snapshot { entries = entries.ToArray() });
        }

        public static AchievementCollection Open(Action<string> notify)
        {
            string path = Application.isBatchMode || Game.SaveFile != "save.json" ? null : Application.persistentDataPath;
#if (UNITY_IOS || UNITY_STANDALONE_OSX) && !UNITY_EDITOR
            if (path != null && InfinigameAchievementsStart())
                return new AchievementCollection(path, notify, () => {
                    var ptr = InfinigameAchievementsPoll();
                    if (ptr == IntPtr.Zero) return null;
                    try { return JsonUtility.FromJson<Snapshot>(Marshal.PtrToStringUTF8(ptr)); }
                    finally { InfinigameVoiceFree(ptr); }
                }, (owner, batch) => InfinigameAchievementsReport(owner, JsonUtility.ToJson(batch)));
#endif
            return new AchievementCollection(path, notify);
        }
#if UNITY_IOS && !UNITY_EDITOR
        const string Library = "__Internal";
#else
        const string Library = "InfinigameVoice";
#endif
        [DllImport(Library)] [return: MarshalAs(UnmanagedType.I1)] static extern bool InfinigameAchievementsStart();
        [DllImport(Library)] static extern IntPtr InfinigameAchievementsPoll();
        [DllImport(Library)] static extern void InfinigameAchievementsReport(string owner, string json);
        [DllImport(Library)] static extern void InfinigameVoiceFree(IntPtr ptr);
    }
}
