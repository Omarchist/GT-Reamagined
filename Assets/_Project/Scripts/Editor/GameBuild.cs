using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GTR.EditorTools
{
    /// <summary>
    /// Builds a standalone Linux player of the game (MainMenu first) to Builds/Linux.
    ///   Unity -batchmode -quit -projectPath . -executeMethod GTR.EditorTools.GameBuild.BuildLinux
    /// </summary>
    public static class GameBuild
    {
        public const string OutputDir = "Builds/Linux";
        public const string ExecutableName = "Reamagined.x86_64";

        [MenuItem("GTR/Build Game (Linux)", priority = 100)]
        public static void BuildLinux()
        {
            if (!File.Exists(MainMenuBuilder.ScenePath)) MainMenuBuilder.Build();

            var scenes = new List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
                if (scene.enabled && File.Exists(scene.path)) scenes.Add(scene.path);

            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputDir, ExecutableName));
            Directory.CreateDirectory(Path.GetDirectoryName(output));

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                locationPathName = output,
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.None,
            });

            Debug.Log($"GTR: build {report.summary.result} → {output} ({report.summary.totalSize / (1024 * 1024)} MB, {scenes.Count} scenes)");
            if (Application.isBatchMode && report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
