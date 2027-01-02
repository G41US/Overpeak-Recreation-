using UnityEngine;

// Lightweight reconstruction of the original Camera SpeedShake/Glide layers
// and serialized WindTrailEffect/WindBoost/SpeedTrails/SlamSmoke particle systems.
// Original runtime amplitudes and emitting conditions are not available.
[DefaultExecutionOrder(200)]
public sealed class FlightEffects : MonoBehaviour
{
    PeakPlayer player;
    RecoveredFlightHero hero;
    CharacterController body;
    ParticleSystem wind, boost, dust, burst;
    SonicBoom sonic;
    PeakFoley foley;
    Material material;
    static Texture2D softTexture;
    // Without it every particle is a hard square.
    public static Texture2D SoftDot { get {
        if(softTexture)return softTexture;
        softTexture=new Texture2D(32,32,TextureFormat.RGBA32,false){name="Soft particle",wrapMode=TextureWrapMode.Clamp};
        var pixels=new Color32[32*32];
        for(int y=0;y<32;y++)for(int x=0;x<32;x++){float a=Mathf.Clamp01(1-new Vector2((x-15.5f)/15.5f,(y-15.5f)/15.5f).magnitude);pixels[y*32+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(a*a*255));}
        softTexture.SetPixels32(pixels);softTexture.Apply(false,true);return softTexture;
    } }
    float shake, roll, previousSpeed, phase;
    bool wasFlying, wasGrounded, wasTurbo;
    public float ShakeAmount => shake;
    public int ActiveTrailParticleCount => (wind?wind.particleCount:0)+(boost?boost.particleCount:0);
    public bool TurboTrailActive => boost && boost.emission.enabled;
    public bool WindTrailActive => wind && wind.emission.enabled;
    public float CameraRoll => roll;
    public int SonicBoomCount => sonic?sonic.Count:0;
    public int SonicCloudParticles => sonic?sonic.Particles:0;
    public bool SonicCloudActive => sonic&&sonic.CloudActive;
    public int SonicWakeBursts => sonic?sonic.WakeBursts:0;
    public int SonicSoundPlays => sonic?sonic.SoundPlays:0;
#if PEAK_AUTOTEST
    public int TestSonicCloudNearHero()=>sonic?sonic.TestCloudNear(transform.position):0;
    public bool TestSonicVolumetricFront()=>sonic&&sonic.TestVolumetricFront();
    public bool TestSonicThunderWaveform()=>sonic&&sonic.TestThunderWaveform();
#endif
    public static bool SonicGateSelfTest()=>SonicBoomGate.SelfTest();
    public float MotionEffectsStrength {get;set;}=1f;

    void Awake()
    {
        player=GetComponent<PeakPlayer>();hero=GetComponent<RecoveredFlightHero>();MotionEffectsStrength=PlayerPrefs.GetFloat("peak.cameraShake",1);
        body=GetComponent<CharacterController>();
        foley=gameObject.AddComponent<PeakFoley>();
        // A shared material and four reusable particle systems, no per-frame object creation.
        // The sprite shader always blends; the particle one needs a variant that builds leave out, and drew solid squares.
        Shader shader=Shader.Find("Sprites/Default");if(!shader)return;
        material=new Material(shader){name="Recovered flight effects"};
        material.mainTexture=SoftDot;
        sonic=gameObject.AddComponent<SonicBoom>();sonic.Initialize(material);
        wind=Create("WindTrailEffect",100,new Vector2(.2f,.5f),new Vector2(5,12),new Vector2(.025f,.06f),new Color(.85f,.94f,1,.22f),true,true);
        boost=Create("SpeedTrails / WindBoost",100,new Vector2(1,2),new Vector2(65,75),new Vector2(.025f,.05f),new Color(.85f,.95f,1,.15f),true,true);
        dust=Create("SlamSmoke",100,new Vector2(.7f,1.4f),new Vector2(1.5f,5),new Vector2(.6f,1.5f),new Color(.75f,.71f,.65f,.3f),false,false);
        burst=Create("FlightImpactSmokeTrail",50,new Vector2(.3f,.5f),new Vector2(5,10),new Vector2(.15f,.35f),new Color(.92f,.94f,1,.30f),false,false);
        wasFlying=player.Flying;wasGrounded=body.isGrounded;
    }
    ParticleSystem Create(string label,int limit,Vector2 life,Vector2 speed,Vector2 size,Color color,bool loop,bool streak)
    {
        var go=new GameObject(label);go.transform.SetParent(transform,false);
        var p=go.AddComponent<ParticleSystem>();
        p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=p.main;main.loop=loop;main.duration=loop?1:1.5f;main.playOnAwake=false;
        main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=limit;
        main.startLifetime=new ParticleSystem.MinMaxCurve(life.x,life.y);
        main.startSpeed=new ParticleSystem.MinMaxCurve(speed.x,speed.y);
        main.startSize=new ParticleSystem.MinMaxCurve(size.x,size.y);main.startColor=color;
        var shape=p.shape;shape.enabled=true;shape.shapeType=streak?ParticleSystemShapeType.Cone:ParticleSystemShapeType.Hemisphere;
        shape.angle=streak?12:35;shape.radius=streak?.75f:.35f;
        var emit=p.emission;emit.rateOverTime=0;emit.enabled=loop;
        var fade=p.colorOverLifetime;fade.enabled=true;
        var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.12f),new GradientAlphaKey(0,1)});
        fade.color=gradient;
        var renderer=p.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
        renderer.renderMode=streak?ParticleSystemRenderMode.Stretch:ParticleSystemRenderMode.Billboard;
        renderer.lengthScale=streak?5:1;renderer.velocityScale=streak?.08f:0;
        if(loop)p.Play();
        return p;
    }
    void Trail(ParticleSystem p,bool active,float rate,Vector3 center,Vector3 direction)
    {
        if(!p)return;
        p.transform.position=center;p.transform.rotation=Quaternion.LookRotation(direction,Vector3.up);
        var e=p.emission;e.enabled=active;e.rateOverTime=active?rate:0;if(active&&!p.isPlaying)p.Play();
    }
    void LateUpdate()
    {
        if(sonic)sonic.SetPaused(Time.timeScale<=0);
        if(!player||!player.View||Time.deltaTime<=0)return;
        float dt=Mathf.Min(Time.deltaTime,.08f),speed=player.Speed;
        float fast=player.Flying&&player.FlightEngaged?Mathf.Clamp01((speed-10)/60):0;
        float intensity=Mathf.Clamp01(MotionEffectsStrength);
        bool grounded=body.isGrounded, turbo=player.Flying&&player.Turbo;
        bool landing=grounded&&!wasGrounded&&!player.Flying;
        bool blocked=wasFlying&&player.Flying&&player.FlightEngaged&&previousSpeed>35&&speed<previousSpeed*.35f;
        if(landing&&dust){dust.transform.position=transform.position;dust.transform.rotation=Quaternion.Euler(-90,0,0);dust.Emit(Mathf.Clamp(Mathf.RoundToInt(previousSpeed*2),12,60));}
        if((blocked||turbo&&!wasTurbo)&&burst){
            burst.transform.position=transform.position+Vector3.up;
            burst.Emit(blocked?30:18);
        }
        float impact=landing?Mathf.Clamp01(previousSpeed/28f):blocked?.65f:0;
        shake=Mathf.Max(shake*Mathf.Exp(-5*dt),impact);
        Vector3 flightDirection=player.Velocity.sqrMagnitude>1?player.Velocity.normalized:player.View.transform.forward;
        if(sonic)
        {
            int previousBoom=sonic.Count;
            sonic.Tick(transform.position+Vector3.up*.9f,flightDirection,speed,
                turbo&&player.FlightEngaged&&!grounded,dt,Time.time);
            if(sonic.Count!=previousBoom)shake=Mathf.Max(shake,.85f);
        }
        Vector3 center=transform.position+Vector3.up*.9f-flightDirection*.6f;
        Trail(wind,fast>.05f,12+fast*22,center,-flightDirection);
        // Spawn speed streaks in a volume ahead of camera, moving opposite travel.
        Trail(boost,turbo&&fast>.35f,35,player.View.transform.position+flightDirection*6,-flightDirection);
        roll=Mathf.Lerp(roll,player.Flying?Mathf.Clamp((hero?hero.Bank:0)*.17f,-4,4):0,1-Mathf.Exp(-5*dt));
        phase+=dt*(turbo?24:13);
#if PEAK_AUTOTEST
        if(!player.TestSide)
#endif
        {
            // Position remains spherecast-constrained by PeakPlayer; only angular offset is added.
            // Distinct sustained flight/turbo and transient impact feedback, reconstructed amplitudes.
            float travel=fast*(turbo?.40f:.20f);float vibration=(travel+Mathf.Max(shake,PeakFoley.Feedback)*.72f)*intensity;
            player.View.transform.rotation*=Quaternion.Euler(vibration*Mathf.Sin(phase*1.37f),vibration*Mathf.Sin(phase*2.07f),roll*intensity+vibration*Mathf.Sin(phase));
        }
        previousSpeed=speed;wasGrounded=grounded;wasFlying=player.Flying;wasTurbo=turbo;
    }
    public void ResetEffects()
    {
        if(sonic)sonic.ResetEffect();if(foley)foley.ResetFoley();
        shake=roll=previousSpeed=phase=0;wasFlying=player.Flying;wasGrounded=body.isGrounded;wasTurbo=false;
        foreach(var p in new[]{wind,boost,dust,burst})if(p){p.Clear();var e=p.emission;e.enabled=false;}
    }
    void OnDestroy(){if(material)Destroy(material);}
}
