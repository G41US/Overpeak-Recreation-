using UnityEngine;

// Open-water swimming and powered underwater flight. The city safety slab is
// ignored for this capsule only, and only over validated open water.
public sealed class PeakWaterMovement : MonoBehaviour
{
    public const float Surface=-1.5f, MinimumDepth=-13f;
    PeakPlayer player; CharacterController body; Collider safetyFloor;
    bool ignored, previousWet, initialized; float nextStroke;
    ParticleSystem spray,bubbles; Material sprayMaterial,bubbleMaterial,bedMaterial;Texture2D bedTexture;GameObject bed;
    public bool InWater{get;private set;}
    public bool Submerged=>InWater&&transform.position.y+1.45f<Surface;
    public int SplashCount{get;private set;}
    public bool IsSafety(Collider col)=>col&&col==safetyFloor;
    public void Begin(PeakPlayer p,CharacterController capsule)
    {
        player=p;body=capsule;
        var floor=GameObject.Find("Safety floor"); if(floor)safetyFloor=floor.GetComponent<Collider>();
        var g=new GameObject("Bounded swimming splashes");g.transform.SetParent(transform,false);g.layer=2;
        spray=g.AddComponent<ParticleSystem>();spray.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var m=spray.main;m.loop=false;m.playOnAwake=false;m.simulationSpace=ParticleSystemSimulationSpace.World;m.maxParticles=72;
        m.startLifetime=new ParticleSystem.MinMaxCurve(.35f,.72f);m.startSize=new ParticleSystem.MinMaxCurve(.07f,.36f);
        m.startSpeed=new ParticleSystem.MinMaxCurve(1.7f,6);m.startColor=new ParticleSystem.MinMaxGradient(new Color(.44f,.72f,.85f,.64f),new Color(.92f,1,1,.88f));m.gravityModifier=.7f;
        var em=spray.emission;em.enabled=false;var sh=spray.shape;sh.shapeType=ParticleSystemShapeType.Cone;sh.angle=48;sh.radius=.43f;
        var shader=Shader.Find("Sprites/Default");if(shader){sprayMaterial=new Material(shader){mainTexture=FlightEffects.SoftDot};var r=spray.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=sprayMaterial;r.maxParticleSize=.10f;}
        var bubbleGo=new GameObject("Bounded underwater bubbles");bubbleGo.transform.SetParent(transform,false);bubbleGo.transform.localPosition=Vector3.up; bubbleGo.layer=2;
        bubbles=bubbleGo.AddComponent<ParticleSystem>();bubbles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var bm=bubbles.main;bm.loop=true;bm.playOnAwake=false;bm.maxParticles=38;bm.startLifetime=new ParticleSystem.MinMaxCurve(.5f,1.4f);bm.startSize=new ParticleSystem.MinMaxCurve(.05f,.17f);bm.startSpeed=.25f;bm.gravityModifier=-.08f;bm.simulationSpace=ParticleSystemSimulationSpace.World;bm.startColor=new Color(.72f,.92f,1,.5f);var be=bubbles.emission;be.rateOverTime=10;var bs=bubbles.shape;bs.shapeType=ParticleSystemShapeType.Sphere;bs.radius=.5f;
        if(shader){bubbleMaterial=new Material(shader){mainTexture=FlightEffects.SoftDot};bubbles.GetComponent<ParticleSystemRenderer>().sharedMaterial=bubbleMaterial;}
        // This shallow invented seabed is a visual reference plane, not real surveyed bathymetry.
        bed=GameObject.CreatePrimitive(PrimitiveType.Plane);bed.name="Bounded shallow water seabed";bed.transform.SetParent(transform,false);bed.transform.localScale=Vector3.one*15;
        var bc=bed.GetComponent<Collider>();bc.enabled=false;Destroy(bc);bed.layer=2;
        var surfaceShader=Shader.Find("Standard");if(surfaceShader){bedTexture=new Texture2D(64,64,TextureFormat.RGB24,false){name="Procedural silt and caustic ripples",wrapMode=TextureWrapMode.Repeat};
            for(int y=0;y<64;y++)for(int x=0;x<64;x++){float u=x/63f,v=y/63f;float n=Mathf.PerlinNoise(u*7.5f,v*7.5f);float lines=Mathf.Pow(Mathf.Clamp01(.5f+.5f*Mathf.Sin(u*42+Mathf.Cos(v*21)*2)*Mathf.Sin(v*39+Mathf.Sin(u*15)*2)),6);bedTexture.SetPixel(x,y,Color.Lerp(new Color(.13f,.19f,.17f),new Color(.28f,.37f,.30f),n*.8f+lines*.2f));}bedTexture.Apply(false,true);
            bedMaterial=new Material(surfaceShader){mainTexture=bedTexture,color=new Color(.67f,.87f,.93f)};bedMaterial.mainTextureScale=Vector2.one*30;bedMaterial.SetFloat("_Glossiness",.08f);bedMaterial.EnableKeyword("_EMISSION");bedMaterial.SetColor("_EmissionColor",new Color(.03f,.07f,.065f));bed.GetComponent<Renderer>().sharedMaterial=bedMaterial;
        }bed.SetActive(false);
        if(p.View){var view=p.View.gameObject.GetComponent<PeakUnderwaterView>();if(!view)view=p.View.gameObject.AddComponent<PeakUnderwaterView>();view.SetPlayer(this,p);}
    }
    bool Open(Vector3 at)=>player&&player.city&&player.city.IsBackdropWater(at);
    void Ignore(bool value)
    {
        if(!body||!safetyFloor||ignored==value)return;
        Physics.IgnoreCollision(body,safetyFloor,value);ignored=value;
    }
    public Vector3 ShapeVelocity(Vector3 current, Vector3 old, Vector3 wish,bool flight,bool engaged,bool boost,float dt)
    {
        var at=transform.position;bool open=at.y<5&&Open(at);
        bool approaching=open&&at.y<2.5f&&at.y+current.y*Mathf.Max(.15f,dt)<.18f;
        bool wet=open&&at.y<Surface+.15f;
        // Ignore before the capsule reaches the (invisible) safety slab at y=0.
        Ignore(approaching||wet||(ignored&&at.y<.15f&&open));
        InWater=wet;
        if(!open)return current;
        if(wet)
        {
            if(flight)
            {
                float speed=boost?23:14;
                var target=engaged?Vector3.ClampMagnitude(wish,1)*speed:Vector3.zero;
                current=Vector3.Lerp(old,target,1-Mathf.Exp(-4.5f*dt));
            }
            else
            {
                var target=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(wish,Vector3.up),1)*4.4f;
                current=Vector3.Lerp(old,target,1-Mathf.Exp(-4.6f*dt));
                // The capsule floats with its eyes above the surface; gravity no longer
                // punches through the water. Toggling fly allows a powered ascent.
                current.y=Mathf.Clamp((Surface-1.15f-at.y)*4.2f,-4,6);
            }
            // No horizontally tunnelling through a shore while below the mapped land.
            var ahead=at+Vector3.ProjectOnPlane(current,Vector3.up)*Mathf.Max(dt,.18f);
            if(at.y<-.12f&&!Open(ahead)){current.x=current.z=0;current.y=Mathf.Max(4,current.y);}
            current.y=Mathf.Max(current.y,(MinimumDepth-at.y)/Mathf.Max(.01f,dt));
        }
        else if(approaching&&current.y<0)
        {
            // Entry drag avoids falling a full frame into the seabed from turbo flight.
            current.y=Mathf.Max(current.y,-23);
        }
        return current;
    }
    public void AfterMove(Vector3 before, float speed)
    {
        var at=transform.position;bool wet=at.y<Surface+.15f&&Open(at);
        if(initialized&&wet!=previousWet&&Mathf.Abs(at.y-Surface)<3.5f)
            Splash(at,Mathf.Clamp(Mathf.RoundToInt(speed*1.4f)+12,14,35));
        if(wet&&!Submerged&&speed>1.4f&&Time.time>=nextStroke)
        {
            nextStroke=Time.time+.26f;Splash(at,8);
        }
        InWater=previousWet=wet;initialized=true;
        bool underwater=Submerged;
        if(bed){if(bed.activeSelf!=underwater)bed.SetActive(underwater);if(underwater)bed.transform.SetPositionAndRotation(new Vector3(Mathf.Round(at.x/16)*16,MinimumDepth-1.5f,Mathf.Round(at.z/16)*16),Quaternion.identity);}
        if(bubbles){if(underwater&&!bubbles.isPlaying)bubbles.Play();else if(!underwater&&bubbles.isPlaying)bubbles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);}
        if(at.y>.25f&&!wet)Ignore(false);
    }
    void Splash(Vector3 p,int amount)
    {
        if(!spray||!sprayMaterial)return;p.y=Surface+.06f;
        spray.transform.SetPositionAndRotation(p,Quaternion.LookRotation(Vector3.up,Vector3.forward));
        if(!spray.isPlaying)spray.Play();spray.Emit(amount);SplashCount++;
    }
    public void ResetWater()
    {
        Ignore(false);InWater=previousWet=false;initialized=false;nextStroke=0;
        if(spray)spray.Clear();if(bed)bed.SetActive(false);if(bubbles)bubbles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
    }
    void OnDisable()=>ResetWater();
    void OnDestroy(){ResetWater();if(sprayMaterial)Destroy(sprayMaterial);if(bubbleMaterial)Destroy(bubbleMaterial);if(bedMaterial)Destroy(bedMaterial);if(bedTexture)Destroy(bedTexture);}
}

// Override only the render of the player's actual camera and restore global
// weather/fog immediately afterwards (CityLook remains the authority).
public sealed class PeakUnderwaterView : MonoBehaviour
{
    PeakWaterMovement water;PeakPlayer player;Camera cam;bool changed,oldFog;
    CameraClearFlags oldClear;Color oldBackground,oldFogColor;FogMode oldMode;float oldDensity,oldStart,oldEnd;
    public bool UnderwaterRendering{get;private set;}
    public void SetPlayer(PeakWaterMovement w,PeakPlayer p){water=w;player=p;cam=GetComponent<Camera>();}
    void OnPreCull()
    {
        Restore();
        UnderwaterRendering=water&&player&&cam&&player.city&&cam.transform.position.y<PeakWaterMovement.Surface-.12f&&player.city.IsBackdropWater(cam.transform.position);
        if(!UnderwaterRendering)return;
        changed=true;oldClear=cam.clearFlags;oldBackground=cam.backgroundColor;
        oldFog=RenderSettings.fog;oldFogColor=RenderSettings.fogColor;oldMode=RenderSettings.fogMode;oldDensity=RenderSettings.fogDensity;oldStart=RenderSettings.fogStartDistance;oldEnd=RenderSettings.fogEndDistance;
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.035f,.18f,.23f);
        RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.fogDensity=.055f;RenderSettings.fogColor=cam.backgroundColor;
    }
    void Restore(){if(!changed)return;changed=false;if(cam){cam.clearFlags=oldClear;cam.backgroundColor=oldBackground;}RenderSettings.fog=oldFog;RenderSettings.fogMode=oldMode;RenderSettings.fogColor=oldFogColor;RenderSettings.fogDensity=oldDensity;RenderSettings.fogStartDistance=oldStart;RenderSettings.fogEndDistance=oldEnd;}
    void OnPostRender()=>Restore();
    void OnDisable()=>Restore();
}
