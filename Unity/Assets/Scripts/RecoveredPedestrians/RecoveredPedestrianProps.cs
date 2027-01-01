using System;
using System.Collections.Generic;
using UnityEngine;

// Only five original registered visual props. Meshes/materials shared across pooled people,
// one non-colliding held prop GameObject per actor, hidden for distant LOD.
public static class RecoveredPedestrianProps
{
    [Serializable] sealed class Pack { public Spec[] props; }
    [Serializable] sealed class Spec { public string name;public int prefab,mesh;public float[] pos,norm,color,position,rotation,scale;public int[] tri; }
    public sealed class Model
    {
        public Mesh mesh;public Material material;public Vector3 position,scale;public Quaternion rotation;
    }
    static readonly Dictionary<string,Model> models=new Dictionary<string,Model>(StringComparer.OrdinalIgnoreCase);
    static bool loaded;
    static Vector3 V(float[] a,int i)=>new Vector3(a[i],a[i+1],a[i+2]);
    public static int VariantCount {get{EnsureLoaded();return models.Count;}}
    public static Model Get(string name){EnsureLoaded();return string.IsNullOrEmpty(name)?null:models.TryGetValue(name,out var m)?m:null;}
    static void EnsureLoaded()
    {
        if(loaded)return;loaded=true;
        var text=Resources.Load<TextAsset>("RecoveredPedestrianProps/Props");if(!text)return;
        try
        {
            var p=JsonUtility.FromJson<Pack>(text.text);if(p.props.Length!=5)throw new InvalidOperationException("Invalid NPC props");
            foreach(var d in p.props)
            {
                int n=d.pos.Length/3;
                if(n<3||n>1000||d.norm.Length!=d.pos.Length||d.tri.Length%3!=0)throw new InvalidOperationException("Invalid NPC prop "+d.name);
                var verts=new Vector3[n];var normals=new Vector3[n];bool good=true;
                for(int i=0;i<n;i++){verts[i]=V(d.pos,i*3);normals[i]=V(d.norm,i*3);good&=normals[i].sqrMagnitude>.1f;}
                foreach(int k in d.tri)if(k<0||k>=n)throw new InvalidOperationException("Invalid NPC prop indices");
                var mesh=new Mesh{name="Recovered "+d.name,vertices=verts,triangles=d.tri};if(good)mesh.normals=normals;else mesh.RecalculateNormals();mesh.RecalculateBounds();
                var shader=Shader.Find("Standard");var material=new Material(shader){name="NPC "+d.name,color=new Color(d.color[0],d.color[1],d.color[2],1)};
                material.SetFloat("_Glossiness",.28f);
                if(d.name=="Phone"){material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",Color.black);}
                // Phone and coffee retain registered original local hand offset/rotation. For simple free props use a grip offset.
                var pos=V(d.position,0);var rot=new Quaternion(d.rotation[0],d.rotation[1],d.rotation[2],d.rotation[3]).normalized;
                if(d.name=="Briefcase")pos=new Vector3(0,-.07f,0);
                if(d.name=="Apple"||d.name=="Brick")pos=new Vector3(0,.04f,.025f);
                models.Add(d.name,new Model{mesh=mesh,material=material,position=pos,rotation=rot,scale=V(d.scale,0)});
            }
            Debug.Log("PeakPed: five original registered handheld prop meshes loaded");
        }
        catch(Exception ex){Debug.LogWarning("NPC prop fallback: "+ex.Message);}
    }
}
