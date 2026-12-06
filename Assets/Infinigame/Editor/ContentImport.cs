using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Infinigame.Editor
{
    [InitializeOnLoad]
    class ContentImport : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        static ContentImport()
        {
            EditorApplication.delayCall += Sync;
            EditorApplication.playModeStateChanged += state => { if (state == PlayModeStateChange.ExitingEditMode) Sync(); };
        }
        public void OnPreprocessBuild(BuildReport report) => Sync();
        static void Sync()
        {
            foreach (string name in new[] { "STORY", "MISSIONS", "FACTIONS", "COLONIES" })
                ImportText(name, File.ReadAllText(name + ".md"));

            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-infinigameBuild");
            string number;
            if (at >= 0) number = args[at + 1];
            else
            {
                // Git supplies a shell on Windows as well as macOS and Linux.
                var start = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                start.ArgumentList.Add("-c");
                start.ArgumentList.Add("alias.infinigame-build-number=!bash script/build-number");
                start.ArgumentList.Add("infinigame-build-number");
                using var process = Process.Start(start);
                number = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit();
                if (process.ExitCode != 0) throw new BuildFailedException("Could not read the shared game build number.");
            }
            if (!int.TryParse(number, out int build) || build < 1) throw new BuildFailedException("Invalid game build number: " + number);
            ImportText("BuildNumber", number);
        }
        static void ImportText(string name, string source)
        {
            string target = $"Assets/Infinigame/Resources/{name}.txt";
            if (File.Exists(target) && File.ReadAllText(target) == source) return;
            File.WriteAllText(target, source);
            AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport);
        }
    }
}
