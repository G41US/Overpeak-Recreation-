using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
namespace OverPeak.EditorTools
{
    public static class EnvironmentAssetSetup
    {
        private const string Root="Assets/Resources/Environment";
        public static void Prepare()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var source=Root+"/Sources";
            var surfaces=Root+"/Surfaces";
            if(Directory.Exists(surfaces))foreach(var f in Directory.GetFiles(surfaces))
            {
                if(f.EndsWith(".meta"))continue;
                var importer=AssetImporter.GetAtPath(f.Replace('\\','/')) as TextureImporter;
                if(importer==null)continue;
                bool normal=Path.GetFileName(f).Contains("Normal");
                importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
                importer.sRGBTexture=!normal;importer.wrapMode=TextureWrapMode.Repeat;importer.maxTextureSize=1024;importer.mipmapEnabled=true;var android=importer.GetPlatformTextureSettings("Android");android.overridden=true;android.maxTextureSize=1024;android.format=TextureImporterFormat.ASTC_6x6;android.compressionQuality=80;importer.SetPlatformTextureSettings(android);importer.SaveAndReimport();
            }
            if(!Directory.Exists(source))return;
            Directory.CreateDirectory(Root+"/Vehicles");Directory.CreateDirectory(Root+"/Buildings");Directory.CreateDirectory(Root+"/Props");AssetDatabase.Refresh();
            foreach(var dir in Directory.GetDirectories(source))
            {
                bool building=Path.GetFileName(dir).StartsWith("Building",StringComparison.Ordinal);
                bool prop=Path.GetFileName(dir).StartsWith("Prop",StringComparison.Ordinal);
                var path=(dir+(building?"/Building.fbx":prop?"/Prop.fbx":"/Car.fbx")).Replace('\\','/');
                if(!File.Exists(path))continue;
                GameObject obj=null;
                try
                {
                    var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if(model==null)continue;
                    obj=UnityEngine.Object.Instantiate(model);
                    string role=Path.GetFileName(dir);
                    ExplicitCharacterMaterials.Apply(obj,path,role,false);
                    PrefabUtility.SaveAsPrefabAsset(obj,Root+(building?"/Buildings/":prop?"/Props/":"/Vehicles/")+role+".prefab");
                    Debug.Log("Prepared licensed "+(building?"building: ":"vehicle: ")+role);
                }
                catch(Exception ex){Debug.LogWarning("Vehicle skipped: "+ex);}
                finally{if(obj!=null)UnityEngine.Object.DestroyImmediate(obj);}
            }
            AssetDatabase.SaveAssets();
        }
    }
}
