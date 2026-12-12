using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace OverPeak.EditorTools
{
    public static class OverPeakBuild
    {
        private const string ScenePath = "Assets/Scenes/Bootstrap.unity";
        private const string OutputPath = "build/Android/OverPeak-Recreation.apk";

        // Called by game-ci: Unity -executeMethod OverPeak.EditorTools.OverPeakBuild.Android
        public static void Android()
        {
            PhaseOneSceneBuilder.CreateScene();

            PlayerSettings.companyName = "G41US";
            PlayerSettings.productName = "OverPeak Recreation";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.g41us.overpeakrecreation");
            PlayerSettings.bundleVersion = "0.1." + (Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER") ?? "0");
            if (int.TryParse(Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER"), out var code) && code > 0)
                PlayerSettings.Android.bundleVersionCode = code;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.forceInternetPermission = true;
            EditorUserBuildSettings.buildAppBundle = false;

            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = OutputPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Android build failed: " + report.summary.result);
            Debug.Log("OverPeak Recreation APK built at " + OutputPath);
        }
    }
}
