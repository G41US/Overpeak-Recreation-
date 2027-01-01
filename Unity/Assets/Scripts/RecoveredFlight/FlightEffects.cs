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
    Material material;
    Texture2D softTexture;
    float shake, roll, previousSpeed, phase;
    bool wasFlying, wasGrounded, wasTurbo;
    public float ShakeAmount => shake;
    public int ActiveTrailParticleCount => (wind?wind.particleCount:0)+(boost?boost.particleCount:0);
    public bool TurboTrailActive => boost && boost.emission.enabled;
    public bool WindTrailActive => wind && wind.emission.enabled;
    public float CameraRoll => roll;
    public float MotionEffectsStrength {get;set;}=1f;

    void Awake()
    {
        player=GetComponent<PeakPlayer>();hero=GetComponent<RecoveredFlightHero>();MotionEffectsStrength=PlayerPrefs.GetFloat("peak.cameraShake",1);
        body=GetComponent<CharacterController>();
        // A shared material and four reusable particle systems, no per-frame object creation.
        Shader shader=Shader.Find("Particles/Standard Unlit");
        if(!shader)shader=Shader.Find("Sprites/Default");
        if(!shader)return;
        material=new Material(shader){name="Recovered flight effects"};
        if(material.HasProperty("_Color"))material.SetColor("_Color",Color.white);
        if(material.HasProperty("_Mode"))material.SetFloat("_Mode",2);
        if(material.HasProperty("_SrcBlend"))material.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if(material.HasProperty("_DstBlend"))material.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if(material.HasProperty("_ZWrite"))material.SetInt("_ZWrite",0);
        material.renderQueue=3000;
        // Soft radial falloff works with both stretched billboards and dust.
        softTexture=new Texture2D(32,32,TextureFormat.RGBA32,false){name="Flight particle soft mask",wrapMode=TextureWrapMode.Clamp};
        var pixels=new Color32[32*32];
        for(int y=0;y<32;y++)for(int x=0;x<32;x++){
            float r=new Vector2((x-15.5f)/15.5f,(y-15.5f)/15.5f).magnitude;
            float a=Mathf.Clamp01(1-r);pixels[y*32+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(a*a*255));
        }
        softTexture.SetPixels32(pixels);softTexture.Apply(false,true);material.mainTexture=softTexture;
        wind=Create("WindTrailEffect",100,new Vector2(.2f,.5f),new Vector2(5,12),new Vector2(.025f,.06f),new Color(.85f,.94f,1,.22f),true,true);
        boost=Create("SpeedTrails / WindBoost",100,new Vector2(1,2),new Vector2(65,75),new Vector2(.025f,.05f),new Color(.85f,.95f,1,.15f),true,true);
        dust=Create("SlamSmoke",100,new Vector2(1,2),new Vector2(5,15),new Vector2(.3f,.7f),new Color(.75f,.69f,.6f,.24f),false,false);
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
        if(!player||!player.View||Time.deltaTime<=0)return;
        float dt=Mathf.Min(Time.deltaTime,.08f),speed=player.Speed;
        float fast=player.Flying?Mathf.Clamp01((speed-10)/60):0;
        float intensity=Mathf.Clamp01(MotionEffectsStrength);
        bool grounded=body.isGrounded, turbo=player.Flying&&player.Turbo;
        bool landing=grounded&&!wasGrounded&&!player.Flying;
        bool blocked=wasFlying&&player.Flying&&previousSpeed>35&&speed<previousSpeed*.35f;
        if(landing&&dust){dust.transform.position=transform.position;dust.transform.rotation=Quaternion.Euler(-90,0,0);dust.Emit(Mathf.Clamp(Mathf.RoundToInt(previousSpeed*2),12,60));}
        if((blocked||turbo&&!wasTurbo)&&burst){
            burst.transform.position=transform.position+Vector3.up;
            burst.Emit(blocked?30:18);
        }
        float impact=landing?Mathf.Clamp01(previousSpeed/28f):blocked?.65f:0;
        shake=Mathf.Max(shake*Mathf.Exp(-5*dt),impact);
        Vector3 flightDirection=player.Velocity.sqrMagnitude>1?player.Velocity.normalized:player.View.transform.forward;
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
            float vibration=(fast*.24f+shake*.65f)*intensity;
            player.View.transform.rotation*=Quaternion.Euler(vibration*Mathf.Sin(phase*1.37f),vibration*Mathf.Sin(phase*2.07f),roll*intensity+vibration*Mathf.Sin(phase));
        }
        previousSpeed=speed;wasGrounded=grounded;wasFlying=player.Flying;wasTurbo=turbo;
    }
    public void ResetEffects()
    {
        shake=roll=previousSpeed=phase=0;wasFlying=player.Flying;wasGrounded=body.isGrounded;wasTurbo=false;
        foreach(var p in new[]{wind,boost,dust,burst})if(p){p.Clear();var e=p.emission;e.enabled=false;}
    }
    void OnDestroy(){if(material)Destroy(material);if(softTexture)Destroy(softTexture);}
}
