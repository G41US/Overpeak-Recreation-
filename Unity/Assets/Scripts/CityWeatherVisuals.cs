using UnityEngine;

// Original deterministic cloud texture plus one bounded velocity-stretched rain emitter.
// No full-screen rain overlay or transparent depth grab, to retain the mobile fill-rate budget.
public sealed class CityWeatherVisuals : MonoBehaviour
{
    ParticleSystem rain,snow;
    Material cloudMaterial,snowMaterial;Texture2D snowTexture;Mesh deckMesh;readonly GameObject[] decks=new GameObject[2];
    float nextRoofCheck; bool sheltered;
    Material rainMaterial;
    Texture2D rainTexture;
    public Texture2D Noise {get;private set;}
    public int RainParticles => rain ? rain.particleCount : 0;
    public int RainBudget => rain ? rain.main.maxParticles : 0;
    public int SnowParticles=>snow?snow.particleCount:0;public int SnowBudget=>snow?snow.main.maxParticles:0;
    public int CloudDeckCount{get{int n=0;foreach(var d in decks)if(d&&d.activeSelf)n++;return n;}}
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
        BuildCloudDeck();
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
        rain.Play();BuildSnow(shader);
    }
    void BuildCloudDeck()
    {
        var shader=Shader.Find("Peak/CityCloudDeck");if(!shader)return;
        cloudMaterial=new Material(shader){name="Cloud deck, world-space noise"};cloudMaterial.SetTexture("_CloudNoise",Noise);
        const float r=9500;
        deckMesh=new Mesh{name="Bounded atmospheric cloud sheet",vertices=new[]{new Vector3(-r,0,-r),new Vector3(-r,0,r),new Vector3(r,0,r),new Vector3(r,0,-r)},triangles=new[]{0,1,2,0,2,3},uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right}};
        deckMesh.RecalculateBounds();
        for(int i=0;i<decks.Length;i++)
        {
            var go=decks[i]=new GameObject(i==0?"Cloud base":"Cloud tops");go.transform.SetParent(transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=deckMesh;var rmesh=go.AddComponent<MeshRenderer>();rmesh.sharedMaterial=cloudMaterial;
            rmesh.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;rmesh.receiveShadows=false;
        }
    }
    void BuildSnow(Shader shader)
    {
        const int n=32;snowTexture=new Texture2D(n,n,TextureFormat.RGBA32,false,true){name="Procedural soft snowflake",wrapMode=TextureWrapMode.Clamp};
        var pixels=new Color32[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            float u=(x+.5f)/n*2-1,v=(y+.5f)/n*2-1,r=Mathf.Sqrt(u*u+v*v),a=Mathf.Atan2(v,u);
            float spokes=Mathf.Pow(Mathf.Abs(Mathf.Cos(a*3)),14)*Mathf.Clamp01(1-r);
            float alpha=Mathf.Exp(-r*r*11)+spokes*.55f;
            pixels[y*n+x]=new Color32(237,247,255,(byte)(Mathf.Clamp01(alpha)*255));
        }
        snowTexture.SetPixels32(pixels);snowTexture.Apply(false,true);
        snowMaterial=new Material(shader){name="Weather snowflakes",mainTexture=snowTexture};
        var go=new GameObject("Snow field");go.transform.SetParent(transform,false);
        snow=go.AddComponent<ParticleSystem>();snow.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var m=snow.main;m.loop=true;m.playOnAwake=false;m.simulationSpace=ParticleSystemSimulationSpace.World;m.maxParticles=720;
        m.startLifetime=new ParticleSystem.MinMaxCurve(2.8f,4.8f);m.startSpeed=new ParticleSystem.MinMaxCurve(.7f,2.5f);m.startSize=new ParticleSystem.MinMaxCurve(.09f,.20f);
        m.startColor=new Color(.92f,.97f,1,.78f);m.gravityModifier=.035f;
        var shape=snow.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(28,12,28);shape.rotation=new Vector3(90,0,0);
        var wind=snow.velocityOverLifetime;wind.enabled=true;wind.space=ParticleSystemSimulationSpace.World;wind.x=new ParticleSystem.MinMaxCurve(-.6f,1.4f);wind.y=new ParticleSystem.MinMaxCurve(-.7f,-.25f);wind.z=new ParticleSystem.MinMaxCurve(-.4f,.8f);
        var emit=snow.emission;emit.enabled=true;emit.rateOverTime=0;
        var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=snowMaterial;renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.maxParticleSize=.035f;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
        snow.Play();
    }
    public void Tick(Vector3 camera,Vector3 velocity,float rainIntensity,float snowIntensity,int quality,float cloud,float drive,float night)
    {
        // Cloud source reference: OverCloudsPlane (original level2 #98, Cloud 3 material).
        // Separate base and top, snapped horizontally only; weather persists while flying through.
        if(cloudMaterial)
        {
            cloudMaterial.SetFloat("_CloudAmount",cloud);cloudMaterial.SetFloat("_Drive",drive);cloudMaterial.SetFloat("_Night",night);
            for(int i=0;i<decks.Length;i++)
            {
                var d=decks[i];d.SetActive(i==0||quality>0);
                float y=quality==0?(PeakFlightAltitude.CloudBase+PeakFlightAltitude.CloudTop)*.5f:i==0?PeakFlightAltitude.CloudBase+35:PeakFlightAltitude.CloudTop-30;
                d.transform.position=new Vector3(Mathf.Round(camera.x/400)*400,y,Mathf.Round(camera.z/400)*400);
            }
        }
        float humidity=Mathf.Max(rainIntensity,snowIntensity);
        if(humidity>.05f&&Time.time>=nextRoofCheck)
        {
            nextRoofCheck=Time.time+.35f;
            sheltered=Physics.Raycast(camera+Vector3.up*.1f,Vector3.up,10,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }
        else if(humidity<=.05f)sheltered=false;
        if(rain)
        {
            int budget=quality==0?180:quality==1?480:850;var m=rain.main;if(m.maxParticles!=budget)m.maxParticles=budget;
            rain.transform.position=camera+Vector3.ClampMagnitude(velocity*.09f,10)+Vector3.up*7;
            var emit=rain.emission;emit.rateOverTime=(sheltered?0:rainIntensity)*(quality==0?220:quality==1?580:1000);
        }
        if(snow)
        {
            int budget=quality==0?180:quality==1?420:720;var m=snow.main;if(m.maxParticles!=budget)m.maxParticles=budget;
            snow.transform.position=camera+Vector3.ClampMagnitude(velocity*.10f,12)+Vector3.up*6;
            var emit=snow.emission;emit.rateOverTime=(sheltered?0:snowIntensity)*(quality==0?45:quality==1?105:175);
            if(snowIntensity<.01f&&snow.particleCount>0&&camera.y>PeakFlightAltitude.CloudTop+200)snow.Clear();
        }
    }
    void OnDestroy(){if(Noise)Destroy(Noise);if(rainMaterial)Destroy(rainMaterial);if(rainTexture)Destroy(rainTexture);if(snowMaterial)Destroy(snowMaterial);if(snowTexture)Destroy(snowTexture);if(cloudMaterial)Destroy(cloudMaterial);if(deckMesh)Destroy(deckMesh);}
}
