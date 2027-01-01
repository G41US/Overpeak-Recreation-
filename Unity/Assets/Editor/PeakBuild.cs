using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace OverPeak.EditorTools
{
    public static class PeakBuild
    {
        const string ScenePath="Assets/Scenes/NewYork.unity";

        [MenuItem("OverPeak/1   Prepare New York scene")]
        public static void Prepare()
        {
            string[] recovered={"Hero","Tracks"};
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach(string n in recovered)if(!Resources.Load<TextAsset>("RecoveredFlight/"+n))throw new Exception("Run python Tools/restore_recovered_hero.py from the repository root first: "+n);
            foreach(string n in new[]{"Suit_Alt","Eye"})if(!Resources.Load<Texture2D>("RecoveredFlight/"+n))throw new Exception("Recovered texture missing: "+n);
            foreach(string n in new[]{"Button_Hover","Button_Attack","Button_Boost","Button_Laser","Button_Force","Tutorial_Button_FlightLock","Knob"})if(!Resources.Load<Texture2D>("RecoveredFlight/Controls/"+n))throw new Exception("Recovered control missing: "+n);
            if(!Resources.Load<TextAsset>("RecoveredPedestrians/index"))throw new Exception("Run python Tools/restore_recovered_pedestrians.py first");
            Keep();CityGraphicsAssets.Prepare();GeneratedHumanoidSetup.Prepare();Vehicles();RecoveredTrafficAssets.Prepare();RecoveredTransportAssets.Prepare();CitySetup.Prepare();
            if(Resources.Load<GameObject>("RealWorld/Hero0")||Resources.Load<GameObject>("RealWorld/LicensedHero"))throw new Exception("Previous player hero prefab present. Clean generated hero assets before building.");
            Directory.CreateDirectory("Assets/Scenes");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var camera=new GameObject("Camera",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();camera.tag="MainCamera";camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.05f,.07f,.11f);
            // Fog and ambient mode are set at runtime; saving them here keeps their shader variants in the build.
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.ambientMode=AmbientMode.Trilight;
            new GameObject("Game").AddComponent<CityGame>();
            if(!EditorSceneManager.SaveScene(scene,ScenePath))throw new Exception("Could not save the scene");
            EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)};AssetDatabase.SaveAssets();
        }

        // Shaders that are only looked up by name at runtime would otherwise be left out of the player.
        static void Keep()
        {
            const string folder="Assets/Resources/Kept";Directory.CreateDirectory(folder);AssetDatabase.Refresh();
            foreach(var n in new[]{"Standard","Sprites/Default","Skybox/Procedural","Peak/RecoveredCape"})Save(new Material(Shader.Find(n)),folder+"/"+n.Replace("/","")+".mat");
            var palette=Shader.Find("Peak/SuitPalette");if(palette)Save(new Material(palette),folder+"/SuitPalette.mat");
            var particles=Shader.Find("Particles/Standard Unlit");if(particles)Save(new Material(particles),folder+"/FlightParticles.mat");
            var glow=new Material(Shader.Find("Standard"));glow.EnableKeyword("_EMISSION");glow.SetColor("_EmissionColor",Color.white);Save(glow,folder+"/Glow.mat");
            const string post="Assets/Resources/PeakPostProcessResources.asset";
            if(!AssetDatabase.LoadMainAssetAtPath(post))
            {
                var found=AssetDatabase.FindAssets("t:PostProcessResources");
                if(found.Length==0||!AssetDatabase.CopyAsset(AssetDatabase.GUIDToAssetPath(found[0]),post))throw new Exception("Post-processing resources not found");
            }
            foreach(var target in new[]{NamedBuildTarget.Android,NamedBuildTarget.Standalone})foreach(GraphicsTier tier in Enum.GetValues(typeof(GraphicsTier)))
            {
                var t=EditorGraphicsSettings.GetTierSettings(target,tier);t.hdr=true;t.hdrMode=CameraHDRMode.FP16;t.cascadedShadowMaps=true;t.reflectionProbeBoxProjection=false;EditorGraphicsSettings.SetTierSettings(target,tier,t);
            }
        }
        static void Save(Material m,string path){if(!AssetDatabase.LoadAssetAtPath<Material>(path))AssetDatabase.CreateAsset(m,path);}

        static void Vehicles()
        {
            const string root="Assets/Resources/Environment";if(!Directory.Exists(root+"/Sources"))return;
            Directory.CreateDirectory(root+"/Vehicles");AssetDatabase.Refresh();
            foreach(var dir in Directory.GetDirectories(root+"/Sources"))
            {
                string name=Path.GetFileName(dir),path=(dir+"/Car.fbx").Replace('\\','/');var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!model)continue;
                var car=UnityEngine.Object.Instantiate(model);
                try{ExplicitCharacterMaterials.Apply(car,path,name,false);PrefabUtility.SaveAsPrefabAsset(car,root+"/Vehicles/"+name+".prefab");}
                catch(Exception e){Debug.LogWarning("Vehicle skipped: "+name+": "+e.Message);}
                finally{UnityEngine.Object.DestroyImmediate(car);}
            }
        }
        // Prefabs keep what they need; the source models must not be packed a second time as loadable resources.
        static void MoveSources()
        {
            const string target="Assets/PreparedSources";if(!AssetDatabase.IsValidFolder(target))AssetDatabase.CreateFolder("Assets","PreparedSources");
            foreach(var path in new[]{"Assets/Resources/RealWorld/Generated","Assets/Resources/Environment/Sources","Assets/Resources/NYC/facades"})
            {
                string to=target+"/"+Path.GetFileName(path);if(!AssetDatabase.IsValidFolder(path)||AssetDatabase.IsValidFolder(to))continue;
                string error=AssetDatabase.MoveAsset(path,to);if(!string.IsNullOrEmpty(error))throw new Exception(error);
            }
            AssetDatabase.SaveAssets();
        }
        static void Build(BuildPlayerOptions o)
        {
            // The hero-only recovered assets live in RecoveredFlight; reject the legacy full checkpoint to avoid duplicate content.
            foreach(var n in new[]{"Motions","OriginalTextures","Controls","RecoveredHero.json","OriginalAvatarTpose.json"})if(Directory.Exists("Assets/Resources/"+n)||File.Exists("Assets/Resources/"+n))throw new Exception("Remove Assets/Resources/"+n+" before building");
            MoveSources();Directory.CreateDirectory(Path.GetDirectoryName(o.locationPathName));o.scenes=new[]{ScenePath};
            var report=BuildPipeline.BuildPlayer(o);if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Build failed: "+report.summary.result);
        }

        [MenuItem("OverPeak/2   Build Android APK")]
        public static void Android()
        {
            Prepare();
            PlayerSettings.productName="Peak";PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"com.g41us.peaksandbox");
            PlayerSettings.bundleVersion="1.0.3";PlayerSettings.Android.bundleVersionCode=19;
            PlayerSettings.defaultInterfaceOrientation=UIOrientation.AutoRotation;PlayerSettings.allowedAutorotateToLandscapeLeft=PlayerSettings.allowedAutorotateToLandscapeRight=true;PlayerSettings.allowedAutorotateToPortrait=PlayerSettings.allowedAutorotateToPortraitUpsideDown=false;
            PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel26;PlayerSettings.Android.targetSdkVersion=AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.OpenGLES3});
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android,ManagedStrippingLevel.Minimal);PlayerSettings.Android.forceInternetPermission=true;EditorUserBuildSettings.buildAppBundle=false;Sign();
            Build(new BuildPlayerOptions{locationPathName="Build/Android/PeakSandbox.apk",target=BuildTarget.Android,options=BuildOptions.CompressWithLz4HC});
        }
        // CI only: a desktop player that flies through the city and saves pictures (see AutoTest).
        public static void TestPlayer()
        {
            Prepare();
            PlayerSettings.productName="Peak";PlayerSettings.bundleVersion="1.0.3";PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64,false);PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64,new[]{GraphicsDeviceType.OpenGLCore});
            PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.runInBackground=true;
            Build(new BuildPlayerOptions{locationPathName="Build/Test/PeakTest",target=BuildTarget.StandaloneLinux64,options=BuildOptions.Development,extraScriptingDefines=new[]{"PEAK_AUTOTEST"}});
        }
        // The fixed key lets an update install over the previous app. Without it the APK gets a debug signature.
        static void Sign()
        {
            string Value(string name,string env){var a=Environment.GetCommandLineArgs();int i=Array.IndexOf(a,"-"+name);return i>=0&&i<a.Length-1&&a[i+1]!=""?a[i+1]:Environment.GetEnvironmentVariable(env);}
            string file=Value("androidKeystoreName","ANDROID_KEYSTORE_NAME"),pass=Value("androidKeystorePass","ANDROID_KEYSTORE_PASS"),alias=Value("androidKeyaliasName","ANDROID_KEYALIAS_NAME"),aliasPass=Value("androidKeyaliasPass","ANDROID_KEYALIAS_PASS");
            bool key=!string.IsNullOrEmpty(file)&&File.Exists(Path.GetFullPath(file))&&!string.IsNullOrEmpty(pass)&&!string.IsNullOrEmpty(alias);PlayerSettings.Android.useCustomKeystore=key;
            if(!key){Debug.LogWarning("PEAK: debug signature, this APK cannot update earlier installs");return;}
            PlayerSettings.Android.keystoreName=Path.GetFullPath(file);PlayerSettings.Android.keystorePass=pass;PlayerSettings.Android.keyaliasName=alias;PlayerSettings.Android.keyaliasPass=string.IsNullOrEmpty(aliasPass)?pass:aliasPass;Debug.Log("PEAK: release signature");
        }
    }
}
