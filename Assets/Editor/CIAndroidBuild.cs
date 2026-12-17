using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OverPeak.EditorTools
{
    /// <summary>Deterministic entry point used by GitHub Actions to create and package the Android prototype.</summary>
    public static class CIAndroidBuild
    {
        private const string ScenePath = "Assets/Scenes/Bootstrap.unity";
        private const string OutputPath = "Build/Android/OverPeak.apk";

        public static void PerformBuild()
        {
            Debug.Log("OverPeak CI: generating the prototype scene.");
            PhaseOneSceneBuilder.CreateScene();

            if (!File.Exists(ScenePath))
                throw new FileNotFoundException("The generated bootstrap scene was not found.", ScenePath);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };

            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                throw new BuildFailedException("Unity could not switch the active build target to Android.");

            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.useCustomKeystore = false;

            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = OutputPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            Debug.Log("OverPeak CI: starting Android ARM64 IL2CPP APK build.");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Android build failed: " + report.summary.result +
                    " (" + report.summary.totalErrors + " errors). See the Editor.log for details.");

            Debug.Log("OverPeak CI: APK created at " + OutputPath +
                " (" + report.summary.totalSize + " bytes).");
        }
    }
}
