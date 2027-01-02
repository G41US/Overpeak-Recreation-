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

// One bounded world-space particle system, lumpy smoke texture and one original thunder report.
// There is deliberately no flat ring mesh: the pressure front is a volumetric-looking,
// irregular condensation burst that expands away from the hero and deposits a short wake.
public sealed class SonicBoom : MonoBehaviour
{
    public const int CloudCap=96;
    const float WakeDuration=.28f;
    readonly SonicBoomGate gate=new SonicBoomGate();
    Material cloudMaterial;
    Texture2D cloudTexture;
    ParticleSystem cloud;
    AudioSource audioSource;
    AudioClip clip;
    Vector3 lastPosition,crossingDirection;
    bool hasPosition,paused;
    float age=-1,nextWake;
    int wakeBursts;
    System.Random random;
    public int Count {get;private set;}
    public int Particles=>cloud?cloud.particleCount:0;
    public bool CloudActive=>age>=0||Particles>0;
    public Vector3 LastCrossing{get;private set;}
    public int WakeBursts=>wakeBursts;
    int soundPlays;
    public int SoundPlays=>soundPlays;

    public void Initialize(Material particles)
    {
        if(cloud)return;
        if(!particles)return;
        cloudTexture=BuildCloudTexture();
        cloudMaterial=new Material(particles){name="Irregular sonic condensation",mainTexture=cloudTexture,color=Color.white};
        var vol=new GameObject("World sonic condensation");
        cloud=vol.AddComponent<ParticleSystem>();
        cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=cloud.main;main.loop=false;main.duration=2.2f;main.playOnAwake=false;
        main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=CloudCap;
        main.startSize=1;main.startLifetime=1;main.startSpeed=0;
        main.gravityModifier=0;main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
        var emission=cloud.emission;emission.enabled=false;
        var shape=cloud.shape;shape.enabled=false;
        var fade=cloud.colorOverLifetime;fade.enabled=true;
        var g=new Gradient();g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(new Color(.83f,.9f,.98f),1)},
            new[]{new GradientAlphaKey(.65f,0),new GradientAlphaKey(1,.035f),new GradientAlphaKey(.8f,.25f),new GradientAlphaKey(.33f,.68f),new GradientAlphaKey(0,1)});
        fade.color=g;
        var size=cloud.sizeOverLifetime;size.enabled=true;
        size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.85f),new Keyframe(.25f,1.25f),new Keyframe(1,1.85f)));
        var cr=cloud.GetComponent<ParticleSystemRenderer>();cr.sharedMaterial=cloudMaterial;
        cr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;cr.receiveShadows=false;
        cr.renderMode=ParticleSystemRenderMode.Billboard;
        // Sort the puff density continuously as the camera moves through the plume.
        cr.sortMode=ParticleSystemSortMode.Distance;
        audioSource=gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake=false;audioSource.loop=false;audioSource.spatialBlend=0;
        audioSource.priority=25;audioSource.volume=PeakFoley.Volume;
        clip=MakeSound();audioSource.clip=clip;
    }

    // Dense billowy silhouette rather than the generic radially symmetric soft dot.
    // One small generated texture, no external texture or asset required.
    static Texture2D BuildCloudTexture()
    {
        const int n=96;
        var texture=new Texture2D(n,n,TextureFormat.RGBA32,false){name="Billowing condensation",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        var pixels=new Color32[n*n];
        var lobes=new[]{
            new Vector4(-.28f,-.08f,.48f,.46f),new Vector4(.22f,.11f,.54f,.46f),
            new Vector4(-.42f,.18f,.30f,.35f),new Vector4(-.08f,.38f,.43f,.37f),
            new Vector4(.36f,-.24f,.36f,.33f),new Vector4(-.14f,-.38f,.45f,.29f),
            new Vector4(.51f,.19f,.26f,.31f),new Vector4(.06f,.02f,.63f,.52f)};
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            float u=(x+.5f)/n*2-1,v=(y+.5f)/n*2-1;
            float field=-2;
            foreach(var l in lobes)
            {
                float a=(u-l.x)/l.z,b=(v-l.y)/l.w;
                field=Mathf.Max(field,1-Mathf.Sqrt(a*a+b*b));
            }
            float coarse=Mathf.PerlinNoise(5.6f+u*3.7f,3.2f+v*3.7f);
            float fine=Mathf.PerlinNoise(11.4f+u*11.1f,6.3f+v*11.1f);
            // No square edges; the small scale silhouette breaks up like steam.
            float edge=field+(coarse-.52f)*.27f+(fine-.5f)*.13f;
            float alpha=Mathf.SmoothStep(0,1,Mathf.Clamp01((edge+.06f)/.33f));
            float detail=.76f+.2f*coarse+.04f*fine;
            float edgeFade=Mathf.Clamp01((1-Mathf.Max(Mathf.Abs(u),Mathf.Abs(v)))*18);
            pixels[y*n+x]=new Color(detail,detail,Mathf.Min(1,detail+.025f),alpha*edgeFade);
        }
        texture.SetPixels32(pixels);texture.Apply(false,true);return texture;
    }
    static float Pulse(float t,float at,float attack,float decay)
    {
        float q=t-at;
        return q<0?0:Mathf.Min(1,q/attack)*Mathf.Exp(-q/decay);
    }
    // Original thunder design: a violent broadband crack and staggered pressure
    // reports, irregular low/mid rumble that reverberates for two seconds,
    // and a brief high fizz. It isn't pitched music and uses no sampled recording.
    static AudioClip MakeSound()
    {
        const int hz=32000;const float duration=2.4f;
        var samples=new float[(int)(hz*duration)];var rnd=new System.Random(596221);
        float fast=0,mid=0,body=0,low=0,drift=0,slowRumble=0,peak=0;
        for(int i=0;i<samples.Length;i++)
        {
            float t=i/(float)hz,n=(float)(rnd.NextDouble()*2-1);
            fast+=(n-fast)*.42f;
            mid+=(n-mid)*.12f;
            body+=(n-body)*.024f;
            low+=(n-low)*.0075f;
            drift+=(n-drift)*.0014f;
            slowRumble+=(n-slowRumble)*.0006f;
            // Broad noise bands add the speaker-audible body below the crack.
            float crack=(n-fast*.55f)*2.3f+fast*1.45f;
            float crunch=(mid-body)*1.55f+(body-low)*4.8f;
            float pressure=(body*.55f+low*.45f)*9.3f;
            float flutter=.82f+.18f*Mathf.Sin(2*Mathf.PI*(7.2f*t+slowRumble*9));
            float mainReport=Pulse(t,0,.002f,.038f)+.73f*Pulse(t,.052f,.002f,.043f)+.32f*Pulse(t,.142f,.008f,.055f);
            float bodyEnvelope=1.05f*Pulse(t,0,.009f,.29f)+.62f*Pulse(t,.09f,.025f,.40f)+.31f*Pulse(t,.35f,.06f,.48f);
            float roll=Pulse(t,.14f,.05f,.51f)+.52f*Pulse(t,.53f,.10f,.48f)+.28f*Pulse(t,1.08f,.08f,.34f);
            float farReport=.18f*Pulse(t,.29f,.019f,.09f)+.10f*Pulse(t,.72f,.026f,.14f);
            float bassThud=Mathf.Sin(2*Mathf.PI*(54*t-12*t*t+drift*.14f))*.33f*Pulse(t,.004f,.014f,.19f);
            float end=Mathf.Clamp01((duration-t)/.25f);
            float x=(crack*mainReport+crunch*(bodyEnvelope+.35f*roll+farReport)+pressure*(bodyEnvelope+.85f*roll)*flutter+bassThud)*end;
            // One soft limiter catches transient peaks. Normalize below full-scale.
            x=(float)Math.Tanh(x*.77f);samples[i]=x;peak=Mathf.Max(peak,Mathf.Abs(x));
        }
        float gain=.93f/Mathf.Max(.001f,peak);
        for(int i=0;i<samples.Length;i++)samples[i]*=gain;
        var result=AudioClip.Create("Original thunderclap sonic boom",samples.Length,1,hz,false);result.SetData(samples,0);return result;
    }
    public void Tick(Vector3 position,Vector3 direction,float speed,bool eligible,float dt,float now)
    {
        bool discontinuity=hasPosition&&Vector3.Distance(position,lastPosition)>Mathf.Max(12,speed*dt*3+3);
        hasPosition=true;lastPosition=position;
        if(discontinuity)ClearCloud();
        if(gate.Step(speed,eligible,now,dt,discontinuity))Fire(position,direction);
        if(age<0)return;
        age+=dt;
        // Brief follow-through keeps volume beside and slightly behind the hero
        // despite the high world-space flight speed; each emitted puff is left behind.
        if(age<=WakeDuration+dt)
        {
            var f=direction.sqrMagnitude>.001f?direction.normalized:crossingDirection;
            while(nextWake<=age&&nextWake<=WakeDuration&&wakeBursts<7)
            {
                EmitWake(position,f);
                nextWake+=.04f;wakeBursts++;
            }
        }
        if(age>=1.7f)age=-1;
    }
    float Rand(float a,float b)=>a+(float)random.NextDouble()*(b-a);
    static void Basis(Vector3 f,out Vector3 side,out Vector3 up)
    {
        side=Vector3.Cross(f,Mathf.Abs(Vector3.Dot(f,Vector3.up))>.97f?Vector3.right:Vector3.up).normalized;
        up=Vector3.Cross(f,side);
    }
    void Puff(Vector3 at,Vector3 vel,float size,float life,float opacity)
    {
        if(!cloud||cloud.particleCount>=CloudCap)return;
        cloud.Emit(new ParticleSystem.EmitParams{
            position=at,velocity=vel,startSize=size,startLifetime=life,
            rotation=Rand(0,360),startColor=new Color(1,1,1,opacity)},1);
    }
    void Fire(Vector3 at,Vector3 direction)
    {
        if(!cloud)return;
        Count++;LastCrossing=at;
        var forward=direction.sqrMagnitude>.001f?direction.normalized:Vector3.forward;
        crossingDirection=forward;
        Basis(forward,out var side,out var up);
        age=0;nextWake=.04f;wakeBursts=0;
        cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        cloud.transform.position=at;cloud.Play();
        random=new System.Random(3813+Count*7907);
        // Irregular, thick, three-dimensional pressure cone. Offsets vary in
        // depth and radius, so it cannot collapse into a thin planar circle.
        // Bigger lobes flank the hero; a thinner top/bottom vapor connects them.
        for(int i=0;i<42;i++)
        {
            bool wing=i<32;
            float a=wing?((i&1)==0?0:Mathf.PI)+Rand(-.72f,.72f):Rand(-Mathf.PI,Mathf.PI);
            Vector3 radial=side*Mathf.Cos(a)+up*Mathf.Sin(a);
            float radius=wing?Rand(.95f,2.7f):Rand(.6f,1.45f);
            float depth=Rand(-1.9f,.65f)-radius*.23f;
            Vector3 pos=at+radial*radius+forward*depth+up*Rand(-.22f,.22f);
            Vector3 vel=radial*Rand(5.5f,11.5f)-forward*Rand(2.1f,6.8f)+up*Rand(-1.4f,1.4f);
            Puff(pos,vel,wing?Rand(1.45f,3.1f):Rand(.95f,2.1f),Rand(.62f,1.15f),wing?Rand(.65f,.9f):Rand(.4f,.7f));
        }
        EmitWake(at,forward);
        // The user-selected SFX volume controls this priority local thunder voice.
        // Gate rearming prevents repeated reports during sustained turbo.
        if(audioSource&&clip){audioSource.Stop();audioSource.volume=PeakFoley.Volume;audioSource.Play();soundPlays++;}
    }
    void EmitWake(Vector3 at,Vector3 forward)
    {
        Basis(forward,out var side,out var up);
        for(int i=0;i<7;i++)
        {
            float direction=(i%2==0?1:-1);
            float lateral=direction*Rand(.72f,1.85f);
            float vertical=Rand(-.9f,1.15f);
            float depth=Rand(-2.7f,-.55f);
            Vector3 radial=(side*lateral+up*vertical).normalized;
            Vector3 pos=at+side*lateral+up*vertical+forward*depth;
            Vector3 vel=radial*Rand(3.6f,7.4f)-forward*Rand(3.8f,7.5f)+up*Rand(-.7f,.7f);
            Puff(pos,vel,Rand(1.4f,2.7f),Rand(.44f,.84f),Rand(.62f,.92f));
        }
    }
#if PEAK_AUTOTEST
    public int TestCloudNear(Vector3 at)
    {
        if(!cloud)return 0;var p=new ParticleSystem.Particle[CloudCap];int count=cloud.GetParticles(p),near=0;
        for(int i=0;i<count;i++)if((p[i].position-at).sqrMagnitude<12*12)near++;
        return near;
    }
    public bool TestVolumetricFront()
    {
        if(!cloud||!cloudTexture||Particles<30)return false;
        var p=new ParticleSystem.Particle[CloudCap];int count=cloud.GetParticles(p);
        Basis(crossingDirection,out var side,out var up);
        float x0=100,x1=-100,y0=100,y1=-100,z0=100,z1=-100;int dense=0;
        for(int i=0;i<count;i++)
        {
            var q=p[i].position-LastCrossing;float x=Vector3.Dot(q,side),y=Vector3.Dot(q,up),z=Vector3.Dot(q,crossingDirection);
            x0=Mathf.Min(x0,x);x1=Mathf.Max(x1,x);y0=Mathf.Min(y0,y);y1=Mathf.Max(y1,y);z0=Mathf.Min(z0,z);z1=Mathf.Max(z1,z);
            if(p[i].startSize>1.4f&&p[i].startColor.a>=150)dense++;
        }
        // Check meaningful 3D thickness and dense billows, not only particle count.
        return x1-x0>3.2f&&y1-y0>1.3f&&z1-z0>1.5f&&dense>=20&&cloudTexture.name=="Billowing condensation";
    }
    public bool TestThunderWaveform()
    {
        if(!clip||clip.length<2.3f||clip.channels!=1)return false;
        var s=new float[clip.samples];if(!clip.GetData(s,0))return false;
        float peak=0;double attack=0,roll=0,end=0;int an=0,rn=0,en=0;
        for(int i=0;i<s.Length;i++)
        {
            float q=Mathf.Abs(s[i]),t=i/(float)clip.frequency;peak=Mathf.Max(peak,q);
            if(t<.2f){attack+=q*q;an++;}
            if(t>=.55f&&t<1.45f){roll+=q*q;rn++;}
            if(t>2.3f){end+=q*q;en++;}
        }
        return peak>.85f&&peak<.96f&&Math.Sqrt(attack/an)>.16&&Math.Sqrt(roll/rn)>.045&&Math.Sqrt(end/en)<.05;
    }
#endif
    public void SetPaused(bool value)
    {
        if(audioSource)audioSource.volume=PeakFoley.Volume;
        if(paused==value)return;paused=value;
        if(!audioSource)return;
        if(value)audioSource.Pause();else audioSource.UnPause();
    }
    void ClearCloud()
    {
        age=-1;wakeBursts=0;nextWake=0;
        if(cloud)cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        if(audioSource)audioSource.Stop();
    }
    public void ResetEffect()
    {
        gate.Reset();hasPosition=false;ClearCloud();
    }
    void OnDestroy()
    {
        if(cloud)Destroy(cloud.gameObject);
        if(cloudMaterial)Destroy(cloudMaterial);if(cloudTexture)Destroy(cloudTexture);if(clip)Destroy(clip);
    }
}
