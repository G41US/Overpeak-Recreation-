using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace OverPeak.EditorTools
{
    // The original prefab hierarchy is reduced to verified mesh parts, not original executable code.
    public static class RecoveredTrafficAssets
    {
        [Serializable] sealed class Pack {public int version;public Model[] vehicles,props;}
        [Serializable] sealed class Model {public string name;public Part[] parts,lod;public int root;}
        [Serializable] sealed class Part {public string name,source;public float[] positions,normals,uv,position,rotation,scale;public Submesh[] submeshes;public Look[] materials;}
        [Serializable] sealed class Submesh {public int[] indices;}
        [Serializable] sealed class Look {public string name;public float[] color;public float metallic,smoothness;}
        const string DataRoot="Assets/RecoveredTrafficGenerated";
        const string VehicleRoot="Assets/Resources/Environment/RecoveredVehicles";
        const string PropRoot="Assets/Resources/Environment/RecoveredProps";
        static Vector3 V(float[] a,int i=0)=>new Vector3(a[i],a[i+1],a[i+2]);
        static Quaternion Q(float[] a)=>new Quaternion(a[0],a[1],a[2],a[3]);
        static string Safe(string s){foreach(char c in Path.GetInvalidFileNameChars())s=s.Replace(c,'_');return s.Replace(' ','_');}
        static T Save<T>(T value,string path) where T:UnityEngine.Object
        {
            var old=AssetDatabase.LoadAssetAtPath<T>(path);
            if(!old){AssetDatabase.CreateAsset(value,path);return value;}
            EditorUtility.CopySerialized(value,old);EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(value);return old;
        }
        [MenuItem("OverPeak/Prepare recovered traffic and props")]
        public static void Prepare()
        {
            string archive=Path.GetFullPath(Path.Combine(Application.dataPath,"../../AssetPacks/RecoveredTraffic.json.gz"));
            if(!File.Exists(archive))throw new FileNotFoundException("Missing recovered traffic visual data",archive);
            using(var input=File.OpenRead(archive))using(var hash=SHA256.Create()){string actual=BitConverter.ToString(hash.ComputeHash(input)).Replace("-","").ToLowerInvariant();if(actual!="57f03f65961842d48ae7ac03f0dffaae82ad157475414182cadd4cfee626e1ac")throw new InvalidDataException("Recovered traffic checksum mismatch");}
            Pack pack;
            using(var f=File.OpenRead(archive))
            using(var z=new GZipStream(f,CompressionMode.Decompress))
            using(var reader=new StreamReader(z))
                pack=JsonUtility.FromJson<Pack>(reader.ReadToEnd());
            if(pack==null||pack.version!=1||pack.vehicles==null||pack.vehicles.Length!=11||pack.props==null||pack.props.Length!=4)throw new InvalidDataException("Expected 11 original traffic assemblies");
            foreach(var path in new[]{DataRoot,VehicleRoot,PropRoot})Directory.CreateDirectory(path);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var shader=Shader.Find("Standard");if(!shader)throw new Exception("Standard shader missing for recovered vehicle materials");
            foreach(var model in pack.vehicles)Build(model,VehicleRoot,shader,true);
            foreach(var model in pack.props)Build(model,PropRoot,shader,false);
            AssetDatabase.SaveAssets();
            Debug.Log("PeakTraffic: RECOVERED "+pack.vehicles.Length+" original vehicle meshes + "+pack.props.Length+" props");
        }
        static Renderer MakePart(Part p,Transform root,string prefix,Shader shader)
        {
            int n=p.positions.Length/3;if(n==0)throw new InvalidDataException(p.name+" empty mesh");
            var verts=new Vector3[n];for(int i=0;i<n;i++)verts[i]=V(p.positions,i*3);
            var mesh=new Mesh{name=p.name,indexFormat=n>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.vertices=verts;
            if(p.normals?.Length==n*3){var normals=new Vector3[n];for(int i=0;i<n;i++)normals[i]=V(p.normals,i*3);mesh.normals=normals;}
            if(p.uv?.Length==n*2){var uv=new Vector2[n];for(int i=0;i<n;i++)uv[i]=new Vector2(p.uv[i*2],p.uv[i*2+1]);mesh.uv=uv;}
            mesh.subMeshCount=p.submeshes.Length;for(int i=0;i<p.submeshes.Length;i++)mesh.SetTriangles(p.submeshes[i].indices,i,false);
            if(mesh.normals.Length!=n)mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go=new GameObject(p.name);go.transform.SetParent(root,false);go.transform.localPosition=V(p.position);go.transform.localRotation=Q(p.rotation);go.transform.localScale=V(p.scale);
            go.AddComponent<MeshFilter>().sharedMesh=Save(mesh,DataRoot+"/"+prefix+".asset");
            var mr=go.AddComponent<MeshRenderer>();var mats=new Material[p.submeshes.Length];
            for(int i=0;i<mats.Length;i++)
            {
                Look look=p.materials[Mathf.Min(i,p.materials.Length-1)];
                var material=new Material(shader){name=look.name,color=new Color(look.color[0],look.color[1],look.color[2],1)};
                material.SetFloat("_Metallic",look.metallic);material.SetFloat("_Glossiness",look.smoothness);
                mats[i]=Save(material,DataRoot+"/"+prefix+"_"+i+".mat");
            }
            mr.sharedMaterials=mats;return mr;
        }
        static void Build(Model model,string folder,Shader shader,bool traffic)
        {
            string name="Original_"+Safe(model.name);
            var root=new GameObject(name);List<Renderer> near=new List<Renderer>(),wheels=new List<Renderer>(),low=new List<Renderer>();
            try
            {
                for(int i=0;i<model.parts.Length;i++)
                {
                    var part=model.parts[i];var r=MakePart(part,root.transform,name+"_part"+i,shader);near.Add(r);
                    if(part.name.Contains("Wheel"))wheels.Add(r);
                }
                if(traffic)
                {
                    if(wheels.Count!=3)throw new InvalidDataException("Missing original wheel parts: "+model.name);
                    for(int i=0;i<model.lod.Length;i++)low.Add(MakePart(model.lod[i],root.transform,name+"_lod"+i,shader));
                    if(low.Count>0)
                    {
                        low.AddRange(wheels);
                        var lod=root.AddComponent<LODGroup>();
                        lod.SetLODs(new[]{new LOD(.055f,near.ToArray()),new LOD(.002f,low.ToArray())});
                        lod.RecalculateBounds();
                    }
                }
                // Keep collider data on independent root so CityLife can replace/use it for physics.
                Bounds b=near[0].bounds;foreach(var r in near)b.Encapsulate(r.bounds);
                var collider=root.AddComponent<BoxCollider>();collider.center=b.center;collider.size=b.size;
                PrefabUtility.SaveAsPrefabAsset(root,folder+"/"+name+".prefab");
                Debug.Log("PeakTraffic: "+model.name+" bounds "+b.size+" wheels="+wheels.Count);
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
