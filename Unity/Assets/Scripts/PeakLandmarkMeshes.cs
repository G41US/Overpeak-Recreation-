using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using UnityEngine;

// Four original user-supplied 0.72 meshes, stored as compact indexed geometry.
// No executable, material shader, texture or audio was copied. The source-space
// mesh scale is adapted to the actual NYC scene; materials are newly made.
public static class PeakLandmarkMeshes
{
    static readonly Dictionary<int, Mesh> meshes=new Dictionary<int, Mesh>();
    static bool loaded;
    public static int Count{get{Load();return meshes.Count;}}
    public static Mesh Get(int id){Load();return meshes.TryGetValue(id,out Mesh m)?m:null;}
    static void Load()
    {
        if(loaded)return;loaded=true;
        try
        {
            var asset=Resources.Load<TextAsset>("RecoveredDestruction/LandmarkMeshes");if(!asset)throw new InvalidDataException("landmark geometry missing");
            using(var stream=new GZipStream(new MemoryStream(asset.bytes),CompressionMode.Decompress))
            using(var r=new BinaryReader(stream))
            {
                if(new string(r.ReadChars(4))!="PLM1"||r.ReadInt32()!=4)throw new InvalidDataException("landmark packet header");
                for(int i=0;i<4;i++)
                {
                    int id=r.ReadInt32(),n=r.ReadInt32(),count=r.ReadInt32();
                    if((id!=497&&id!=985&&id!=792&&id!=809)||n<3||n>2500||count<3||count>12000||count%3!=0||meshes.ContainsKey(id))throw new InvalidDataException("landmark mesh header");
                    var verts=new Vector3[n];var indices=new int[count];
                    for(int j=0;j<n;j++){Vector3 p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());if(float.IsNaN(p.sqrMagnitude)||float.IsInfinity(p.sqrMagnitude)||p.sqrMagnitude>10000)throw new InvalidDataException("mesh coordinate");verts[j]=p;}
                    for(int j=0;j<count;j++){indices[j]=r.ReadUInt16();if(indices[j]>=n)throw new InvalidDataException("mesh index");}
                    var m=new Mesh{name="Original 0.72 mesh "+id,vertices=verts,triangles=indices};m.RecalculateNormals();m.RecalculateBounds();meshes.Add(id,m);
                }
            }
            Debug.Log("PeakLandmarks: "+meshes.Count+" original geometry variants");
        }
        catch(Exception e){Debug.LogWarning("PeakLandmarks: "+e.Message);foreach(var m in meshes.Values)UnityEngine.Object.Destroy(m);meshes.Clear();}
    }
    public static Transform Visual(string name,Transform parent,int id,Material mat,Vector3 centre,Vector3 targetSize)
    {
        var mesh=Get(id);if(!mesh)return null;
        var o=new GameObject(name);o.transform.SetParent(parent,false);
        Vector3 b=mesh.bounds.size;
        o.transform.localScale=new Vector3(targetSize.x/Mathf.Max(.001f,b.x),targetSize.y/Mathf.Max(.001f,b.y),targetSize.z/Mathf.Max(.001f,b.z));
        o.transform.localPosition=centre-Vector3.Scale(mesh.bounds.center,o.transform.localScale);o.AddComponent<MeshFilter>().sharedMesh=mesh;o.AddComponent<MeshRenderer>().sharedMaterial=mat;
        return o.transform;
    }
}
