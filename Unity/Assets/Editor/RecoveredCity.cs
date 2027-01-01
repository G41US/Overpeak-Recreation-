using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEditor.SceneManagement;
using Object = UnityEngine.Object;

public static class RecoveredCity
{
    const string Output = "Assets/CityGenerated/";
    const string RootName = "Recovered District";
    public static readonly Vector3 Spawn = new Vector3(-1805,2,-1194);

    [Serializable] class City { public Group[] groups; public float[] props; }
    [Serializable] class Group
    {
        public string name;
        public float[] vertices, instances, bounds;
        public int[] indices;
    }

    // Preserve GUIDs when rebuilding the scene.
    static T Save<T>(T asset, string name) where T : Object
    {
        string path = Output + name + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<T>(path);
        asset.name = name;
        if (!old) { AssetDatabase.CreateAsset(asset,path); return asset; }
        EditorUtility.CopySerialized(asset,old);
        EditorUtility.SetDirty(old);
        Object.DestroyImmediate(asset);
        return old;
    }

    static Material Surface(string name, Color color, Texture texture = null)
    {
        Shader shader = GraphicsSettings.currentRenderPipeline
            ? Shader.Find("Universal Render Pipeline/Lit") : Shader.Find("Standard");
        if (!shader) throw new InvalidOperationException("Install URP or use the built-in render pipeline.");
        var mat = new Material(shader) { enableInstancing = true, color = color };
        if (texture) mat.mainTexture = texture;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness",.22f);
        return Save(mat,name);
    }

    static Texture2D Pattern(bool streets)
    {
        int n = streets ? 1024 : 256;
        var tex = new Texture2D(n,n,TextureFormat.RGBA32,true) { anisoLevel = 4, wrapMode = TextureWrapMode.Repeat };
        var pixels = new Color32[n*n];
        var rng = new System.Random(72);
        for (int j=0;j<n;j++) for(int i=0;i<n;i++)
        {
            float x = (i+.5f)/n, y = (j+.5f)/n;
            Color c;
            if (streets)
            {
                float a = Mathf.Abs(x-.5f)*128, b = Mathf.Abs(y-.5f)*128;
                float d = Mathf.Min(a,b), along = Mathf.Max(a,b);
                c = new Color(.24f,.26f,.29f);
                if (d > 7.5f)
                {
                    c = d < 7.85f ? new Color(.78f,.76f,.69f) : new Color(.51f,.5f,.48f);
                    if(i%16==0 || j%16==0) c *= .84f;
                }
                else if (along > 11)
                {
                    if (Mathf.Abs(d-.18f)<.09f) c = new Color(.98f,.69f,.19f);
                    if (Mathf.Abs(d-7)<.1f || (Mathf.Abs(d-3.5f)<.09f && along%10<4)) c = Color.white;
                }
                else if (along>8 && along<10 && d%1.1f<.58f) c = Color.white;
            }
            else
            {
                c = new Color(.88f,.86f,.81f);
                if(x>.09f && x<.91f && y>.22f && y<.92f)
                {
                    c = Color.Lerp(new Color(.13f,.22f,.32f),new Color(.49f,.70f,.87f),y);
                    if(Mathf.Abs(x-.5f)<.015f || Mathf.Abs(y-.78f)<.012f) c*=.48f;
                }
                if(y<.045f) c*=.62f;
            }
            c *= .95f + .1f*(float)rng.NextDouble();
            c.a = 1;
            pixels[j*n+i] = c;
        }
        tex.SetPixels32(pixels);
        tex.Apply(true,false);
        return Save(tex,streets ? "Avenues" : "Glazing");
    }

    static Vector3 V(float[] f, int i) => new Vector3(f[i],f[i+1],f[i+2]);

    static Mesh MakeMesh(Group group)
    {
        var vertices = new Vector3[group.vertices.Length/3];
        for(int i=0;i<vertices.Length;i++) vertices[i]=V(group.vertices,i*3);
        Mesh mesh = new Mesh { vertices = vertices, triangles = group.indices };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var normals = mesh.normals;
        var uv = new Vector2[vertices.Length];
        for(int i=0;i<vertices.Length;i++)
        {
            var v = vertices[i];
            var n = normals[i];
            uv[i] = Mathf.Abs(n.y)>.65f ? new Vector2(.04f,.12f) :
                new Vector2((Mathf.Abs(n.x)>.7f ? v.z : v.x)/2f,v.y/4f);
        }
        mesh.uv = uv;
        mesh.RecalculateTangents();
        return Save(mesh,group.name);
    }

    static GameObject Part(Transform parent, PrimitiveType type, Vector3 position, Vector3 scale,
                           Material mat, bool solid=false)
    {
        GameObject go=GameObject.CreatePrimitive(type);
        go.transform.SetParent(parent,false);
        go.transform.localPosition=position;
        go.transform.localScale=scale;
        go.GetComponent<Renderer>().sharedMaterial=mat;
        if(!solid) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    [MenuItem("Tools/City/Build recovered district")]
    public static void Build()
    {
        var data=JsonUtility.FromJson<City>(File.ReadAllText("Assets/Editor/RecoveredData/City.bytes"));
        if (!AssetDatabase.IsValidFolder("Assets/CityGenerated")) AssetDatabase.CreateFolder("Assets","CityGenerated");
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach(var obj in scene.GetRootGameObjects()) if(obj.name==RootName) Object.DestroyImmediate(obj);
        var root = new GameObject(RootName).transform;
        var spawn = new GameObject("City Spawn").transform;
        spawn.SetParent(root,false);
        spawn.position=Spawn;
        var texture=Pattern(false);
        var finishes=new[]{
            Surface("Limestone",new Color(1,.93f,.82f),texture),
            Surface("Blue steel",new Color(.6f,.74f,.91f),texture),
            Surface("Pearl",Color.white,texture),
            Surface("Terracotta",new Color(.96f,.68f,.52f),texture)
        };
        var concrete=Surface("Concrete",new Color(.4f,.42f,.46f));
        if(!RecoveredWorld.Build(root)) {
        var roads=Surface("Street",Color.white,Pattern(true));
        roads.mainTextureScale=Vector2.one*32;
        EditorUtility.SetDirty(roads);
        var ground=Part(root,PrimitiveType.Cube,new Vector3(-1024,-.5f,-512),
            new Vector3(4096,1,4096),roads,true);
        ground.name="Street grid";
        ground.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
        }
        int count=0;
        foreach (var g in data.groups)
        {
            Mesh mesh=MakeMesh(g);
            var m=g.instances;
            for (int i=0;i<m.Length;i+=12)
            {
                var go=new GameObject(g.name+" "+count);
                var t=go.transform;
                t.SetParent(root,false);
                t.SetPositionAndRotation(new Vector3(m[i+3],m[i+7],m[i+11]),
                    Quaternion.LookRotation(new Vector3(m[i+2],m[i+6],m[i+10]),new Vector3(m[i+1],m[i+5],m[i+9])));
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial=finishes[count%finishes.Length];
                var box=go.AddComponent<BoxCollider>();
                var center=V(g.bounds,i/2);
                var size=V(g.bounds,i/2+3);
                float gap=Mathf.Max(0,center.y-size.y*.5f);
                if(gap>.05f)
                {
                    var baseCenter = new Vector3(center.x,gap*.5f,center.z);
                    Part(t,PrimitiveType.Cube,t.InverseTransformPoint(baseCenter),
                         new Vector3(size.x,gap+.1f,size.z),concrete);
                }
                box.center=t.InverseTransformPoint(center-Vector3.up*gap*.5f);
                box.size=size+Vector3.up*gap;
                go.AddComponent<RecoveredBuilding>();
                count++;
            }
        }
        var leaves=Surface("Canopy",new Color(.19f,.42f,.23f));
        var trunk=Surface("Trunk",new Color(.33f,.23f,.18f));
        var body=Surface("Parked vehicles",new Color(.17f,.25f,.4f));
        RecoveredVehicles.Prepare();
        var props=data.props;int vehicleIndex=0;
        for(int i=0;i<props.Length;i+=4)
        {
            Vector3 p=new Vector3(props[i],0,props[i+1]);
            float h=props[i+2];
            if(h>5)
            {
                Part(root,PrimitiveType.Cylinder,p+Vector3.up*h*.27f,new Vector3(.48f,h*.27f,.48f),trunk,true);
                Part(root,PrimitiveType.Sphere,p+Vector3.up*h*.7f,new Vector3(5,h*.6f,5),leaves);
            }
            else if(h>1.9f) Part(root,PrimitiveType.Sphere,p+Vector3.up,new Vector3(2,2,2),leaves);
            else
            {
                if(RecoveredVehicles.Spawn(root,p,props[i+3]*Mathf.Rad2Deg,vehicleIndex++))continue;
                var car=Part(root,PrimitiveType.Cube,p+Vector3.up*.65f,new Vector3(2,1,4.5f),body,true);
                car.transform.rotation=Quaternion.Euler(0,props[i+3]*Mathf.Rad2Deg,0);
                Part(car.transform,PrimitiveType.Cube,new Vector3(0,.72f,0),new Vector3(.89f,.5f,.55f),concrete);
            }
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("Recovered city built with "+count+" destructible buildings.");
    }
}
