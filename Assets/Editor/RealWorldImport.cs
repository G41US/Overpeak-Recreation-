using System;
using System.IO;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace OverPeak.EditorTools
{
    public sealed class RealWorldImport : EditorWindow
    {
        private string bounds="-74.0105,40.7065,-74.0035,40.7115";
        private UnityWebRequest request;
        private UnityWebRequestAsyncOperation operation;
        private const string Folder="Assets/Resources/RealWorld";
        [MenuItem("OverPeak/Import Real World Assets")]
        public static void Open()=>GetWindow<RealWorldImport>("Real World Assets");
        private void OnGUI()
        {
            EditorGUILayout.HelpBox("OpenStreetMap: west,south,east,north. Default: small Lower Manhattan area. Download once, then the game uses offline data.",MessageType.Info);
            bounds=EditorGUILayout.TextField("Bounding box",bounds);
            if(operation==null)
            {
                if(GUILayout.Button("Download OSM map"))BeginDownload();
                if(GUILayout.Button("Import local .osm XML")){var f=EditorUtility.OpenFilePanel("OSM map","","osm,xml");if(!string.IsNullOrEmpty(f))try{SaveMap(File.ReadAllBytes(f));}catch(Exception ex){Debug.LogError(ex.Message);}}
            }
            else EditorGUILayout.LabelField("Downloading map…",request.downloadProgress.ToString("P0"));
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Select an imported, clothed FBX or configured humanoid prefab in the Project window. A rig + Animator Controller is required for animated characters.",MessageType.Info);
            if(GUILayout.Button("Set selected model as hero"))SaveModel("Hero");
            if(GUILayout.Button("Set selected model as enemy"))SaveModel("Enemy");
            for(int i=0;i<4;i++){int n=i;if(GUILayout.Button("Set selected model as costume "+n))SaveModel("Hero"+n);}
        }
        private void BeginDownload()
        {
            string[] parts=bounds.Split(',');var v=new double[4];
            if(parts.Length!=4){Debug.LogError("Expected west,south,east,north");return;}
            for(int i=0;i<4;i++)if(!double.TryParse(parts[i],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v[i])){Debug.LogError("Invalid coordinate");return;}
            if(v[0]<-180||v[2]>180||v[1]<-85||v[3]>85||v[2]<=v[0]||v[3]<=v[1]||v[2]-v[0]>.015||v[3]-v[1]>.015){Debug.LogError("Choose a smaller valid area (max .015 degrees each side)");return;}
            string url="https://api.openstreetmap.org/api/0.6/map?bbox="+string.Join(",",Array.ConvertAll(v,x=>x.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            request=UnityWebRequest.Get(url);request.timeout=60;operation=request.SendWebRequest();EditorApplication.update+=Poll;
        }
        private void Poll()
        {
            if(operation==null||!operation.isDone){Repaint();return;}
            try{if(request.result!=UnityWebRequest.Result.Success)throw new Exception(request.error);SaveMap(request.downloadHandler.data);}catch(Exception ex){Debug.LogError("Map import failed: "+ex.Message);}finally{Cleanup();}
        }
        private void Cleanup(){EditorApplication.update-=Poll;if(request!=null)request.Dispose();request=null;operation=null;Repaint();}
        private void OnDisable(){if(request!=null)request.Abort();Cleanup();}
        private static void SaveMap(byte[] data)
        {
            if(data.Length>25*1024*1024)throw new Exception("Map exceeds 25 MB");
            using(var stream=new MemoryStream(data)){var xml=XDocument.Load(stream);if(xml.Root==null||xml.Root.Name.LocalName!="osm")throw new Exception("Expected OSM XML");}
            Directory.CreateDirectory(Folder);File.WriteAllBytes(Folder+"/City.xml",data);
            File.WriteAllText(Folder+"/MapAttribution.txt","© OpenStreetMap contributors. Open Database License (ODbL): https://www.openstreetmap.org/copyright\nDownloaded/imported "+DateTime.UtcNow.ToString("u"));
            AssetDatabase.Refresh();Debug.Log("Saved offline map data in "+Folder+"/City.xml");
        }
        private static void SaveModel(string name)
        {
            var asset=Selection.activeObject as GameObject;if(asset==null||!EditorUtility.IsPersistent(asset)){Debug.LogError("Select a model or prefab in the Project window.");return;}
            Directory.CreateDirectory(Folder);AssetDatabase.Refresh();
            var obj=Instantiate(asset);
            try
            {
                if(obj.GetComponentInChildren<SkinnedMeshRenderer>()==null){Debug.LogError("Model has no skinned mesh; import a rigged FBX.");return;}
                var animator=obj.GetComponentInChildren<Animator>();
                if(animator==null||animator.avatar==null||!animator.avatar.isValid||!animator.avatar.isHuman){Debug.LogError("Configure a valid Humanoid Avatar in the FBX Rig tab first.");return;}
                if(animator.runtimeAnimatorController==null)Debug.LogWarning("No Animator Controller; assign one to the prefab for movement animations.");
                PrefabUtility.SaveAsPrefabAsset(obj,Folder+"/"+name+".prefab");AssetDatabase.SaveAssets();
            }
            finally{DestroyImmediate(obj);}
        }
    }
}
