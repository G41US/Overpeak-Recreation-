using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using System.IO;
using System;

public static class FlightProject {
 const string PathName="Assets/Patrol.unity";
 [MenuItem("OverPeak/1   Create patrol scene")]
 public static void Create(){
  if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
  if(!Application.isBatchMode && File.Exists(PathName)&&!EditorUtility.DisplayDialog("Regenerate patrol?", "This replaces the generated Patrol scene. Save custom edits under a different name first.","Regenerate","Cancel"))return;
  var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
  RecoveredCity.Build();
  var sun=new GameObject("Evening sun").AddComponent<Light>();
  sun.type=LightType.Directional;sun.transform.rotation=Quaternion.Euler(37,-38,0);
  sun.shadows=LightShadows.Soft;sun.intensity=1.16f;sun.color=new Color(1,.88f,.74f);
  RenderSettings.sun=sun;RenderSettings.ambientMode=AmbientMode.Trilight;
  RenderSettings.ambientSkyColor=new Color(.64f,.73f,.88f);
  RenderSettings.ambientEquatorColor=new Color(.52f,.55f,.64f);
  RenderSettings.ambientGroundColor=new Color(.28f,.26f,.27f);
  RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.fogDensity=.00122f;
  RenderSettings.fogColor=new Color(.68f,.81f,.93f);
  var cam=new GameObject("Chase",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();
  cam.tag="MainCamera";cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=RenderSettings.fogColor;
  cam.farClipPlane=2250;
  var visual=RecoveredHero.Build();
  visual.name="Visual";
  if(!AssetDatabase.IsValidFolder("Assets/HeroGenerated"))AssetDatabase.CreateFolder("Assets","HeroGenerated");
  foreach(var r in visual.GetComponentsInChildren<SkinnedMeshRenderer>()){
   r.sharedMesh=Persist(r.sharedMesh,r.name+".asset");
   var mats=r.sharedMaterials;
   for(int i=0;i<mats.Length;i++)mats[i]=Persist(mats[i],r.name+i+".mat");
   r.sharedMaterials=mats;
  }
  visual.AddComponent<HeroMotion>();
  var player=new GameObject("Player").AddComponent<RecoveredPlayer>();
  visual.transform.SetParent(player.transform,false);
  player.transform.position=player.spawn;
  cam.transform.position=player.spawn+new Vector3(.83f,1.85f,-5.1f);
  new GameObject("Patrol").AddComponent<RecoveredPatrol>();
  if(UnityEngine.Object.FindObjectsByType<RecoveredBuilding>(FindObjectsSortMode.None).Length!=927)throw new Exception("Unexpected district count");
  if(!EditorSceneManager.SaveScene(scene,PathName))throw new Exception("Unable to save patrol scene");
  EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(PathName,true)};
  AssetDatabase.SaveAssets();
 }
 static T Persist<T>(T value,string file) where T:UnityEngine.Object{
  string path="Assets/HeroGenerated/"+file;
  T old=AssetDatabase.LoadAssetAtPath<T>(path);
  if(!old){AssetDatabase.CreateAsset(value,path);return value;}
  EditorUtility.CopySerialized(value,old);EditorUtility.SetDirty(old);
  UnityEngine.Object.DestroyImmediate(value);return old;
 }
 [MenuItem("OverPeak/2   Build Android APK")]
 public static void Android(){
  if(!File.Exists(PathName))Create();
  if(!File.Exists(PathName))return;
  if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android)throw new Exception("Switch to Android in Build Profiles first.");
  PlayerSettings.productName="District Patrol";
  PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android,"com.g41us.districtpatrol");
  PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
  PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
  PlayerSettings.defaultInterfaceOrientation=UIOrientation.LandscapeLeft;
  EditorUserBuildSettings.buildAppBundle=false;
  Directory.CreateDirectory("Build");
  var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{PathName},locationPathName="Build/DistrictPatrol.apk",target=BuildTarget.Android,options=BuildOptions.None});
  if(result.summary.result!=BuildResult.Succeeded)throw new Exception("Build failed. Check the Unity build log.");
 }
}
