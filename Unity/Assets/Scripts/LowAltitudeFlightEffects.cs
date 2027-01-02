using UnityEngine;
using OverPeak.World;

// Real near-surface wake driven by actual city geometry, not world altitude alone.
// Two reusable particle systems plus a short, bounded set of proximity probes.
[DefaultExecutionOrder(190)]
public sealed class LowAltitudeFlightEffects : MonoBehaviour
{
    public enum WakeSurface { None, Street, Water }
    const int SurfaceCapacity=96,WallCapacity=42;
    readonly RaycastHit[] hits=new RaycastHit[12];
    PeakPlayer player;
    CharacterController body;
    Material material;
    Texture2D wakeTexture;
    ParticleSystem surfaceWake,wallWake;
    float nextProbe,surfaceCredit,wallCredit;
    int serial,tier=2;
    Vector3 ground,wall,wallNormal,probeAt;
    float surfacePower,wallPower;
    FoleySurface terrain;
    WakeSurface kind;
    bool validProbe;
    public WakeSurface ActiveSurface=>surfacePower>.02f?kind:WakeSurface.None;
    public float EnvironmentalWind=>Mathf.Max(wallPower,surfacePower*.55f);
    public int SurfaceParticles=>surfaceWake?surfaceWake.particleCount:0;
    public int WallParticles=>wallWake?wallWake.particleCount:0;
    public int WaterBursts{get;private set;}
    public int StreetBursts{get;private set;}
    public int WallBursts{get;private set;}
    public float SurfaceStrength=>surfacePower;
    public float WallStrength=>wallPower;
    public static float Strength(float speed,float clearance,float maximum)
    {
        if(speed<18||clearance<.65f||clearance>=maximum)return 0;
        return Mathf.InverseLerp(18,55,speed)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.35f,maximum,clearance)));
    }
    public static int SurfaceLimit(int quality)=>quality<=0?32:quality==1?64:SurfaceCapacity;
    public static int WallLimit(int quality)=>quality<=0?12:quality==1?24:WallCapacity;
    public static bool PolicySelfTest()=>Strength(10,2,8)==0&&Strength(60,.3f,8)==0&&Strength(60,8,8)==0&&
        Strength(60,2,8)>.8f&&Strength(30,2,8)>Strength(30,6,8)&&SurfaceLimit(0)<SurfaceLimit(2)&&WallLimit(0)<WallLimit(2);

    void Awake()
    {
        player=GetComponent<PeakPlayer>();body=GetComponent<CharacterController>();
        var shader=Shader.Find("Sprites/Default");if(!shader)return;
        // A broad, softly feathered centre keeps a surface plume visible at the
        // cinematic camera distance; the narrow wind-trail dot was nearly invisible.
        wakeTexture=new Texture2D(32,32,TextureFormat.RGBA32,false){name="Feathered wake mist",wrapMode=TextureWrapMode.Clamp};
        var pixels=new Color32[32*32];
        for(int y=0;y<32;y++)for(int x=0;x<32;x++){
            float radius=new Vector2((x-15.5f)/15.5f,(y-15.5f)/15.5f).magnitude;
            float alpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.19f,.98f,radius));
            pixels[y*32+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(alpha*255));
        }
        wakeTexture.SetPixels32(pixels);wakeTexture.Apply(false,true);
        material=new Material(shader){name="Original low-altitude flight wake",mainTexture=wakeTexture};
        surfaceWake=Create("Surface wake / spray and pavement dust",SurfaceCapacity,false);
        wallWake=Create("Facade wake / wind shear",WallCapacity,true);
    }
    ParticleSystem Create(string label,int capacity,bool streak)
    {
        var go=new GameObject(label);go.transform.SetParent(transform,false);go.layer=2;
        var p=go.AddComponent<ParticleSystem>();
        p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=p.main;main.loop=true;main.playOnAwake=false;main.duration=1;
        main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=capacity;
        main.startLifetime=1;main.startSpeed=0;main.startSize=1;
        var emission=p.emission;emission.enabled=false;
        var shape=p.shape;shape.enabled=false;
        var size=p.sizeOverLifetime;size.enabled=!streak;
        size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.8f),new Keyframe(.45f,1.35f),new Keyframe(1,1.7f)));
        var fade=p.colorOverLifetime;fade.enabled=true;
        var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
            new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.12f),new GradientAlphaKey(.72f,.55f),new GradientAlphaKey(0,1)});
        fade.color=gradient;
        var r=p.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=material;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
        r.renderMode=streak?ParticleSystemRenderMode.Stretch:ParticleSystemRenderMode.Billboard;
        r.velocityScale=streak?.11f:0;r.lengthScale=streak?3.5f:1;r.maxParticleSize=.14f;
        p.Play();return p;
    }
    bool StaticHit(Vector3 at,Vector3 dir,float distance,out RaycastHit nearest,bool side)
    {
        nearest=default;float best=float.MaxValue;
        int count=Physics.RaycastNonAlloc(at,dir,hits,distance,Physics.DefaultRaycastLayers&~(1<<4),QueryTriggerInteraction.Ignore);
        for(int i=0;i<count;i++){
            var h=hits[i];
            if(!h.collider||h.collider==body||h.collider.attachedRigidbody||h.collider.transform.IsChildOf(transform)||h.distance>=best)continue;
            if(side){if(!(h.collider is MeshCollider)||Mathf.Abs(h.normal.y)>.45f)continue;}
            else if(h.normal.y<.75f)continue;
            nearest=h;best=h.distance;
        }
        return best<float.MaxValue;
    }
    void Probe(Vector3 at,Vector3 forward,float speed)
    {
        kind=WakeSurface.None;surfacePower=wallPower=0;probeAt=at;validProbe=true;
        var city=player.city;if(!city||!city.IsSolid(at))return;
        Vector3 origin=at+Vector3.up*.7f;
        if(at.y<14f){
        bool hit=StaticHit(origin,Vector3.down,12,out var down,false);
        // Recent near-tile classification uses real terrain/road mesh layers.
        // The giant safety collider conveys no semantic surface by itself.
        bool solidHit=hit&&down.collider.name!="Safety floor";
        var reference=new Vector3(at.x,solidHit?down.point.y:.01f,at.z);
        terrain=city.AudioSurface(reference);
        bool water=terrain==FoleySurface.Water||terrain==FoleySurface.Unknown&&city.IsBackdropWater(at);
        if(water&&!solidHit){
            // Explicit water polygons are near y=.01; the always-loaded river
            // sheet is at -1.5. Keep wakes visibly above their correct surface.
            float y=terrain==FoleySurface.Water?.03f:-1.35f;
            ground=new Vector3(at.x,y,at.z);
            kind=WakeSurface.Water;surfacePower=Strength(speed,at.y-y,9.5f);
        }
        else if(hit&&!water&&terrain!=FoleySurface.Unknown&&down.point.y<1.8f) {
            // Real streets/parks only; do not kick up dust on rooftops,
            // ocean safety slab, unloaded tiles or vertical walls.
            ground=down.point+Vector3.up*.045f;
            kind=WakeSurface.Street;surfacePower=Strength(speed,at.y-down.point.y,7.0f);
        }
        }
        // A pair of sideward oblique casts finds nearby solid facades while
        // excluding moving traffic. Strength drops before contact (no clipping).
        if(at.y>110)return;
        Vector3 right=Vector3.Cross(Vector3.up,forward);
        float nearest=8.1f;RaycastHit chosen=default;
        for(int s=-1;s<=1;s+=2){
            Vector3 ray=(right*s+forward*.16f).normalized;
            if(StaticHit(origin,ray,8,out var h,true)&&h.distance<nearest){nearest=h.distance;chosen=h;}
        }
        if(chosen.collider&&nearest>1.4f){
            wall=chosen.point;wallNormal=chosen.normal;
            wallPower=Strength(speed,nearest,8)*.8f;
            // The wake follows the tangential path along the face, not into it.
            wallPower*=1-Mathf.Clamp01(Mathf.Abs(Vector3.Dot(forward,wallNormal))*2);
        }
    }
    float Noise(int i,float shift)=>.5f+.5f*Mathf.Sin(i*12.9898f+shift);
    void EmitSurface(Vector3 at,Vector3 forward)
    {
        if(!surfaceWake||surfaceWake.particleCount>=SurfaceLimit(tier))return;
        int i=++serial;bool water=kind==WakeSurface.Water;float q=Noise(i,3),r=Noise(i,8);
        Vector3 side=Vector3.Cross(Vector3.up,forward)*(i%2==0?1:-1);
        Vector3 point=ground+Vector3.ProjectOnPlane(at-probeAt,Vector3.up);
        float width=Mathf.Lerp(.55f,2.45f,q);Vector3 spread=side*width-forward*(.4f+r*1.5f);
        // A splash has fine white droplets/mist and a lateral fan. Land dust
        // stays muted and relatively close to the road, tinted by surface.
        Color tint=water?Color.Lerp(new Color(.69f,.88f,.96f,.58f),new Color(.96f,.99f,1,.90f),q):
            terrain==FoleySurface.Dirt||terrain==FoleySurface.Sand?new Color(.74f,.65f,.51f,.55f):new Color(.71f,.70f,.67f,.48f);
        float life=water?Mathf.Lerp(.45f,.95f,r):Mathf.Lerp(.65f,1.2f,r);
        var p=new ParticleSystem.EmitParams{position=point+spread+Vector3.up*.12f,
            velocity=-forward*Mathf.Lerp(2.0f,6.5f,q)+side*Mathf.Lerp(2,6,r)+Vector3.up*(water?Mathf.Lerp(2.0f,5.4f,q):Mathf.Lerp(.65f,1.9f,q)),
            startSize=water?Mathf.Lerp(.42f,1.0f,q):Mathf.Lerp(.60f,1.24f,q),startColor=tint,startLifetime=life,applyShapeToPosition=false};
        surfaceWake.Emit(p,1);
        if(water)WaterBursts++;else StreetBursts++;
    }
    void EmitWall(Vector3 at,Vector3 forward)
    {
        if(!wallWake||wallWake.particleCount>=WallLimit(tier))return;
        int i=++serial;float q=Noise(i,2),r=Noise(i,5);
        var tangent=Vector3.ProjectOnPlane(forward,wallNormal).normalized;
        if(tangent.sqrMagnitude<.5f)return;
        // Offset toward the hero to keep the wisps out of the wall collider.
        Vector3 point=wall+wallNormal*Mathf.Lerp(.65f,1.65f,q)+tangent*Vector3.Dot(at-probeAt,tangent);
        var p=new ParticleSystem.EmitParams{position=point+Vector3.up*Mathf.Lerp(-.5f,1.4f,r),
            velocity=-tangent*Mathf.Lerp(6,18,q)+wallNormal*Mathf.Lerp(.4f,1.1f,r),
            startLifetime=Mathf.Lerp(.24f,.5f,q),startSize=Mathf.Lerp(.10f,.23f,r),
            startColor=new Color(.89f,.95f,1,.32f),applyShapeToPosition=false};
        wallWake.Emit(p,1);WallBursts++;
    }
    void LateUpdate()
    {
        if(!player||!player.city||!body||Time.deltaTime<=0)return;
        float dt=Mathf.Min(.08f,Time.deltaTime);Vector3 at=transform.position,flat=Vector3.ProjectOnPlane(player.Velocity,Vector3.up);
        if(!player.Flying||!player.FlightEngaged||!player.FlightLaunchReady||body.isGrounded||at.y>110||flat.magnitude<18||Mathf.Abs(player.Velocity.y)>flat.magnitude*.72f) {
            surfacePower=wallPower=surfaceCredit=wallCredit=0;validProbe=false;return;
        }
        Vector3 forward=flat.normalized;
        if(!validProbe||Time.time>=nextProbe||Vector3.Distance(at,probeAt)>3.3f){
            nextProbe=Time.time+.12f;Probe(at,forward,player.Speed);
        }
        tier=player.city.Quality;
        if(surfaceWake&&surfaceWake.main.maxParticles!=SurfaceLimit(tier)){var m=surfaceWake.main;m.maxParticles=SurfaceLimit(tier);}
        if(wallWake&&wallWake.main.maxParticles!=WallLimit(tier)){var m=wallWake.main;m.maxParticles=WallLimit(tier);}
        float density=tier==0?.48f:tier==1?.73f:1f;
        // Bounded fixed-rate emission while fast, never a full-screen burst.
        float surfaceRate=(kind==WakeSurface.Water?100:64)*density;
        surfaceCredit=surfacePower>.015f?Mathf.Min(8,surfaceCredit+surfaceRate*surfacePower*dt):0;
        wallCredit=wallPower>.015f?Mathf.Min(6,wallCredit+64*density*wallPower*dt):0;
        while(surfaceCredit>=1){surfaceCredit--;EmitSurface(at,forward);}
        while(wallCredit>=1){wallCredit--;EmitWall(at,forward);}
    }
#if PEAK_AUTOTEST
    public (float surface,float wall,WakeSurface kind) TestProbe(Vector3 at,Vector3 forward,float speed)
    {
        Probe(at,forward,speed);var result=(surfacePower,wallPower,kind);
        ResetEnvironmentalWake();return result;
    }
#endif
    public void ResetEnvironmentalWake()
    {
        surfacePower=wallPower=surfaceCredit=wallCredit=0;kind=WakeSurface.None;validProbe=false;nextProbe=0;
        if(surfaceWake)surfaceWake.Clear();if(wallWake)wallWake.Clear();
    }
    void OnDisable()=>ResetEnvironmentalWake();
    void OnDestroy(){if(material)Destroy(material);if(wakeTexture)Destroy(wakeTexture);}
}
