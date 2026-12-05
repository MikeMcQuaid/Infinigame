using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Infinigame
{
    // Only one platform owns the edit. A closed or cancelled field never accepts its draft.
    sealed class PilotKeyboard
    {
        TouchScreenKeyboard keyboard;
        string preview;
#if (UNITY_STANDALONE_OSX || UNITY_IOS) && !UNITY_EDITOR
#if UNITY_IOS
        const string Plugin = "__Internal";
#else
        const string Plugin = "InfinigameVoice";
#endif
        [DllImport(Plugin)] static extern int InfinigameTextOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string title,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string initial, int limit);
        [DllImport(Plugin)] static extern int InfinigameTextPoll([Out] byte[] bytes, int length);
        [DllImport(Plugin)] static extern void InfinigameTextClose();
        bool apple;
        readonly byte[] bytes = new byte[128];
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
        System.Diagnostics.Process overlay;
        System.Threading.Tasks.Task<string> nextLine;
#endif
        public void Open(string title, string initial, bool address)
        {
            if (Application.isBatchMode) return;
            Close();
            preview = initial;
            int limit = address ? 15 : 24;
#if (UNITY_STANDALONE_OSX || UNITY_IOS) && !UNITY_EDITOR
            apple = InfinigameTextOpen(title, initial, limit) != 0;
            if (apple) return;
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (DeviceControls.VR)
            {
                string helper = Path.Combine(Application.dataPath, "Tools", "Keyboard.exe");
                if (File.Exists(helper))
                {
                    try
                    {
                        overlay = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(helper, address ? "address" : "name") {
                            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                            RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 });
                        byte[] initialLine = Encoding.UTF8.GetBytes(initial + "\n");
                        overlay.StandardInput.BaseStream.Write(initialLine, 0, initialLine.Length);
                        overlay.StandardInput.BaseStream.Flush();
                        nextLine = overlay.StandardOutput.ReadLineAsync();
                        return;
                    }
                    catch (Exception e) { Debug.LogWarning("SteamVR keyboard unavailable: " + e.Message); Close(); }
                }
            }
#endif
            if (TouchScreenKeyboard.isSupported)
                keyboard = TouchScreenKeyboard.Open(initial, address ? TouchScreenKeyboardType.NumbersAndPunctuation : TouchScreenKeyboardType.Default,
                    false, false, false, false, "", limit);
            else if (DeviceControls.Deck) Application.OpenURL("steam://open/keyboard");
        }

        public bool Read(out Controls c)
        {
            c = default;
#if (UNITY_STANDALONE_OSX || UNITY_IOS) && !UNITY_EDITOR
            if (apple)
            {
                int state = InfinigameTextPoll(bytes, bytes.Length);
                if (state != 0)
                {
                    apple = state == 2;
                    if (state < 0) c.menu = true;
                    else { c.replaceText = Encoding.UTF8.GetString(bytes, 0, Array.IndexOf(bytes, (byte)0)); c.confirm = state == 1; }
                }
                return true;
            }
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (overlay != null)
            {
                while (nextLine.IsCompleted)
                {
                    string line = nextLine.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? nextLine.Result : null;
                    if (line == null || line.StartsWith("+") || line.StartsWith("-"))
                    {
                        Close();
                        if (line == null) return false; // SteamVR unavailable; allow the physical keyboard.
                        c = line[0] == '+' ? new Controls { replaceText = line.Substring(1), confirm = true } : new Controls { menu = true };
                        return true;
                    }
                    if (line.StartsWith("=")) c.replaceText = preview = line.Substring(1);
                    nextLine = overlay.StandardOutput.ReadLineAsync();
                }
                if (DesktopControls.ReturnPressed)
                { Close(); c = new Controls { replaceText = preview, confirm = true }; }
                else if (UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true) { Close(); c = new Controls { menu = true }; }
                return true;
            }
#endif
            if (keyboard == null) return false;
            string text = keyboard.text;
            var status = keyboard.status;
            if (status == TouchScreenKeyboard.Status.Done) { c.replaceText = text; c.confirm = true; }
            else if (status != TouchScreenKeyboard.Status.Visible) c.menu = true;
            else if (text != preview) { c.replaceText = text; preview = text; }
            if (status != TouchScreenKeyboard.Status.Visible) keyboard = null;
            return true;
        }

        public void Close()
        {
#if (UNITY_STANDALONE_OSX || UNITY_IOS) && !UNITY_EDITOR
            if (apple) { InfinigameTextClose(); apple = false; }
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (overlay != null)
            {
                // Closing the pipe lets the helper hide its own overlay and exit.
                overlay.StandardInput.BaseStream.Close();
                overlay.Dispose(); overlay = null; nextLine = null;
            }
#endif
            if (keyboard != null) { keyboard.active = false; keyboard = null; }
        }
    }
}
