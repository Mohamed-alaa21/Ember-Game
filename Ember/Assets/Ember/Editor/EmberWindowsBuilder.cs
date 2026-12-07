using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Ember.Editor
{
    /// <summary>
    /// Builds a standalone 64-bit Windows executable (Builds/Windows/Ember.exe) containing
    /// Boot + all 4 playable zones (Gray Edge, Hollow, Broken Bridges, Heart Tree + Boss).
    /// </summary>
    public static partial class EmberProjectBuilder
    {
        static string DefaultWindowsExePath =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Builds", "Windows", "Ember.exe"));

        [MenuItem("Ember/Build Windows Executable (.exe)")]
        public static void BuildWindowsExeMenu()
        {
            string outPath = DefaultWindowsExePath;
            var report = BuildWindowsExeCore(outPath, rebuildScenesFirst: false);
            if (report.summary.result == BuildResult.Succeeded)
            {
                double mb = report.summary.totalSize / (1024.0 * 1024.0);
                EditorUtility.DisplayDialog("Ember Windows Build Complete",
                    $"Built standalone Windows 64-bit executable:\n{outPath}\n\nSize: {mb:0.1f} MB\nTime: {report.summary.totalTime.TotalSeconds:0.1f} s\nWarnings: {report.summary.totalWarnings}",
                    "OK");
                EditorUtility.RevealInFinder(outPath);
            }
            else
            {
                EditorUtility.DisplayDialog("Ember Windows Build Failed",
                    $"Result: {report.summary.result}\nErrors: {report.summary.totalErrors}\nCheck the Console for details.",
                    "OK");
            }
        }

        /// <summary>CLI: -executeMethod Ember.Editor.EmberProjectBuilder.BuildAllAndWindowsExeFromBatch</summary>
        public static void BuildAllAndWindowsExeFromBatch()
        {
            try
            {
                string outPath = ResolveExeOutputPath();
                var report = BuildWindowsExeCore(outPath, rebuildScenesFirst: true);
                if (report.summary.result == BuildResult.Succeeded)
                {
                    Debug.Log("[Ember] FULL BUILD + WINDOWS EXE SUCCEEDED: " + outPath);
                    EditorApplication.Exit(0);
                }
                else
                {
                    Debug.LogError($"[Ember] WINDOWS EXE FAILED: result={report.summary.result}, errors={report.summary.totalErrors}");
                    EditorApplication.Exit(1);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[Ember] WINDOWS EXE EXCEPTION: " + ex);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>CLI: -executeMethod Ember.Editor.EmberProjectBuilder.BuildZone4AndWindowsExeFromBatch</summary>
        public static void BuildZone4AndWindowsExeFromBatch()
        {
            try
            {
                var anims = new EmberAnimatorBuilder.AnimatorBundle
                {
                    flamePrincess = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/FlamePrincess/FlamePrincess.controller"),
                    warden = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Warden/ObsidianWarden.controller"),
                    knight = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Knight/AbyssKnight.controller"),
                    wolf = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Wolf/GreatGreyWolf.controller"),
                    handTrap = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Zone3/GroundHandTrap.controller"),
                    monsterPlant = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Zone3/MonsterPlant.controller"),
                    vampireFly = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Zone3/VampireFly.controller"),
                    boss = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(EmberAnimatorBuilder.AnimRoot + "/Boss/HollowSovereign.controller"),
                };
                string z4Report = BuildZone4Core(anims, openWhenDone: false);
                Debug.Log(z4Report);
                string outPath = ResolveExeOutputPath();
                var report = BuildWindowsExeCore(outPath, rebuildScenesFirst: false);
                if (report.summary.result == BuildResult.Succeeded)
                {
                    Debug.Log("[Ember] ZONE 4 + WINDOWS EXE SUCCEEDED: " + outPath);
                    EditorApplication.Exit(0);
                }
                else
                {
                    Debug.LogError($"[Ember] WINDOWS EXE FAILED: result={report.summary.result}, errors={report.summary.totalErrors}");
                    EditorApplication.Exit(1);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[Ember] ZONE 4 + WINDOWS EXE EXCEPTION: " + ex);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>CLI: -executeMethod Ember.Editor.EmberProjectBuilder.BuildWindowsExeOnlyFromBatch</summary>
        public static void BuildWindowsExeOnlyFromBatch()
        {
            try
            {
                string outPath = ResolveExeOutputPath();
                var report = BuildWindowsExeCore(outPath, rebuildScenesFirst: false);
                if (report.summary.result == BuildResult.Succeeded)
                {
                    Debug.Log("[Ember] WINDOWS EXE SUCCEEDED: " + outPath);
                    EditorApplication.Exit(0);
                }
                else
                {
                    Debug.LogError($"[Ember] WINDOWS EXE FAILED: result={report.summary.result}, errors={report.summary.totalErrors}");
                    EditorApplication.Exit(1);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[Ember] WINDOWS EXE EXCEPTION: " + ex);
                EditorApplication.Exit(1);
            }
        }

        static string ResolveExeOutputPath()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-emberExePath" && !string.IsNullOrWhiteSpace(args[i + 1]))
                    return Path.GetFullPath(args[i + 1]);
            }
            return DefaultWindowsExePath;
        }

        static BuildReport BuildWindowsExeCore(string exePath, bool rebuildScenesFirst)
        {
            if (rebuildScenesFirst)
                BuildAllCore(captureDir: null);

            string[] scenes =
            {
                BootScenePath,
                Zone1ScenePath,
                Zone2ScenePath,
                Zone3ScenePath,
                Zone4ScenePath,
            };

            foreach (string s in scenes)
            {
                if (!File.Exists(s))
                    throw new FileNotFoundException($"Required scene missing for .exe build: {s}. Run 'Ember > Rebuild Complete Project (Boot + Zones 1-4)' first.");
            }

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(BootScenePath, true),
                new EditorBuildSettingsScene(Zone1ScenePath, true),
                new EditorBuildSettingsScene(Zone2ScenePath, true),
                new EditorBuildSettingsScene(Zone3ScenePath, true),
                new EditorBuildSettingsScene(Zone4ScenePath, true),
            };

            // Standalone Windows x64 PlayerSettings
            PlayerSettings.companyName = "Ember Team";
            PlayerSettings.productName = "Ember";
            PlayerSettings.bundleVersion = "1.0.0";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

            string outDir = Path.GetDirectoryName(exePath);
            if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
                Directory.CreateDirectory(outDir);

            AssetDatabase.SaveAssets();

            var opts = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };

            Debug.Log($"[Ember] Starting StandaloneWindows64 build -> {exePath} ({scenes.Length} scenes)...");
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary sum = report.summary;
            double mb = sum.totalSize / (1024.0 * 1024.0);
            Debug.Log($"[Ember] BuildPlayer finished: result={sum.result}, size={mb:0.00} MB, time={sum.totalTime.TotalSeconds:0.0}s, warnings={sum.totalWarnings}, errors={sum.totalErrors}");
            return report;
        }
    }
}
