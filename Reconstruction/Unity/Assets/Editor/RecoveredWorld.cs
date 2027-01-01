using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Replays the exact 0.72 scene transforms, aligned to the prior reconstruction's +63m origin.
// Material IDs are represented with substitute Standard colors until original shaders can be recreated.
public static class RecoveredWorld {
    [Serializable] class Group { public string name; public float[] vertices,instances; public int[] indices; public int kind; }
    [Serializable] class World { public Group[] groups; }
    static string folder="Assets/CityGenerated/";
    static T Save<T>(T asset,string name) where T:UnityEngine.Object {
        string path=folder+name+".asset";asset.name=name;
        var old=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!old){AssetDatabase.CreateAsset(asset,path);return asset;}
        EditorUtility.CopySerialized(asset,old);EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(asset);return old;
    }
    static Color Shade(int k) => k switch {
        1=>new Color(.31f,.34f,.38f),2=>new Color(.30f,.43f,.27f),3=>new Color(.55f,.54f,.50f),5=>new Color(.075f,.23f,.33f),6=>new Color(.70f,.59f,.42f),_=>new Color(.45f,.45f,.45f)
    };
    public static bool Build(Transform parent) {
        const string path="Assets/Editor/RecoveredData/WorldGeometry.bytes";
        if(!File.Exists(path))return false;
        // JSON array wrapper is necessary for Unity JsonUtility.
        var world=JsonUtility.FromJson<World>("{\"groups\":"+File.ReadAllText(path)+"}");
        if(world==null||world.groups==null||world.groups.Length==0)return false;
        Shader shader=GraphicsSettings.currentRenderPipeline?Shader.Find("Universal Render Pipeline/Lit"):Shader.Find("Standard");
        if(!shader)throw new InvalidOperationException("Required surface shader unavailable.");
        var root=new GameObject("Original terrain and bridge geometry").transform;root.SetParent(parent,false);
        int groupIndex=0,count=0;
        foreach(var g in world.groups){
            var mat=Save(new Material(shader){color=Shade(g.kind)},"WorldMaterial_"+groupIndex);
            if(mat.HasProperty("_Glossiness"))mat.SetFloat("_Glossiness",g.kind==5?.45f:.12f);
            for(int o=0;o<g.instances.Length;o+=12){
                var m=g.instances;int n=g.vertices.Length/3;var v=new Vector3[n];
                for(int j=0;j<n;j++){int h=j*3;float x=g.vertices[h],y=g.vertices[h+1],z=g.vertices[h+2];v[j]=new Vector3(m[o]*x+m[o+1]*y+m[o+2]*z+m[o+3],m[o+4]*x+m[o+5]*y+m[o+6]*z+m[o+7],m[o+8]*x+m[o+9]*y+m[o+10]*z+m[o+11]);}
                int[] triangles=(int[])g.indices.Clone();
                float det=m[o]*(m[o+5]*m[o+10]-m[o+6]*m[o+9])-m[o+1]*(m[o+4]*m[o+10]-m[o+6]*m[o+8])+m[o+2]*(m[o+4]*m[o+9]-m[o+5]*m[o+8]);
                if(det<0)for(int k=0;k<triangles.Length;k+=3){int swap=triangles[k+1];triangles[k+1]=triangles[k+2];triangles[k+2]=swap;}
                var mesh=new Mesh{indexFormat=IndexFormat.UInt32};mesh.vertices=v;mesh.triangles=triangles;mesh.RecalculateNormals();mesh.RecalculateBounds();
                mesh=Save(mesh,"World_"+groupIndex+"_"+(o/12));
                var go=new GameObject(g.name+" "+o/12);go.transform.SetParent(root,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=mat;
                if(g.kind!=5)go.AddComponent<MeshCollider>().sharedMesh=mesh;
                count++;
            }
            groupIndex++;
        }
        // Water beneath normalized city base. No physics collider: avoids a false ground at sea level.
        var water=GameObject.CreatePrimitive(PrimitiveType.Plane);water.name="Preview water surface";water.transform.SetParent(root,false);water.transform.position=new Vector3(-800,-2,0);water.transform.localScale=new Vector3(900,1,900);water.GetComponent<Renderer>().sharedMaterial=Save(new Material(shader){color=Shade(5)},"WorldWater");UnityEngine.Object.DestroyImmediate(water.GetComponent<Collider>());
        Debug.Log("Recovered world rendered with "+count+" original scene instances.");return true;
    }
}
