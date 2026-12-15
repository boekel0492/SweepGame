using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Sweep.EditorTools
{
    public static class SweepBuildMenu
    {
        private const string OutputPath = "Builds/Windows/Sweep.exe";

        [MenuItem("Sweep/Run Windows Test Client", priority = 61)]
        public static void RunWindows()
        {
            string path = Path.GetFullPath(OutputPath);
            if (!File.Exists(path))
            {
                Debug.LogError("[Sweep] Geen build gevonden. Gebruik eerst Sweep > Build Windows Test Client.");
                return;
            }

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                Arguments = "-screen-fullscreen 0 -screen-width 1280 -screen-height 720",
                WorkingDirectory = Path.GetDirectoryName(path),
                UseShellExecute = false
            });
        }

        [MenuItem("Sweep/Build Windows Test Client", priority = 60)]
        public static void BuildWindows()
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
            {
                string appId = Path.GetFullPath("steam_appid.txt");
                if (File.Exists(appId))
                {
                    File.Copy(appId, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(OutputPath)), "steam_appid.txt"), true);
                }

                Debug.Log("[Sweep] Build klaar: " + Path.GetFullPath(OutputPath));
                EditorUtility.RevealInFinder(Path.GetFullPath(OutputPath));
            }
            else
            {
                Debug.LogError("[Sweep] Build mislukt: " + report.summary.result);
            }
        }
    }
}
