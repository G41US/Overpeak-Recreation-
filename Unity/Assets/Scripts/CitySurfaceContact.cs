using UnityEngine;
using UnityEngine.Rendering;

// Inspired by the source project's separate Scorch / Ice / LaserWaterSplash
// effects; bounded procedural surface masks (those original materials have no
// texture bindings). No damage or gameplay state is altered here.
public sealed class CitySurfaceContact : MonoBehaviour
{
    const int Capacity=24;
    sealed class Mark {public GameObject go;public MeshRenderer renderer;public Collider surface;public float start,end;public bool ice;}
    readonly Mark[] marks=new Mark[Capacity];
    readonly ParticleSystem[] splashes=new ParticleSystem[3];
    Material heat,frost,splashMaterial;Texture2D heatMask,frostMask;Mesh quad;MaterialPropertyBlock block;
    int next,nextSplash;float lastSplash=-10;
    public int ActiveScorches{get{int n=0;foreach(var m in marks)if(m!=null&&m.go.activeSelf)n++;return n;}}
    public int SplashEvents{get;private set;}
    public int DecalCapacity=>Capacity;

    void Awake()
    {
        var shader=Shader.Find("Sprites/Default");if(!shader)return;
        heatMask=Mask(false);frostMask=Mask(true);heat=new Material(shader){mainTexture=heatMask};frost=new Material(shader){mainTexture=frostMask};block=new MaterialPropertyBlock();
        quad=new Mesh{name="Surface contact quad",vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(-.5f,.5f,0),new Vector3(.5f,.5f,0),new Vector3(.5f,-.5f,0)},uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right},triangles=new[]{0,1,2,0,2,3}};
        quad.RecalculateBounds();
        for(int i=0;i<Capacity;i++)
        {
            var go=new GameObject("Pooled surface contact");go.transform.SetParent(transform,false);go.layer=2;
            go.AddComponent<MeshFilter>().sharedMesh=quad;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=heat;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
            marks[i]=new Mark{go=go,renderer=r};go.SetActive(false);
        }
        splashMaterial=new Material(shader){mainTexture=FlightEffects.SoftDot};
        for(int i=0;i<splashes.Length;i++)
        {
            var go=new GameObject("Pooled laser water splash");go.transform.SetParent(transform,false);go.layer=2;var ps=splashes[i]=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.maxParticles=48;main.simulationSpace=ParticleSystemSimulationSpace.World;main.startLifetime=new ParticleSystem.MinMaxCurve(.3f,.8f);main.startSpeed=new ParticleSystem.MinMaxCurve(1.8f,5.5f);main.startSize=new ParticleSystem.MinMaxCurve(.08f,.31f);main.gravityModifier=.8f;
            var em=ps.emission;em.enabled=false;var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.angle=40;shape.radius=.17f;
            var r=go.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=splashMaterial;r.maxParticleSize=.09f;
        }
    }
    static Texture2D Mask(bool ice)
    {
        const int size=96;var tex=new Texture2D(size,size,TextureFormat.RGBA32,false){name=ice?"Fractured frost contact":"Heat char contact",wrapMode=TextureWrapMode.Clamp};
        var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            float u=(x+.5f)/size*2-1,v=(y+.5f)/size*2-1,r=Mathf.Sqrt(u*u+v*v),a=Mathf.Atan2(v,u);
            float grain=Mathf.PerlinNoise(x*.19f,y*.19f),edge=r+.09f*(grain-.5f)+.035f*Mathf.Sin(a*17);
            float opacity=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.52f,.97f,edge));
            Color c;
            if(ice)
            {
                float cracks=Mathf.Pow(Mathf.Abs(Mathf.Sin(a*8.5f+grain*4)),14)*Mathf.SmoothStep(0,1,r);
                c=Color.Lerp(new Color(.16f,.47f,.68f),new Color(.86f,.99f,1),Mathf.Clamp01(grain*.65f+cracks));opacity*=.7f;
            }
            else
            {
                float rim=Mathf.Exp(-Mathf.Pow((r-.60f)*11,2))*grain;
                c=Color.Lerp(new Color(.035f,.025f,.022f),new Color(.8f,.20f,.028f),rim*.82f);
            }
            c.a=opacity;pixels[y*size+x]=c;
        }
        tex.SetPixels32(pixels);tex.Apply(false,true);return tex;
    }
    public void BeamContact(Collider hit,Vector3 point,Vector3 normal,bool ice)
    {
        if(heat==null||normal.sqrMagnitude<.25f)return;
        if(point.y<=-1.35f&&normal.y>.5f&&(!hit||hit.name.Contains("Water")))
        {
            if(Time.time<lastSplash+.14f)return;lastSplash=Time.time;var ps=splashes[nextSplash++%splashes.Length];
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);ps.transform.SetPositionAndRotation(point+Vector3.up*.04f,Quaternion.LookRotation(Vector3.up,Vector3.forward));
            var main=ps.main;main.startColor=new ParticleSystem.MinMaxGradient(new Color(.32f,.62f,.77f,.55f),new Color(.88f,.98f,1,.9f));ps.Play();ps.Emit(24);SplashEvents++;return;
        }
        if(!hit||hit.attachedRigidbody||hit.gameObject.layer==2)return; // do not leave floating scars on moving actors
        foreach(var m in marks)if(m!=null&&m.go.activeSelf&&m.surface==hit&&m.ice==ice&&(m.go.transform.position-point).sqrMagnitude<.30f*.30f){m.end=Time.time+18;return;}
        var mark=marks[next++%Capacity];mark.surface=hit;mark.ice=ice;mark.start=Time.time;mark.end=Time.time+18;
        mark.go.transform.SetPositionAndRotation(point+normal.normalized*.027f,Quaternion.LookRotation(normal.normalized,Mathf.Abs(normal.y)>.95f?Vector3.forward:Vector3.up)*Quaternion.Euler(0,0,Random.Range(0,360)));
        mark.go.transform.localScale=Vector3.one*(ice?.92f:.65f);mark.renderer.sharedMaterial=ice?frost:heat;
        block.SetColor("_Color",Color.white);mark.renderer.SetPropertyBlock(block);mark.go.SetActive(true);
    }
    void LateUpdate()
    {
        foreach(var m in marks)
        {
            if(m==null||!m.go.activeSelf)continue;
            if(!m.surface||!m.surface.enabled||Time.time>=m.end){m.go.SetActive(false);continue;}
            float alpha=Mathf.Clamp01((m.end-Time.time)/3);
            block.SetColor("_Color",new Color(1,1,1,alpha));m.renderer.SetPropertyBlock(block);
        }
        // No per-tree game objects or animations. Existing leaf-card vertices
        // receive a weather gust and a short-range wake from the moving hero.
        var game=CityGame.Instance;
        if(game&&game.Ready&&game.Player)
        {
            var p=game.Player;var at=p.transform.position;
            Shader.SetGlobalVector("_PeakWindHero",new Vector4(at.x,at.y,at.z,Mathf.Clamp01(p.Speed/45)));
            var v=p.Velocity;Shader.SetGlobalVector("_PeakWindVelocity",new Vector4(v.x,v.y,v.z,0));
        }
    }
    void OnDestroy()
    {
        Shader.SetGlobalVector("_PeakWindHero",Vector4.zero);Shader.SetGlobalVector("_PeakWindVelocity",Vector4.zero);
        foreach(var o in new Object[]{quad,heat,frost,heatMask,frostMask,splashMaterial})if(o)Destroy(o);
    }
}
