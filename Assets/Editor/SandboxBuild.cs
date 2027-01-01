using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor.Rendering;
using OverPeak.Sandbox;

namespace OverPeak.EditorTools
{
    public static class SandboxBuild
    {
        public const string ScenePath = "Assets/Scenes/PlayableSandbox.unity";
        [MenuItem("OverPeak/Create Playable Sandbox")]
        public static void CreateScene()
        {
            PrepareProject();
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera=new GameObject("Startup Camera").AddComponent<Camera>();
            camera.tag="MainCamera";camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.07f,.12f,.20f);
            // Fog and ambient modes are set at runtime; saving them here keeps their shader variants in the build.
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.ambientMode=AmbientMode.Trilight;
            new GameObject("Sandbox Game").AddComponent<SandboxGame>();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new System.Exception("Could not save sandbox scene");
            EditorBuildSettings.scenes = new[]{new EditorBuildSettingsScene(ScenePath,true)};
            AssetDatabase.SaveAssets();
        }
        private static void PrepareProject()
        {
            // Retain dynamically selected shaders in Android player builds.
            Directory.CreateDirectory("Assets/Resources/SandboxShaders");
            Directory.CreateDirectory("Assets/Resources/SandboxPrimitives");
            AssetDatabase.Refresh();
            foreach(PrimitiveType type in System.Enum.GetValues(typeof(PrimitiveType)))
            {
                string path="Assets/Resources/SandboxPrimitives/"+type+".asset";
                if(AssetDatabase.LoadAssetAtPath<Mesh>(path)!=null)continue;
                var primitive=GameObject.CreatePrimitive(type);
                try{var mesh=Object.Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);mesh.name=type.ToString();AssetDatabase.CreateAsset(mesh,path);}
                finally{Object.DestroyImmediate(primitive);}
            }
            string[] shaderNames = {"Standard","Sprites/Default","Universal Render Pipeline/Lit","Skybox/Procedural","Particles/Standard Unlit"};
            for (int i=0;i<shaderNames.Length;i++)
            {
                string path = "Assets/Resources/SandboxShaders/Shader"+i+".mat";
                var shader = Shader.Find(shaderNames[i]);
                if(shader!=null && AssetDatabase.LoadAssetAtPath<Material>(path)==null)
                    AssetDatabase.CreateAsset(new Material(shader),path);
            }
            // Runtime materials use these Standard shader keywords; keep their variants in the build.
            foreach(var keywords in new[]{"_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A","_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A _EMISSION","_EMISSION","_ALPHATEST_ON"})
            {
                string variantPath="Assets/Resources/SandboxShaders/Variant"+keywords.Replace(" ","")+".mat";
                if(AssetDatabase.LoadAssetAtPath<Material>(variantPath)!=null)continue;
                var m=new Material(Shader.Find("Standard"));
                foreach(var keyword in keywords.Split(' '))m.EnableKeyword(keyword);
                if(keywords=="_ALPHATEST_ON"){m.SetFloat("_Mode",1);m.SetOverrideTag("RenderType","TransparentCutout");m.renderQueue=2450;}
                if(keywords.Contains("_SMOOTHNESS"))m.SetFloat("_SmoothnessTextureChannel",1);
                if(keywords.Contains("_EMISSION"))m.SetColor("_EmissionColor",Color.white);
                AssetDatabase.CreateAsset(m,variantPath);
            }
            // Runtime-added PostProcessLayer needs its shader resources loadable in the player.
            const string postResources="Assets/Resources/PeakPostProcessResources.asset";
            if(AssetDatabase.LoadMainAssetAtPath(postResources)==null)
            {
                var found=AssetDatabase.FindAssets("t:PostProcessResources");
                if(found.Length==0)throw new System.Exception("Post Processing package resources not found");
                if(!AssetDatabase.CopyAsset(AssetDatabase.GUIDToAssetPath(found[0]),postResources))throw new System.Exception("Could not copy post-processing resources");
            }
            foreach(GraphicsTier tier in System.Enum.GetValues(typeof(GraphicsTier)))
            {
                var tierSettings=EditorGraphicsSettings.GetTierSettings(UnityEditor.Build.NamedBuildTarget.Android,tier);
                tierSettings.hdr=true;tierSettings.hdrMode=CameraHDRMode.FP16;tierSettings.cascadedShadowMaps=true;
                EditorGraphicsSettings.SetTierSettings(UnityEditor.Build.NamedBuildTarget.Android,tier,tierSettings);
            }
            // Input backend must be fixed before editor startup, not changed during BuildPlayer.
#if !ENABLE_INPUT_SYSTEM
            throw new System.InvalidOperationException("Enable the new Input System in Player Settings and restart Unity before building.");
#endif
            AssetDatabase.SaveAssets();
        }
        // Keep dependencies referenced by prefabs, but do not package every source
        // archive, duplicate texture and model as an independently loadable Resource.
        private static void RelocateSourceAssets()
        {
            const string target="Assets/GeneratedRuntimeData";
            if(!AssetDatabase.IsValidFolder(target))AssetDatabase.CreateFolder("Assets","GeneratedRuntimeData");
            foreach(var path in new[]{"Assets/Resources/RealWorld/Generated","Assets/Resources/Environment/Sources"})
            {
                if(!AssetDatabase.IsValidFolder(path))continue;
                string dest=target+"/"+Path.GetFileName(path);
                if(AssetDatabase.IsValidFolder(dest))throw new System.Exception("Duplicate source asset folder: "+dest);
                string error=AssetDatabase.MoveAsset(path,dest);
                if(!string.IsNullOrEmpty(error))throw new System.Exception(error);
            }
            AssetDatabase.SaveAssets();
        }
        [MenuItem("OverPeak/Build Android APK")]
        public static void BuildAndroid()
        {
            PrepareProject();
            GeneratedHumanoidSetup.Prepare();
            EnvironmentAssetSetup.Prepare();
            CitySetup.Prepare();
            CreateScene();
            PlayerSettings.companyName="G41US";
            PlayerSettings.productName="Peak Sandbox";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android,"com.g41us.peaksandbox");
            PlayerSettings.defaultInterfaceOrientation=UIOrientation.LandscapeLeft;
            PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion=(AndroidSdkVersions)34;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3});
            ConfigureReleaseSigning();
            PlayerSettings.bundleVersion="1.0.0";
            PlayerSettings.Android.bundleVersionCode=16;
            PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.Android,ManagedStrippingLevel.Minimal);
            PlayerSettings.Android.forceInternetPermission=true;
            EditorUserBuildSettings.buildAppBundle=false;
            RelocateSourceAssets();
            Directory.CreateDirectory("Build/Android");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{ScenePath},locationPathName="Build/Android/PeakSandbox.apk",target=BuildTarget.Android,options=BuildOptions.CompressWithLz4HC});
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)throw new System.Exception("Android build failed: "+report.summary.result);
        }
    
        // CI only: a desktop player that flies through the city and saves pictures (see SandboxAutoTest).
        public static void BuildTestPlayer()
        {
            PrepareProject();
            GeneratedHumanoidSetup.Prepare();
            EnvironmentAssetSetup.Prepare();
            CitySetup.Prepare();
            CreateScene();
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64,new[]{UnityEngine.Rendering.GraphicsDeviceType.OpenGLCore});
            PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.runInBackground=true;
            RelocateSourceAssets();
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{ScenePath},locationPathName="Build/Test/PeakTest",target=BuildTarget.StandaloneLinux64,options=BuildOptions.Development,extraScriptingDefines=new[]{"PEAK_AUTOTEST"}});
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)throw new System.Exception("Test build failed: "+report.summary.result);
        }

        // A fixed key lets in-app updates install over the previous APK. Without the secret the build falls back to Unity's debug key.
        private static void ConfigureReleaseSigning()
        {
            string Arg(string name,string env)
            {
                var args=System.Environment.GetCommandLineArgs();
                for(int i=0;i<args.Length-1;i++)if(args[i]=="-"+name&&!string.IsNullOrEmpty(args[i+1]))return args[i+1];
                return System.Environment.GetEnvironmentVariable(env);
            }
            string file=Arg("androidKeystoreName","ANDROID_KEYSTORE_NAME"),pass=Arg("androidKeystorePass","ANDROID_KEYSTORE_PASS");
            string alias=Arg("androidKeyaliasName","ANDROID_KEYALIAS_NAME"),aliasPass=Arg("androidKeyaliasPass","ANDROID_KEYALIAS_PASS");
            string path=string.IsNullOrEmpty(file)?null:Path.GetFullPath(file);
            if(path==null||!File.Exists(path)||string.IsNullOrEmpty(pass)||string.IsNullOrEmpty(alias))
            {
                PlayerSettings.Android.useCustomKeystore=false;
                Debug.LogWarning("Release keystore not configured; APK uses a debug signature and cannot update earlier installs.");
                return;
            }
            PlayerSettings.Android.useCustomKeystore=true;
            PlayerSettings.Android.keystoreName=path;PlayerSettings.Android.keystorePass=pass;
            PlayerSettings.Android.keyaliasName=alias;PlayerSettings.Android.keyaliasPass=string.IsNullOrEmpty(aliasPass)?pass:aliasPass;
            Debug.Log("Release keystore signing enabled.");
        }
}
}
