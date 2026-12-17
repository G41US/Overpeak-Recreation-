using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace OverPeak.EditorTools
{
    public static class ExplicitCharacterMaterials
    {
        [Serializable] private class Manifest { public Entry[] materials; public MeshEntry[] meshes; }
        [Serializable] private class MeshEntry {public string name;public string[] slots;}
        [Serializable] private class Entry
        {
            public string name, original, albedo, normal, alpha;
            public float[] color;
            public float metallic, roughness, cutoff;
            public bool doubleSided, vertexColors;
        }
        public static void Apply(GameObject model,string fbxPath,string role,bool requireTextures=true)
        {
            string folder=Path.GetDirectoryName(fbxPath).Replace('\\','/');
            string manifestPath=folder+"/MaterialManifest.json";
            if(!File.Exists(manifestPath))throw new Exception("Missing texture manifest: "+role);
            var data=JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
            var shader=Shader.Find("Standard");
            if(shader==null)throw new Exception("Standard shader unavailable");
            string dest=folder+"/UnityMaterials";
            Directory.CreateDirectory(dest);AssetDatabase.Refresh();
            var materials=new Dictionary<string,Material>(StringComparer.OrdinalIgnoreCase);
            foreach(var e in data.materials)
            {
                var vertexShader=!requireTextures&&e.vertexColors&&string.IsNullOrEmpty(e.albedo)?Shader.Find("Peak/VertexColorLit"):null;
                var m=new Material(vertexShader!=null?vertexShader:shader);
                var c=e.color;
                m.color=vertexShader!=null?Color.white:c!=null&&c.Length==4?new Color(c[0],c[1],c[2],c[3]):Color.white;
                m.SetFloat("_Metallic",e.metallic);
                m.SetFloat("_Glossiness",1-e.roughness);
                if(!string.IsNullOrEmpty(e.albedo))
                {
                    var tex=LoadTexture(folder+"/"+e.albedo,false);
                    m.mainTexture=tex;
                }
                if(!string.IsNullOrEmpty(e.normal))
                {
                    m.SetTexture("_BumpMap",LoadTexture(folder+"/"+e.normal,true));
                    m.EnableKeyword("_NORMALMAP");
                }
                if(e.alpha=="MASK")
                {
                    m.SetFloat("_Mode",1);m.SetFloat("_Cutoff",e.cutoff);
                    m.SetOverrideTag("RenderType","TransparentCutout");
                    m.EnableKeyword("_ALPHATEST_ON");m.renderQueue=2450;
                }
                else if(e.alpha=="BLEND")
                {
                    m.SetFloat("_Mode",3);m.SetOverrideTag("RenderType","Transparent");
                    m.SetInt("_SrcBlend",(int)BlendMode.One);m.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite",0);m.EnableKeyword("_ALPHAPREMULTIPLY_ON");m.renderQueue=3000;
                }
                string safe=new string((e.original??"Material").Select(ch=>char.IsLetterOrDigit(ch)?ch:'_').ToArray());
                m.name=e.name+"_"+safe;
                string path=dest+"/"+m.name+".mat";
                var existing=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(existing!=null){EditorUtility.CopySerialized(m,existing);UnityEngine.Object.DestroyImmediate(m);m=existing;}
                else AssetDatabase.CreateAsset(m,path);
                materials[e.name]=m;
            }
            int bound=0,textured=0,total=0;
            var meshMap=(data.meshes??Array.Empty<MeshEntry>()).ToDictionary(e=>e.name,e=>e.slots,StringComparer.OrdinalIgnoreCase);
            foreach(var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var mesh=renderer is SkinnedMeshRenderer skin?skin.sharedMesh:renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if(mesh==null||mesh.subMeshCount==0)continue;
                if(requireTextures && !(renderer is SkinnedMeshRenderer)){renderer.enabled=false;continue;}
                var slots=renderer.sharedMaterials;
                var meshKey=meshMap.Keys.FirstOrDefault(k=>renderer.name.StartsWith(k,StringComparison.OrdinalIgnoreCase)||mesh.name.StartsWith(k,StringComparison.OrdinalIgnoreCase));
                string[] sourceSlots=meshKey!=null?meshMap[meshKey]:null;
                for(int i=0;i<slots.Length;i++)
                {
                    total++;
                    string n=slots[i]!=null?slots[i].name:"";
                    var key=materials.Keys.FirstOrDefault(k=>n.Equals(k,StringComparison.OrdinalIgnoreCase)||n.StartsWith(k+" ",StringComparison.OrdinalIgnoreCase)||n.StartsWith(k+".",StringComparison.OrdinalIgnoreCase));
                    if(key==null && sourceSlots!=null && sourceSlots.Length==slots.Length && materials.ContainsKey(sourceSlots[i]))key=sourceSlots[i];
                    if(key==null)throw new Exception("Unmapped character material "+role+": "+n+" on "+renderer.name+" / "+mesh.name+" slot "+i+" of "+slots.Length);
                    slots[i]=materials[key];bound++;
                    if(slots[i].mainTexture!=null)textured++;
                }
                renderer.sharedMaterials=slots;
            }
            if((requireTextures&&textured==0)||bound!=total)throw new Exception("Missing character textures: "+role);
            Debug.Log("Character textures verified "+role+": "+textured+" textured slots / "+total);
            AssetDatabase.SaveAssets();
        }
        private static Texture2D LoadTexture(string path,bool normal)
        {
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(importer==null)throw new Exception("Texture importer missing: "+path);
            importer.maxTextureSize=1024;
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=!normal;importer.mipmapEnabled=true;
            importer.textureCompression=TextureImporterCompression.Compressed;
            var android=importer.GetPlatformTextureSettings("Android");android.overridden=true;android.maxTextureSize=1024;android.format=TextureImporterFormat.ASTC_6x6;android.compressionQuality=80;importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(texture==null)throw new Exception("Texture missing: "+path);
            return texture;
        }
    }
}
