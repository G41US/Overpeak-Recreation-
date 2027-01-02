using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Ground takeoff uses the recovered boost clip's existing .875-second event.
// Only the grounded launch is staged. The airborne hover-launch/reversal
// timing and joystick states remain owned by PeakPlayer.
public sealed class PeakCinematicTakeoff : MonoBehaviour
{
    public const float ThrustSeconds=.38f;
    const int DustLimit=96,CrackLimit=64;
    PeakPlayer player;
    ParticleSystem dust;
    Mesh crack;
    MeshRenderer crackRenderer;
    Transform worldFx;
    Material dustMaterial,crackMaterial;
    MaterialPropertyBlock fade;
    readonly List<Vector3> vertices=new List<Vector3>(256);
    readonly List<int> triangles=new List<int>(384);
    readonly List<Color> colors=new List<Color>(256);
    float started=-1,launched=-1,crackAt=-1,nextPressure;
    Vector3 anchor;
    Color dustTint;
    bool canCrack;
    public bool Preparing=>started>=0;
    public float Pressure=>Preparing?Mathf.Clamp01((Time.time-started)/PeakAnimationTiming.GroundLaunch):0;
    public float Thrust=>launched<0?0:Mathf.Clamp01(1-(Time.time-launched)/ThrustSeconds);
    public int LaunchCount {get;private set;}
    public int CrackSegments=>vertices.Count/4;
    public int DustParticles=>dust?dust.particleCount:0;
    public bool CrackVisible=>crackRenderer&&crackRenderer.enabled;

    void Awake()
    {
        player=GetComponent<PeakPlayer>();
        var shader=Shader.Find("Sprites/Default");if(!shader)return;
        worldFx=new GameObject("Ground launch pressure and debris").transform;
        // World-fixed objects: the crack remains on the street as he ascends.
        dustMaterial=new Material(shader){name="Original launch dust",mainTexture=FlightEffects.SoftDot};
        crackMaterial=new Material(shader){name="Original ground fissures"};
        fade=new MaterialPropertyBlock();
        var fx=new GameObject("Launch dust");fx.transform.SetParent(worldFx,false);
        dust=fx.AddComponent<ParticleSystem>();dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=dust.main;main.playOnAwake=false;main.loop=false;main.duration=1.8f;main.maxParticles=DustLimit;
        main.simulationSpace=ParticleSystemSimulationSpace.World;main.startSpeed=0;main.gravityModifier=.22f;
        var em=dust.emission;em.enabled=false;var shape=dust.shape;shape.enabled=false;
        var color=dust.colorOverLifetime;color.enabled=true;
        var gradient=new Gradient();
        gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
            new[]{new GradientAlphaKey(.25f,0),new GradientAlphaKey(1,.1f),new GradientAlphaKey(.38f,.6f),new GradientAlphaKey(0,1)});
        color.color=gradient;
        var sizes=dust.sizeOverLifetime;sizes.enabled=true;
        sizes.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.7f),new Keyframe(.2f,1.15f),new Keyframe(1,1.9f)));
        var render=dust.GetComponent<ParticleSystemRenderer>();
        render.sharedMaterial=dustMaterial;render.renderMode=ParticleSystemRenderMode.Billboard;
        render.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;render.receiveShadows=false;
        var fissures=new GameObject("Launch surface fissures");fissures.transform.SetParent(worldFx,false);
        crack=new Mesh{name="Bounded branching surface fissures"};crack.MarkDynamic();
        fissures.AddComponent<MeshFilter>().sharedMesh=crack;
        crackRenderer=fissures.AddComponent<MeshRenderer>();crackRenderer.sharedMaterial=crackMaterial;
        crackRenderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;crackRenderer.receiveShadows=false;crackRenderer.enabled=false;
    }

    static bool Floor(Vector3 feet,out RaycastHit hit)
        =>Physics.Raycast(feet+Vector3.up*.4f,Vector3.down,out hit,.72f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)&&hit.normal.y>.65f;

    // This must be called before changing Flying; airborne toggles do not fake a ground event.
    public bool Begin(float now,bool grounded)
    {
        if(!player||!Floor(transform.position,out var hit)||(!grounded&&Mathf.Abs(transform.position.y-hit.point.y)>.13f)||Mathf.Abs(player.Velocity.y)>3||hit.collider.GetComponentInParent<CityInteractable>())return false;
        CancelMotion();
        anchor=hit.point;started=now;nextPressure=now;if(dust)dust.transform.position=anchor;
        var surface=player.city?player.city.AudioSurface(anchor):FoleySurface.Unknown;
        canCrack=surface!=FoleySurface.Water&&surface!=FoleySurface.Sand&&!hit.collider.GetComponentInParent<CityInteractable>();
        dustTint=surface==FoleySurface.Water?new Color(.73f,.87f,.95f,.45f):
            surface==FoleySurface.Dirt?new Color(.71f,.61f,.47f,.50f):new Color(.78f,.74f,.66f,.47f);
        return true;
    }

    // Called before TickFlightMarkers, using exactly the same time gate.
    public void Tick(float now)
    {
        if(Preparing)
        {
            if(now>=started+PeakAnimationTiming.GroundLaunch)
            {
                started=-1;launched=now;LaunchCount++;
                if(canCrack)BuildCrack(anchor,now);
                EmitDust(54,1,true);
                PeakFoley.EmitImpact(anchor,35);
            }
            else if(now>=nextPressure)
            {
                float intensity=Pressure;nextPressure=now+.12f;
                EmitDust(Mathf.RoundToInt(Mathf.Lerp(3,7,intensity)),intensity,false);
            }
        }
        if(crackRenderer&&crackRenderer.enabled)
        {
            float age=now-crackAt;
            if(age>=6.5f){crackRenderer.enabled=false;crack.Clear();vertices.Clear();}
            else {
                fade.Clear();fade.SetColor("_Color",new Color(1,1,1,Mathf.Clamp01((6.5f-age)/1.5f)));crackRenderer.SetPropertyBlock(fade);
            }
        }
    }

    public Vector3 ResolveVelocity(Vector3 velocity)
    {
        // Pin the controller to the street while the recovered windup plays;
        // the existing marker releases him. An upward burst then decays into
        // ordinary hover/cruise without changing the normal flight speed caps.
        if(Preparing)return Vector3.down*2f;
        float t=Thrust;
        if(t>0)velocity.y=Mathf.Max(velocity.y,22f*t*t);
        return velocity;
    }
    public void StopThrust(){launched=-1;}
    public void CancelMotion()
    {
        bool pending=Preparing;started=launched=-1;
        if(pending&&dust)dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
    }
    public void ResetEffect()
    {
        started=launched=crackAt=-1;
        if(dust)dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        if(crackRenderer)crackRenderer.enabled=false;
        if(crack)crack.Clear();vertices.Clear();triangles.Clear();colors.Clear();
    }

    void EmitDust(int count,float strength,bool explosive)
    {
        if(!dust)return;if(!dust.isPlaying)dust.Play();
        // Deterministic golden-angle radial flow; no per-frame heap allocation,
        // no collision debris bodies and a strict 96-particle shared budget.
        count=Mathf.Min(count,DustLimit-dust.particleCount);
        for(int i=0;i<count;i++)
        {
            float angle=i*2.399963f+Time.time*3.1f,v=.5f+.5f*Mathf.Sin(i*4.197f+strength);
            var dir=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            var p=new ParticleSystem.EmitParams{
                position=anchor+Vector3.up*.065f+dir*Mathf.Lerp(.18f,.52f,v),
                velocity=dir*Mathf.Lerp(explosive?3.5f:.4f,explosive?9.5f:2.7f,v)+Vector3.up*Mathf.Lerp(.16f,explosive?2.3f:.7f,v),
                startLifetime=Mathf.Lerp(.48f,explosive?1.3f:.78f,v),
                startSize=Mathf.Lerp(explosive?.45f:.16f,explosive?1.05f:.50f,v),
                startColor=dustTint,applyShapeToPosition=false
            };
            dust.Emit(p,1);
        }
    }

    bool Project(Vector3 p,out Vector3 result)
    {
        result=Vector3.zero;
        if(!Physics.Raycast(p+Vector3.up*.45f,Vector3.down,out var hit,1.18f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||
            hit.normal.y<.65f||Mathf.Abs(hit.point.y-anchor.y)>.36f||hit.collider.GetComponentInParent<CityInteractable>())return false;
        result=hit.point+hit.normal*.023f-anchor;
        return true;
    }
    void Segment(Vector3 a,Vector3 b,float width,float darkness)
    {
        if(vertices.Count/4>=CrackLimit||!Project(a,out var p)||!Project(b,out var q))return;
        var side=Vector3.Cross(Vector3.up,q-p).normalized*width*.5f;int n=vertices.Count;
        vertices.Add(p-side);vertices.Add(p+side);vertices.Add(q+side*.7f);vertices.Add(q-side*.7f);
        for(int i=0;i<4;i++)colors.Add(new Color(.09f,.075f,.065f,darkness));
        triangles.Add(n);triangles.Add(n+1);triangles.Add(n+2);triangles.Add(n);triangles.Add(n+2);triangles.Add(n+3);
    }
    void BuildCrack(Vector3 center,float now)
    {
        if(!crackRenderer)return;
        vertices.Clear();triangles.Clear();colors.Clear();anchor=center;
        // Jagged radial fissures with short diagonal offshoots, projected onto
        // actual road/roof collision rather than a floating flat decal.
        for(int arm=0;arm<10;arm++)
        {
            float angle=arm*2*Mathf.PI/10+.17f*Mathf.Sin(arm*9.2f);
            var dir=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            var across=Vector3.Cross(Vector3.up,dir);
            float extent=Mathf.Lerp(.88f,2.4f,.5f+.5f*Mathf.Sin(arm*6.85f));
            var cursor=center+dir*.14f;
            for(int k=1;k<=4;k++)
            {
                var next=center+dir*(extent*k/4f)+across*.14f*Mathf.Sin(k*2.1f+arm);
                Segment(cursor,next,Mathf.Lerp(.059f,.018f,(k-1)/3f),Mathf.Lerp(.86f,.52f,k/4f));
                if(k==2||k==3){var branch=Vector3.Lerp(cursor,next,.6f);Segment(branch,branch+dir*.24f+across*((arm+k)%2==0?.35f:-.35f),.022f,.65f);}
                cursor=next;
            }
        }
        crack.Clear();crack.SetVertices(vertices);crack.SetColors(colors);crack.SetTriangles(triangles,0);crack.RecalculateBounds();
        crackRenderer.transform.position=center;crackAt=now;crackRenderer.enabled=vertices.Count>0;
    }
    void OnDisable()=>ResetEffect();
    void OnDestroy(){if(worldFx)Destroy(worldFx.gameObject);if(crack)Destroy(crack);if(dustMaterial)Destroy(dustMaterial);if(crackMaterial)Destroy(crackMaterial);}

#if PEAK_AUTOTEST
    public static IEnumerator RuntimeTest(CityGame game,PeakPlayer player,RecoveredFlightHero hero,Vector3 road,System.Func<string,IEnumerator> shot)
    {
        var fx=player.GetComponent<PeakCinematicTakeoff>();
        if(!fx){Debug.Log("PeakTest: FAILED cinematic takeoff missing");Application.Quit(1);yield break;}
        IEnumerator Ground()
        {
            game.Travel(road+Vector3.up*.3f);player.TestPose(25,4,false,Vector2.zero,false);player.TestSide=true;player.TestAngle=85;player.TestRange=4.5f;player.TestAim=.8f;
            for(int i=0;i<40;i++)yield return null;
        }
        IEnumerator PressFly()
        {
            var button=player.PadRect(PeakPlayer.Pad.Fly).center;
            player.TestJoystickPointer(button,true);yield return null;
            player.TestJoystickPointer(button,false);yield return null;
        }
        // Airborne hover/fall toggle must never manufacture ground pressure or cracks.
        game.Travel(road+Vector3.up*25);player.TestPose(25,4,false,Vector2.zero,false);yield return null;
        yield return PressFly();
        if(fx.Preparing||fx.CrackVisible||fx.DustParticles>0){Debug.Log("PeakTest: FAILED airborne toggle created ground launch");Application.Quit(1);yield break;}
        yield return Ground();
        int before=fx.LaunchCount,count=0;float marker=-1;
        void OnMarker(string name,Vector3 where){if(name=="StartFlight"){marker=Time.time;count++;}}
        player.AnimationEvent+=OnMarker;
        var origin=player.transform.position;float begin=Time.time;
        yield return PressFly();
        for(int i=0;i<11;i++)yield return null;
        if(!fx.Preparing||fx.Pressure<.3f||fx.LaunchCount!=before||hero.CurrentClip!=1867||
            Mathf.Abs(player.transform.position.y-origin.y)>.18f||Mathf.Abs(hero.SoleGap)>.10f||fx.DustParticles==0||count!=0)
        {
            Debug.Log("PeakTest: FAILED grounded windup planted boost clip="+hero.CurrentClip+" pressure="+fx.Pressure+" particles="+fx.DustParticles);player.AnimationEvent-=OnMarker;Application.Quit(1);yield break;
        }
        yield return shot("52a_cinematic_launch_windup");
        for(int k=0;k<30&&fx.LaunchCount==before;k++)yield return null;
        if(fx.LaunchCount!=before+1||count!=1||marker-begin<PeakAnimationTiming.GroundLaunch-.04f||
            marker-begin>PeakAnimationTiming.GroundLaunch+.12f||fx.DustParticles<24||fx.DustParticles>DustLimit||
            !fx.CrackVisible||fx.CrackSegments<10||fx.CrackSegments>CrackLimit||player.Velocity.y<10)
        {
            Debug.Log("PeakTest: FAILED cinematic burst count="+count+" marker="+(marker-begin)+" dust="+fx.DustParticles+" cracks="+fx.CrackSegments+" vy="+player.Velocity.y);player.AnimationEvent-=OnMarker;Application.Quit(1);yield break;
        }
        yield return shot("52b_cinematic_launch_burst");
        for(int i=0;i<36;i++)yield return null;
        if(player.transform.position.y<origin.y+2||player.Speed>1.5f||fx.LaunchCount!=before+1||count!=1)
        {Debug.Log("PeakTest: FAILED launch does not settle into hover");player.AnimationEvent-=OnMarker;Application.Quit(1);yield break;}
        yield return Ground();
        if(fx.CrackVisible||fx.DustParticles>0){Debug.Log("PeakTest: FAILED travel reset takeoff effects");player.AnimationEvent-=OnMarker;Application.Quit(1);yield break;}
        yield return PressFly();for(int i=0;i<6;i++)yield return null;
        if(!fx.Preparing){Debug.Log("PeakTest: FAILED cancellation setup");player.AnimationEvent-=OnMarker;Application.Quit(1);yield break;}
        yield return PressFly();
        for(int i=0;i<35;i++)yield return null;
        if(fx.Preparing||player.Flying||fx.LaunchCount!=before+1||count!=1||fx.CrackVisible||fx.DustParticles>0)
        {Debug.Log("PeakTest: FAILED canceled launch must not fire");player.AnimationEvent-=OnMarker;Application.Quit(1);yield break;}
        // The exact menu/focus input-release path also cancels the pending ground marker.
        yield return PressFly();for(int i=0;i<6;i++)yield return null;
        if(!fx.Preparing){Debug.Log("PeakTest: FAILED release-input cancellation setup");player.AnimationEvent-=OnMarker;Application.Quit(1);yield break;}
        player.ReleaseInput();for(int i=0;i<30;i++)yield return null;
        player.AnimationEvent-=OnMarker;
        if(fx.Preparing||player.Flying||fx.LaunchCount!=before+1||count!=1||fx.CrackVisible||fx.DustParticles>0)
        {Debug.Log("PeakTest: FAILED released input must not launch");Application.Quit(1);yield break;}
        player.TestSide=false;
        Debug.Log("PeakTest: cinematic grounded takeoff marker, planted pose, bounded dust fissures and cancel OK");
    }
#endif
}
