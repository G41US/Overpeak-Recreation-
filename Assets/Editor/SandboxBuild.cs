using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using OverPeak.Sandbox;

namespace OverPeak.EditorTools
{
    public static class SandboxBuild
    {
        public const string ScenePath = "Assets/Scenes/PlayableSandbox.unity";
        [MenuItem("OverPeak/Create Playable Sandbox")]
        public static void CreateScene()
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Sandbox Game").AddComponent<SandboxGame>();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new System.Exception("Could not save sandbox scene");
            EditorBuildSettings.scenes = new[]{new EditorBuildSettingsScene(ScenePath,true)};
            AssetDatabase.SaveAssets();
        }
        [MenuItem("OverPeak/Build Android APK")]
        public static void BuildAndroid()
        {
            if (!File.Exists(ScenePath)) CreateScene();
            PlayerSettings.companyName="G41US";
            PlayerSettings.productName="Peak Sandbox";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android,"com.g41us.peaksandbox");
            PlayerSettings.defaultInterfaceOrientation=UIOrientation.LandscapeLeft;
            PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            EditorUserBuildSettings.buildAppBundle=false;
            Directory.CreateDirectory("Build/Android");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{ScenePath},locationPathName="Build/Android/PeakSandbox.apk",target=BuildTarget.Android,options=BuildOptions.None});
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)throw new System.Exception("Android build failed: "+report.summary.result);
        }
    }
}
