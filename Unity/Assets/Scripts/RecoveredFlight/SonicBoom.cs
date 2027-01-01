using System;
using UnityEngine;

// The flight simulation uses scaled game units (105 maximum base turbo), not real metres/sec.
public sealed class SonicBoomGate
{
    public const float EnterSpeed=84f, RearmSpeed=62f, Cooldown=1.6f;
    bool initialized,armed;
    float oldSpeed,last=-1000f,slowFor;
    public void Reset(){initialized=armed=false;oldSpeed=slowFor=0;last=-1000f;}
    public bool Step(float speed,bool eligible,float now,float dt,bool discontinuity=false)
    {
        if(discontinuity||float.IsNaN(speed)||float.IsInfinity(speed)){Reset();return false;}
        if(!initialized){initialized=true;oldSpeed=speed;armed=speed<=RearmSpeed;return false;}
        if(speed<=RearmSpeed){slowFor+=Math.Max(0,dt);if(slowFor>=.15f)armed=true;}
        else slowFor=0;
        bool crossing=eligible&&armed&&oldSpeed<EnterSpeed&&speed>=EnterSpeed&&now-last>=Cooldown;
        // Any high-speed crossing consumes the arm, even if not under turbo or still on cooldown.
        if(speed>=EnterSpeed)armed=false;
        oldSpeed=speed;
        if(crossing)last=now;
        return crossing;
    }
    public static bool SelfTest()
    {
        var gate=new SonicBoomGate();
        if(gate.Step(0,true,0,.02f)||gate.Step(70,true,.15f,.15f)||!gate.Step(85,true,.2f,.05f))return false;
        if(gate.Step(105,true,.3f,.1f)||gate.Step(82,true,.4f,.1f)||gate.Step(85,true,.5f,.1f))return false;
        if(gate.Step(10,true,.6f,.15f)||gate.Step(85,true,.7f,.1f))return false; // cooldown
        if(gate.Step(40,false,2,.2f)||!gate.Step(86,true,2.2f,.2f))return false;
        if(gate.Step(0,true,2.3f,.1f,true)||gate.Step(105,true,3,.1f))return false; // teleport
        gate.Reset();
        return !gate.Step(0,false,0,.03f)&&!gate.Step(100,false,.1f,.07f)&&!gate.Step(100,true,2,.1f);
    }
}

// One reusable shock ring, one bounded world-space condensation particle system and one original SFX.
public sealed class SonicBoom : MonoBehaviour
{
    public const int CloudCap=64;
    readonly SonicBoomGate gate=new SonicBoomGate();
    GameObject ring;
    Mesh ringMesh;
    Material ringMaterial,cloudMaterial;
    ParticleSystem cloud;
    AudioSource audioSource;
    AudioClip clip;
    Vector3 lastPosition;
    bool hasPosition,paused;
    float ringAge=-1;int nearWakeBursts;Vector3 crossingDirection;
    public int Count {get;private set;}
    public int Particles=>cloud?cloud.particleCount:0;
    public bool RingActive=>ring&&ring.activeSelf;
    public Vector3 LastCrossing{get;private set;}

    public void Initialize(Material particles)
    {
        if(ring)return;
        var shader=Shader.Find("Sprites/Default");
        if(!shader)return;

        ringMaterial=new Material(shader){name="Sonic shock ring",color=Color.white};
        ringMaterial.mainTexture=Texture2D.whiteTexture;
        ringMesh=BuildRing();
        ring=new GameObject("Sonic shock front");
        ring.AddComponent<MeshFilter>().sharedMesh=ringMesh;
        var rm=ring.AddComponent<MeshRenderer>();rm.sharedMaterial=ringMaterial;
        rm.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;rm.receiveShadows=false;
        ring.SetActive(false);

        cloudMaterial=new Material(particles){name="Sonic condensation"};
        var vol=new GameObject("World sonic condensation");
        cloud=vol.AddComponent<ParticleSystem>();
        cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=cloud.main;main.loop=false;main.duration=1.5f;main.playOnAwake=false;
        main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=CloudCap;
        main.startSize=1;main.startLifetime=1;main.startSpeed=0;
        var emission=cloud.emission;emission.enabled=false;
        var shape=cloud.shape;shape.enabled=false;
        var fade=cloud.colorOverLifetime;fade.enabled=true;
        var g=new Gradient();g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(new Color(.8f,.9f,1),1)},
            new[]{new GradientAlphaKey(.15f,0),new GradientAlphaKey(1,.07f),new GradientAlphaKey(.65f,.45f),new GradientAlphaKey(0,1)});
        fade.color=g;
        var size=cloud.sizeOverLifetime;size.enabled=true;
        size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.3f),new Keyframe(.2f,.8f),new Keyframe(1,1.8f)));
        var cr=cloud.GetComponent<ParticleSystemRenderer>();cr.sharedMaterial=cloudMaterial;
        cr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;cr.receiveShadows=false;
        cr.renderMode=ParticleSystemRenderMode.Billboard;

        audioSource=gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake=false;audioSource.loop=false;audioSource.spatialBlend=0;
        audioSource.priority=40;audioSource.volume=.92f*PeakFoley.Volume;
        clip=MakeSound();audioSource.clip=clip;
    }
    static Mesh BuildRing()
    {
        const int n=64;
        float[] radii={.78f,.91f,1f,1.07f,1.22f};
        float[] alphas={0,.21f,1,.38f,0};
        var v=new Vector3[(n+1)*5];var uv=new Vector2[v.Length];var col=new Color[v.Length];var tri=new int[n*4*6];
        int at=0;
        for(int i=0;i<=n;i++)
        {
            float a=i*(2*Mathf.PI/n);var d=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
            for(int j=0;j<5;j++){int k=i*5+j;v[k]=d*radii[j];uv[k]=Vector2.one*.5f;col[k]=new Color(.91f,.97f,1,alphas[j]);}
            if(i==n)continue;
            for(int j=0;j<4;j++){int k=i*5+j;tri[at++]=k;tri[at++]=k+1;tri[at++]=k+5;tri[at++]=k+1;tri[at++]=k+6;tri[at++]=k+5;}
        }
        var mesh=new Mesh{name="Soft annular shock front"};mesh.vertices=v;mesh.uv=uv;mesh.colors=col;mesh.triangles=tri;mesh.RecalculateBounds();return mesh;
    }

    // Original deterministic, non-musical sound design: sharp double-report, filtered noise pressure
    // and falling sub-bass tail, soft limited and faded, with no external recording.
    static AudioClip MakeSound()
    {
        const int hz=22050;const float duration=1.0f;
        var samples=new float[(int)(hz*duration)];var rnd=new System.Random(918642);
        float filt=0,bass=0;
        for(int i=0;i<samples.Length;i++)
        {
            float t=i/(float)hz,n=(float)(rnd.NextDouble()*2-1);
            filt+=(n-filt)*.22f;bass+=(n-bass)*.018f;
            float report=Mathf.Exp(-t*24)*(.64f*n+.36f*filt);
            float dt=Mathf.Max(0,t-.047f);
            if(t>=.047f)report+=Mathf.Exp(-dt*27)*(.52f*n+.28f*filt);
            float thump=(Mathf.Sin(2*Mathf.PI*(46*t-12*t*t))*.24f+bass*.77f)*Mathf.Exp(-6.2f*t);
            float tail=filt*.28f*Mathf.Exp(-4.7f*t);
            float attack=Mathf.Clamp01(t*240),end=Mathf.Clamp01((duration-t)*9);
            float x=(report+thump+tail)*attack*end*1.7f;
            samples[i]=x/(1+Mathf.Abs(x)); // bounded smooth limiting, no clipping
        }
        var result=AudioClip.Create("Original sonic boom",samples.Length,1,hz,false);result.SetData(samples,0);return result;
    }
    public void Tick(Vector3 position,Vector3 direction,float speed,bool eligible,float dt,float now)
    {
        bool discontinuity=hasPosition&&Vector3.Distance(position,lastPosition)>Mathf.Max(12,speed*dt*3+3);
        hasPosition=true;lastPosition=position;
        if(gate.Step(speed,eligible,now,dt,discontinuity))Fire(position,direction);
        if(ringAge>=0)
        {
            ringAge+=dt;
            float t=Mathf.Clamp01(ringAge/.7f);
            // During the first few frames the pressure front hugs the hero, so
            // it is visible in the chase camera, then remains in world space.
            const float follow=.18f;
            if(ringAge<follow)
            {
                ring.transform.position=position+crossingDirection*.45f;
                ring.transform.localScale=Vector3.one*Mathf.Lerp(1.5f,4.8f,ringAge/follow);
                int expected=Mathf.Min(3,Mathf.FloorToInt(ringAge/.055f)+1);
                while(nearWakeBursts<expected){EmitNearWake(position,crossingDirection);nearWakeBursts++;}
            }
            else ring.transform.localScale=Vector3.one*Mathf.Lerp(4.8f,31f,1-Mathf.Pow(1-Mathf.Clamp01((ringAge-follow)/(.7f-follow)),1.5f));
            ringMaterial.color=new Color(.94f,.98f,1,Mathf.Pow(1-t,1.8f)*.94f);
            if(t>=1){ringAge=-1;ring.SetActive(false);}
        }
    }
    void Fire(Vector3 at,Vector3 direction)
    {
        if(!ring||!cloud)return;
        Count++;LastCrossing=at;
        var forward=direction.sqrMagnitude>.001f?direction.normalized:Vector3.forward;
        crossingDirection=forward;nearWakeBursts=0;
        Vector3 tangent=Vector3.Cross(forward,Mathf.Abs(Vector3.Dot(forward,Vector3.up))>.97f?Vector3.right:Vector3.up).normalized;
        Vector3 normal=Vector3.Cross(forward,tangent);
        ring.transform.SetPositionAndRotation(at,Quaternion.LookRotation(forward,normal));
        ring.transform.localScale=Vector3.one*1.5f;ringMaterial.color=Color.white;ringAge=0;ring.SetActive(true);
        cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        cloud.transform.position=at;cloud.Play();
        var random=new System.Random(9123+Count);
        for(int i=0;i<48;i++)
        {
            float a=i*(2*Mathf.PI/48),r=.4f+(float)random.NextDouble()*1.8f;
            Vector3 radial=tangent*Mathf.Cos(a)+normal*Mathf.Sin(a);
            var ep=new ParticleSystem.EmitParams{
                position=at+radial*r-forward*(float)random.NextDouble()*1.6f,
                velocity=radial*(8+(float)random.NextDouble()*12)-forward*(2+(float)random.NextDouble()*5),
                startSize=2+(float)random.NextDouble()*3.1f,
                startLifetime=.48f+(float)random.NextDouble()*.7f,
                startColor=new Color(1,1,1,.42f)};
            cloud.Emit(ep,1);
        }
        // Local hero effect; AudioListener pause/global volume still apply.
        if(audioSource&&clip){audioSource.Stop();audioSource.volume=.92f*PeakFoley.Volume;audioSource.Play();}
    }
    void EmitNearWake(Vector3 at,Vector3 forward)
    {
        if(!cloud)return;Vector3 tangent=Vector3.Cross(forward,Mathf.Abs(Vector3.Dot(forward,Vector3.up))>.97f?Vector3.right:Vector3.up).normalized;
        Vector3 normal=Vector3.Cross(forward,tangent);
        for(int i=0;i<5&&cloud.particleCount<CloudCap;i++)
        {
            float a=(i+nearWakeBursts*.38f)*Mathf.PI*2/5;Vector3 radial=tangent*Mathf.Cos(a)+normal*Mathf.Sin(a);
            cloud.Emit(new ParticleSystem.EmitParams{position=at-forward*.6f+radial*.7f,velocity=radial*5-forward*2,startSize=1.4f,startLifetime=.45f,startColor=new Color(1,1,1,.72f)},1);
        }
    }
#if PEAK_AUTOTEST
    public int TestCloudNear(Vector3 at)
    {
        if(!cloud)return 0;var particles=new ParticleSystem.Particle[CloudCap];int count=cloud.GetParticles(particles),near=0;
        for(int i=0;i<count;i++)if((particles[i].position-at).sqrMagnitude<12*12)near++;
        return near;
    }
#endif
    public void SetPaused(bool value)
    {
        if(audioSource)audioSource.volume=.92f*PeakFoley.Volume;
        if(paused==value)return;paused=value;
        if(!audioSource)return;
        if(value)audioSource.Pause();else audioSource.UnPause();
    }
    public void ResetEffect()
    {
        gate.Reset();hasPosition=false;ringAge=-1;
        if(ring)ring.SetActive(false);
        if(cloud)cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        if(audioSource)audioSource.Stop();
    }
    void OnDestroy()
    {
        if(ring)Destroy(ring);if(cloud)Destroy(cloud.gameObject);
        if(ringMesh)Destroy(ringMesh);if(ringMaterial)Destroy(ringMaterial);if(cloudMaterial)Destroy(cloudMaterial);if(clip)Destroy(clip);
    }
}
