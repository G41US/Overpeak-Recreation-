using UnityEngine;

// Original deterministic cloud texture plus one bounded velocity-stretched rain emitter.
// No full-screen rain overlay or transparent depth grab, to retain the mobile fill-rate budget.
public sealed class CityWeatherVisuals : MonoBehaviour
{
    ParticleSystem rain;
    float nextRoofCheck; bool sheltered;
    Material rainMaterial;
    Texture2D rainTexture;
    public Texture2D Noise {get;private set;}
    public int RainParticles => rain ? rain.particleCount : 0;
    public int RainBudget => rain ? rain.main.maxParticles : 0;
    public static CityWeatherVisuals Create(Transform root)
    {
        var go=new GameObject("Weather visuals");go.transform.SetParent(root,false);
        var weather=go.AddComponent<CityWeatherVisuals>();weather.Build();return weather;
    }
    static float Hash(int x,int y,int seed)
    {
        unchecked{uint n=(uint)(x*374761393+y*668265263+seed*1274126177);n=(n^(n>>13))*1274126177u;return ((n^(n>>16))&0xffffff)/16777215f;}
    }
    static float NoiseAt(float u,float v,int cells,int seed)
    {
        float x=u*cells,y=v*cells;int ix=Mathf.FloorToInt(x),iy=Mathf.FloorToInt(y);
        float fx=x-ix,fy=y-iy;fx=fx*fx*(3-2*fx);fy=fy*fy*(3-2*fy);
        return Mathf.Lerp(Mathf.Lerp(Hash(ix%cells,iy%cells,seed),Hash((ix+1)%cells,iy%cells,seed),fx),Mathf.Lerp(Hash(ix%cells,(iy+1)%cells,seed),Hash((ix+1)%cells,(iy+1)%cells,seed),fx),fy);
    }
    void Build()
    {
        const int width=128;
        Noise=new Texture2D(width,width,TextureFormat.RGBA32,true,true){name="Generated periodic cloud noise",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear};
        var pixels=new Color32[width*width];for(int y=0;y<width;y++)for(int x=0;x<width;x++)
        {float u=(float)x/width,v=(float)y/width;float n=NoiseAt(u,v,4,19)*.50f+NoiseAt(u,v,8,11)*.26f+NoiseAt(u,v,16,23)*.15f+NoiseAt(u,v,32,71)*.09f;byte b=(byte)(Mathf.Clamp01(n)*255);pixels[y*width+x]=new Color32(b,b,b,255);}
        Noise.SetPixels32(pixels);Noise.Apply(true,true);
        var shader=Shader.Find("Sprites/Default");if(!shader)return;
        rainTexture=new Texture2D(16,32,TextureFormat.RGBA32,false,true){name="Generated rain streak mask",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        var streak=new Color32[16*32];for(int y=0;y<32;y++)for(int x=0;x<16;x++){float a=Mathf.Clamp01(1-Mathf.Abs(x-7.5f)/4)*Mathf.Sin(Mathf.PI*y/31f);streak[y*16+x]=new Color32(210,229,255,(byte)(a*180));}
        rainTexture.SetPixels32(streak);rainTexture.Apply(false,true);
        rainMaterial=new Material(shader){name="Weather rain streaks",mainTexture=rainTexture};
        var go=new GameObject("Rain field");go.transform.SetParent(transform,false);
        rain=go.AddComponent<ParticleSystem>();rain.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var m=rain.main;m.loop=true;m.playOnAwake=false;m.simulationSpace=ParticleSystemSimulationSpace.World;m.maxParticles=850;m.startLifetime=.72f;m.startSpeed=23;m.startSize=.07f;m.startColor=new Color(.8f,.9f,1,.52f);
        var shape=rain.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(22,12,22);shape.rotation=new Vector3(90,0,0);
        var emit=rain.emission;emit.enabled=true;emit.rateOverTime=0;
        var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=rainMaterial;renderer.renderMode=ParticleSystemRenderMode.Stretch;renderer.lengthScale=8;renderer.velocityScale=.09f;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
        rain.Play();
    }
    public void Tick(Vector3 camera,Vector3 velocity,float rainIntensity,int quality)
    {
        if(!rain)return;
        int budget=quality==0?180:quality==1?480:850;var m=rain.main;if(m.maxParticles!=budget)m.maxParticles=budget;
        // Forecast only a fraction of a second, so flight doesn't leave visible weather behind.
        rain.transform.position=camera+Vector3.ClampMagnitude(velocity*.09f,10)+Vector3.up*7;
        if(rainIntensity>.05f&&Time.time>=nextRoofCheck)
        {
            nextRoofCheck=Time.time+.35f;
            sheltered=Physics.Raycast(camera+Vector3.up*.1f,Vector3.up,10,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }
        var emit=rain.emission;emit.rateOverTime=(sheltered?0:rainIntensity)*(quality==0?220:quality==1?580:1000);
    }
    void OnDestroy(){if(Noise)Destroy(Noise);if(rainMaterial)Destroy(rainMaterial);if(rainTexture)Destroy(rainTexture);}
}
