using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Infinigame.Core;
using UnityEngine;

namespace Infinigame
{
    public sealed class CloudSaves
    {
        [Serializable] public class Copy { public string account, tag, contents; }
        readonly Func<int, string, string, string, Task<Copy>> exchange;
        readonly string root;
        string account, first;
        public string DirectoryPath { get; private set; }
        public readonly Copy[] Conflicts = new Copy[Game.Slots];
        public readonly bool[] Unreadable = new bool[Game.Slots];
        public bool Offline { get; private set; }

        public CloudSaves(string root, Func<int, string, string, string, Task<Copy>> exchange)
        {
            this.root = root;
            this.exchange = exchange;
            first = Read(Path.Combine(root, "icloud-first"));
            account = Read(Path.Combine(root, "icloud-current")) ?? first;
            DirectoryPath = Folder(account);
        }

        string Folder(string owner) => owner == first || owner == null ? root : Path.Combine(root, "icloud-" + owner);
        static string Read(string path) => File.Exists(path) ? File.ReadAllText(path) : null;

        public static void Replace(string path, string text)
        {
            if (text == null) { if (File.Exists(path)) File.Delete(path); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, text);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { File.Delete(temp); }
        }

        public static void CleanLocalData(string root)
        {
            if (!Directory.Exists(root)) return;
            File.Delete(Path.Combine(root, "companion-state.json"));
            foreach (string folder in Directory.EnumerateDirectories(root, "icloud-*").Append(root))
            {
                if (folder != root && (!Regex.IsMatch(Path.GetFileName(folder), @"^icloud-[0-9A-F]{64}$")
                    || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)) continue;
                foreach (string file in Directory.EnumerateFiles(folder, "*.tmp"))
                {
                    if (Regex.IsMatch(Path.GetFileName(file), @"^(?:save[23]?\.json(?:\.ancestor)?|icloud-(?:first|current)|achievement-device|achievements-(?:guest|[0-9A-F]{64})\.json)(?:\.[0-9a-f]{32})?\.tmp$")
                        && File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-1)) File.Delete(file);
                }
                if (folder != root && !Directory.EnumerateFileSystemEntries(folder).Any())
                {
                    try { Directory.Delete(folder); }
                    catch (IOException) { } // Another instance may have started writing here.
                }
            }
        }

        static string Digest(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");
        }

        // Capture an unimported legacy save's ancestor before an offline deletion.
        public void Delete(string path)
        {
            if (!File.Exists(path + ".ancestor") && File.Exists(path))
                Replace(path + ".ancestor", Digest(Read(path)));
            Replace(path, null);
        }

        public void Choose(int slot, string path, bool useCloud)
        {
            var copy = Conflicts[slot];
            if (copy == null) return;
            if (useCloud) Replace(path, string.IsNullOrEmpty(copy.contents) ? null : copy.contents);
            Replace(path + ".ancestor", Digest(copy.contents));
            Conflicts[slot] = null;
        }

        public async Task Sync(int slot, Func<int, string> slotPath, Func<bool> atTitle, Action<int> changed, Func<bool> alive)
        {
            var cloud = await exchange(slot, null, null, null);
            if (!alive()) return;
            Offline = cloud == null;
            if (cloud == null) { Array.Clear(Conflicts, 0, Conflicts.Length); return; }
            string owner = Digest(cloud.account);
            if (first == null) { Replace(Path.Combine(root, "icloud-first"), owner); first = owner; }
            if (owner != account)
            {
                string folder = Folder(owner);
                if (folder != DirectoryPath && !atTitle()) return;
                Array.Clear(Conflicts, 0, Conflicts.Length);
                Array.Clear(Unreadable, 0, Unreadable.Length);
                Replace(Path.Combine(root, "icloud-current"), owner);
                account = owner;
                if (DirectoryPath != folder) { DirectoryPath = folder; changed(-1); }
            }
            string path = slotPath(slot), local = Read(path), ancestor = Read(path + ".ancestor");
            string here = Digest(local), there = Digest(cloud.contents);
            Unreadable[slot] = there != "" && !Game.ValidCloudSave(cloud.contents);
            if (Unreadable[slot]) { Conflicts[slot] = null; return; }
            switch (CloudSlot.Compare(ancestor, here, there, !string.IsNullOrEmpty(cloud.tag)))
            {
                case SlotAction.Choose:
                    Conflicts[slot] = cloud;
                    return;
                case SlotAction.Download:
                    if (!atTitle()) return;
                    Replace(path, there == "" ? null : cloud.contents);
                    Replace(path + ".ancestor", there);
                    Conflicts[slot] = null;
                    changed(slot);
                    return;
                case SlotAction.Upload:
                    var written = await exchange(slot, cloud.account, cloud.tag, local);
                    if (!alive() || written == null) { Offline = true; return; }
                    // The local checkpoint may have advanced during the upload.
                    Replace(path + ".ancestor", here);
                    break;
                case SlotAction.Agree:
                    if (ancestor != here && (here != "" || cloud.tag != "")) Replace(path + ".ancestor", here);
                    break;
            }
            Conflicts[slot] = null;
        }

        public static CloudSaves Open(string root)
        {
#if (UNITY_IOS || UNITY_STANDALONE_OSX) && !UNITY_EDITOR
            if (!Application.isBatchMode && Game.SaveFile == "save.json" && InfinigameCloudAvailable())
                return new CloudSaves(root, async (slot, owner, tag, json) =>
                {
                    string response = await Task.Run(() =>
                    {
                        var raw = InfinigameCloudExchange(slot, owner, tag, json);
                        if (raw == IntPtr.Zero) return null;
                        try { return Marshal.PtrToStringUTF8(raw); }
                        finally { InfinigameVoiceFree(raw); }
                    });
                    return response == null ? null : JsonUtility.FromJson<Copy>(response);
                });
#endif
            return null;
        }
#if UNITY_IOS && !UNITY_EDITOR
        const string Library = "__Internal";
#else
        const string Library = "InfinigameVoice";
#endif
        [DllImport(Library)] [return: MarshalAs(UnmanagedType.I1)] static extern bool InfinigameCloudAvailable();
        [DllImport(Library)] static extern IntPtr InfinigameCloudExchange(int slot, string owner, string tag, string contents);
        [DllImport(Library)] static extern void InfinigameVoiceFree(IntPtr value);
    }
}
