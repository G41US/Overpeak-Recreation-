using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;

// Runtime visuals decoded from geometry, diffuse textures and quantized VAT rows in the owner-supplied package.
public sealed class RecoveredCityLife : MonoBehaviour
{
    [Serializable] sealed class Submesh {public int[] indices;}
    [Serializable] sealed class Look {public float[] color;public float metallic,smoothness;}
    [Serializable] sealed class Part {public string name;public float[] positions,normals,uv;public Submesh[] submeshes;public Look[] materials;}
    [Serializable] sealed class TrailerData {public string name;public Part part;public float length,width,height;}
    [Serializable] sealed class BirdData {
        public string name,png;public Part part;public float[] frames;public int frameCount;public float fitResidual;
    }
    [Serializable] sealed class Pack {public int version;public TrailerData[] trailers;public BirdData[] birds;}
    public sealed class Trailer
    {
        public Mesh mesh;public Material material;public float length,width,height;
        public string name;
    }
    sealed class BirdVisual
    {
        public Mesh mesh;public Material material;public Vector3[] scratch;public float[] frames;public int framesCount;public int lastFrame=-1;
        public string name;
    }
    sealed class Bird {public Transform t;public MeshFilter filter;public MeshRenderer renderer;public float phase,radius,height;}
    readonly List<Trailer> trailers=new List<Trailer>();
    readonly List<BirdVisual> visuals=new List<BirdVisual>();
    readonly List<Bird> birds=new List<Bird>();
    readonly List<UnityEngine.Object> created=new List<UnityEngine.Object>();
    PeakPlayer player;Vector3 center;float nextSite,nextAnimate;int species,quality=2;bool siteReady;
    public int TrailerVariants=>trailers.Count;
    public int BirdVariants=>visuals.Count;
    public int ActiveBirds {get{int n=0;foreach(var b in birds)if(b.t.gameObject.activeSelf)n++;return n;}}
    public Trailer GetTrailer(int index)=>trailers.Count==0?null:trailers[index%trailers.Count];
    public void SetQuality(int q){quality=Mathf.Clamp(q,0,2);}
    static Vector3 V(float[] a,int i)=>new Vector3(a[i],a[i+1],a[i+2]);
    Mesh BuildMesh(Part p)
    {
        int n=p.positions.Length/3;var points=new Vector3[n];for(int i=0;i<n;i++)points[i]=V(p.positions,i*3);
        var m=new Mesh{name=p.name,indexFormat=n>65535?IndexFormat.UInt32:IndexFormat.UInt16};m.vertices=points;
        if(p.normals.Length==n*3){var normals=new Vector3[n];for(int i=0;i<n;i++)normals[i]=V(p.normals,i*3);m.normals=normals;}
        if(p.uv.Length==n*2){var uv=new Vector2[n];for(int i=0;i<n;i++)uv[i]=new Vector2(p.uv[i*2],p.uv[i*2+1]);m.uv=uv;}
        m.subMeshCount=p.submeshes.Length;for(int i=0;i<p.submeshes.Length;i++)m.SetTriangles(p.submeshes[i].indices,i,false);
        if(m.normals.Length!=n)m.RecalculateNormals();m.RecalculateBounds();created.Add(m);return m;
    }
    Material BuildMat(Part p)
    {
        var shader=Shader.Find("Standard");if(!shader)shader=Shader.Find("Unlit/Color");
        var mat=new Material(shader);var look=p.materials[0];mat.color=new Color(look.color[0],look.color[1],look.color[2],1);
        if(mat.HasProperty("_Metallic"))mat.SetFloat("_Metallic",look.metallic);if(mat.HasProperty("_Glossiness"))mat.SetFloat("_Glossiness",look.smoothness);
        created.Add(mat);return mat;
    }
    public void Begin(PeakPlayer p)
    {
        player=p;var resource=Resources.Load<TextAsset>("RecoveredCityLife/CityLife");if(!resource){Debug.LogWarning("PeakCityLife: missing optional recovered ambient art");return;}
        try
        {
            Pack pack;using(var stream=new MemoryStream(resource.bytes))using(var gz=new GZipStream(stream,CompressionMode.Decompress))using(var reader=new StreamReader(gz))
                pack=JsonUtility.FromJson<Pack>(reader.ReadToEnd());
            if(pack==null||pack.version!=1)throw new InvalidDataException("Wrong city life version");
            foreach(var t in pack.trailers)trailers.Add(new Trailer{name=t.name,mesh=BuildMesh(t.part),material=BuildMat(t.part),length=t.length,width=t.width,height=t.height});
            foreach(var b in pack.birds)
            {
                var m=BuildMesh(b.part);m.MarkDynamic();var mat=BuildMat(b.part);
                var tex=new Texture2D(2,2,TextureFormat.RGBA32,false);if(!tex.LoadImage(Convert.FromBase64String(b.png),true))throw new InvalidDataException("Bird diffuse invalid");
                tex.name="Recovered "+b.name;created.Add(tex);mat.mainTexture=tex;mat.color=Color.white;
                if(mat.HasProperty("_Cutoff")){mat.SetFloat("_Mode",1);mat.SetFloat("_Cutoff",.5f);mat.EnableKeyword("_ALPHATEST_ON");mat.renderQueue=(int)RenderQueue.AlphaTest;}
                int n=m.vertexCount;if(b.frames.Length!=n*3*b.frameCount||b.frameCount<2||b.fitResidual>.01f)throw new InvalidDataException("Bird VAT mismatch");
                var min=V(b.frames,0);var max=min;
                for(int i=0;i<b.frames.Length;i+=3){var v=V(b.frames,i);min=Vector3.Min(min,v);max=Vector3.Max(max,v);}
                m.bounds=new Bounds((min+max)*.5f,max-min);
                visuals.Add(new BirdVisual{name=b.name,mesh=m,material=mat,scratch=new Vector3[n],frames=b.frames,framesCount=b.frameCount});
            }
            for(int i=0;i<12&&visuals.Count>0;i++)
            {
                var g=new GameObject("Recovered ambient bird "+i);g.transform.SetParent(transform,false);var f=g.AddComponent<MeshFilter>();var r=g.AddComponent<MeshRenderer>();r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
                birds.Add(new Bird{t=g.transform,filter=f,renderer=r,phase=i*2.399963f,radius=8+(i%4)*3,height=(i%3)*1.45f});g.SetActive(false);
            }
            Debug.Log("PeakCityLife: READY trailers="+TrailerVariants+" bird species="+BirdVariants+" VAT frames="+string.Join(",",visuals.ConvertAll(x=>x.framesCount.ToString())));
        }
        catch(Exception ex){Debug.LogError("PeakCityLife: "+ex.Message);}
        finally{Resources.UnloadAsset(resource);}
    }
    void Update()
    {
        if(!player||!player.View||visuals.Count==0||Time.deltaTime<=0)return;
        var p=player.transform.position;var zone=CityDistricts.Classify(p);
        if(Time.time>=nextSite||!siteReady||(p-center).sqrMagnitude>185*185)
        {
            if(Time.time>=nextSite){nextSite=Time.time+5;if(!siteReady||(p-center).sqrMagnitude>155*155)ChooseSite(p,zone);}
        }
        if(!siteReady){Hide();return;}
        int count=quality==0?4:quality==1?7:12;
        if(Time.time>=nextAnimate)
        {
            nextAnimate=Time.time+.055f;var art=visuals[species];int frame=Mathf.FloorToInt(Time.time*(species==2?18:23))%art.framesCount;
            if(frame!=art.lastFrame)
            {art.lastFrame=frame;int start=frame*art.scratch.Length*3;for(int i=0;i<art.scratch.Length;i++)art.scratch[i]=V(art.frames,start+3*i);art.mesh.vertices=art.scratch;art.mesh.RecalculateNormals();}
        }
        for(int i=0;i<birds.Count;i++)
        {
            var b=birds[i];bool show=i<count; if(b.t.gameObject.activeSelf!=show)b.t.gameObject.SetActive(show);if(!show)continue;
            float a=Time.time*.48f+b.phase;var v=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            var pos=center+v*b.radius+Vector3.up*(b.height+Mathf.Sin(a*2+i)*.6f);
            var direction=new Vector3(-Mathf.Sin(a),0,Mathf.Cos(a));b.t.SetPositionAndRotation(pos,Quaternion.LookRotation(direction)*Quaternion.Euler(0,0,-12));
        }
    }
    void Hide(){foreach(var b in birds)if(b.t.gameObject.activeSelf)b.t.gameObject.SetActive(false);}
    void ChooseSite(Vector3 p,CityDistricts.Kind zone)
    {
        siteReady=false;Hide();if(p.y>135)return;
        // Recovered flocks are adapted to NYC habitat, not imported original route coordinates.
        species=(zone==CityDistricts.Kind.Waterfront||zone==CityDistricts.Kind.Beach)?2:(zone==CityDistricts.Kind.Park?0:1);
        species=Mathf.Clamp(species,0,visuals.Count-1);
        for(int i=0;i<12;i++)
        {
            var flat=UnityEngine.Random.insideUnitCircle.normalized*UnityEngine.Random.Range(38,105);
            var basePos=p+new Vector3(flat.x,0,flat.y);float y=Mathf.Max(18,p.y+12);
            if(Physics.Raycast(new Vector3(basePos.x,500,basePos.z),Vector3.down,out var ground,540,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                y=Mathf.Max(y,ground.point.y+15);
            if(y-p.y>85)continue;
            var site=new Vector3(basePos.x,y,basePos.z);
            // Conservative clearance for orbit and flock height; don't phase through roofs/buildings.
            bool clear=true;for(int k=0;k<12;k++){float a=k*Mathf.PI/6;var q=site+new Vector3(Mathf.Cos(a)*17,2,Mathf.Sin(a)*17);if(Physics.CheckSphere(q,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)){clear=false;break;}}
            if(!clear||Physics.CheckSphere(site,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
            center=site;siteReady=true;foreach(var b in birds){b.filter.sharedMesh=visuals[species].mesh;b.renderer.sharedMaterial=visuals[species].material;}
            break;
        }
    }
    void OnDestroy(){foreach(var o in created)if(o)Destroy(o);}
}
