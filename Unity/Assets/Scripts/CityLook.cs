using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

// Sun, sky, haze, reflections and colour grading, by day and by night.
public sealed class CityLook : MonoBehaviour
{
    PeakPlayer player; OverPeak.World.CityStreamer city; Light sun,glow; Material sky; ReflectionProbe probe; PostProcessLayer layer; AmbientOcclusion occlusion; Bloom bloom; ColorGrading grade;
    readonly Light[] lamps=new Light[6]; readonly List<Vector3> nearby=new List<Vector3>(); float nextProbe,nextLamps,nextClimate,nextFlash,flash; int quality=2,probeRender=-1,flashSerial; CityWeatherVisuals weatherVisuals; bool customSky,cinematic; float cloud=.28f,rain,drive,snow,clockHour=12,nightBlend,twilight;float saveClockAt;
    public bool Night { get; private set; }
    public int StreetLampBudget=>quality==0?1:quality==1?3:lamps.Length;
    public int ActiveStreetLamps {get{int total=0;foreach(var lamp in lamps)if(lamp&&lamp.enabled)total++;return total;}}
    public enum Weather { Clear, Cloudy, Rain, Storm, Snow }
    public enum TimeMode { Day, Night, Automatic }
    public TimeMode CurrentTimeMode{get;private set;}
    public float ClockHour=>clockHour;public float NightBlend=>nightBlend;public float Twilight=>twilight;
    public float SnowCoverage{get;private set;}
    public float AboveClouds=>player?PeakFlightAltitude.AboveCloudBlend(player.transform.position.y):0;
    public string TimeLabel=>CurrentTimeMode==TimeMode.Automatic?"Auto "+Mathf.FloorToInt(clockHour).ToString("00")+":"+Mathf.FloorToInt(Mathf.Repeat(clockHour,1)*60).ToString("00"):CurrentTimeMode.ToString();
    public Weather CurrentWeather {get;private set;}
    public string WeatherLabel => CurrentWeather.ToString();
    public float Wetness {get;private set;}
    public int RainParticleCount => weatherVisuals?weatherVisuals.RainParticles:0;
    public int RainParticleBudget => weatherVisuals?weatherVisuals.RainBudget:0;
    public int SnowParticleCount=>weatherVisuals?weatherVisuals.SnowParticles:0;public int SnowParticleBudget=>weatherVisuals?weatherVisuals.SnowBudget:0;public int CloudDeckCount=>weatherVisuals?weatherVisuals.CloudDeckCount:0;
    public void CycleWeather()=>SetWeather((Weather)(((int)CurrentWeather+1)%5));
    public void SetWeather(Weather weather)
    {
        CurrentWeather=(Weather)Mathf.Clamp((int)weather,0,4);
        PlayerPrefs.SetInt("peak.weather",(int)CurrentWeather); nextClimate=0;nextProbe=0;nextFlash=Time.time+18;
    }

    public void Begin(PeakPlayer p,OverPeak.World.CityStreamer c)
    {
        player=p;city=c;var cam=p.View;cam.allowHDR=true;cam.clearFlags=CameraClearFlags.Skybox;OverPeak.World.CityBreakableSection.LimitView(cam);
        sun=new GameObject("Sun").AddComponent<Light>();sun.type=LightType.Directional;sun.transform.rotation=Quaternion.Euler(33,-38,0);sun.shadowStrength=.85f;sun.shadowBias=.04f;sun.shadowNormalBias=.3f;RenderSettings.sun=sun;
        weatherVisuals=CityWeatherVisuals.Create(transform);var skyShader=Shader.Find("Peak/CitySky");customSky=skyShader&&skyShader.isSupported;sky=new Material(customSky?skyShader:Shader.Find("Skybox/Procedural"));if(customSky)sky.SetTexture("_CloudNoise",weatherVisuals.Noise);else{sky.SetFloat("_SunSize",.035f);sky.SetFloat("_SunSizeConvergence",6);sky.SetFloat("_AtmosphereThickness",.95f);sky.SetColor("_GroundColor",new Color(.52f,.56f,.60f));}RenderSettings.skybox=sky;
        RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;
        QualitySettings.realtimeReflectionProbes=true;
        probe=new GameObject("City reflections").AddComponent<ReflectionProbe>();probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.hdr=true;probe.size=new Vector3(9000,3000,9000);probe.farClipPlane=600;probe.shadowDistance=0;probe.clearFlags=ReflectionProbeClearFlags.Skybox;
        for(int i=0;i<lamps.Length;i++){var l=lamps[i]=new GameObject("Street light").AddComponent<Light>();l.transform.SetParent(transform);l.type=LightType.Point;l.range=20;l.intensity=3.1f;l.color=new Color(1,.82f,.61f);l.renderMode=LightRenderMode.ForcePixel;l.enabled=false;}
        glow=new GameObject("Hero light").AddComponent<Light>();glow.transform.SetParent(p.transform,false);glow.type=LightType.Point;glow.range=8;glow.intensity=2.6f;glow.color=new Color(.78f,.86f,1);glow.renderMode=LightRenderMode.ForcePixel;
        Grade(cam);SetWeather((Weather)PlayerPrefs.GetInt("peak.weather",0));ApplyClimate(true);Debug.Log("PeakLook: weather controls, reflective water and clouds ready (sky="+customSky+")");
    }
    void Grade(Camera cam)
    {
        var resources=Resources.Load<PostProcessResources>("PeakPostProcessResources");if(!resources){Debug.LogWarning("No post-processing in this build");return;}
        // A player build has no serialized resources on the layer, so they are handed over before it first runs.
        cam.gameObject.SetActive(false);layer=cam.gameObject.AddComponent<PostProcessLayer>();layer.Init(resources);layer.volumeTrigger=cam.transform;layer.volumeLayer=1;cam.gameObject.SetActive(true);
        grade=ScriptableObject.CreateInstance<ColorGrading>();grade.enabled.Override(true);
        grade.gradingMode.Override(SystemInfo.supports3DRenderTextures&&SystemInfo.supportsComputeShaders?GradingMode.HighDefinitionRange:GradingMode.LowDefinitionRange);
        grade.tonemapper.Override(Tonemapper.ACES);grade.postExposure.Override(.45f);grade.temperature.Override(7);grade.saturation.Override(10);grade.contrast.Override(5);
        grade.lift.Override(new Vector4(.97f,1,1.05f,-.01f));grade.gain.Override(new Vector4(1.04f,1,.95f,.01f));
        bloom=ScriptableObject.CreateInstance<Bloom>();bloom.enabled.Override(true);bloom.intensity.Override(1);bloom.threshold.Override(1.35f);bloom.softKnee.Override(.5f);bloom.clamp.Override(10);bloom.diffusion.Override(7);bloom.fastMode.Override(true);
        occlusion=ScriptableObject.CreateInstance<AmbientOcclusion>();occlusion.enabled.Override(true);occlusion.mode.Override(AmbientOcclusionMode.ScalableAmbientObscurance);occlusion.intensity.Override(.7f);occlusion.radius.Override(.5f);occlusion.quality.Override(AmbientOcclusionQuality.Medium);
        PostProcessManager.instance.QuickVolume(0,100,grade,bloom,occlusion);
    }
    public void SetQuality(int q)
    {
        cinematic=q>=3;q=Mathf.Min(2,q);quality=q;player.View.farClipPlane=cinematic?11000:8000;nextClimate=0;
        QualitySettings.shadows=q==0?ShadowQuality.Disable:q==1?ShadowQuality.HardOnly:ShadowQuality.All;QualitySettings.shadowResolution=q==2?ShadowResolution.VeryHigh:ShadowResolution.Medium;QualitySettings.shadowCascades=q==2?4:2;
        QualitySettings.antiAliasing=q==2?4:0;QualitySettings.pixelLightCount=q==2?6:q==1?3:1;QualitySettings.vSyncCount=0;Application.targetFrameRate=q==2?60:30;
        sun.shadows=q==0?LightShadows.None:q==1?LightShadows.Hard:LightShadows.Soft;player.View.allowHDR=q>0;
        if(layer){layer.enabled=q>0;layer.antialiasingMode=q==1?PostProcessLayer.Antialiasing.FastApproximateAntialiasing:PostProcessLayer.Antialiasing.None;layer.fastApproximateAntialiasing.fastMode=true;occlusion.enabled.value=q==2;bloom.fastMode.value=q<2;}
        probe.enabled=q>0;probe.resolution=q==2?128:64;nextProbe=0;probeRender=-1;nextLamps=0;Shader.SetGlobalFloat("_CityLookQuality",q);
    }
    public void RestoreTimeMode()
    {
        int old=PlayerPrefs.GetInt("peak.night",0);
        CurrentTimeMode=(TimeMode)Mathf.Clamp(PlayerPrefs.GetInt("peak.timeMode",old==1?1:0),0,2);
        clockHour=Mathf.Repeat(PlayerPrefs.GetFloat("peak.timeHour",12),24);
        if(CurrentTimeMode!=TimeMode.Automatic)clockHour=CurrentTimeMode==TimeMode.Night?22:12;
        nextProbe=nextLamps=nextClimate=0;ApplyClimate(true);
    }
    public void SetNight(bool night)=>SetTimeMode(night?TimeMode.Night:TimeMode.Day);
    public void CycleTimeMode()=>SetTimeMode((TimeMode)(((int)CurrentTimeMode+1)%3));
    public void SetTimeMode(TimeMode mode)
    {
        mode=(TimeMode)Mathf.Clamp((int)mode,0,2);
        if(mode==TimeMode.Day)clockHour=12;else if(mode==TimeMode.Night)clockHour=22;
        CurrentTimeMode=mode;PlayerPrefs.SetInt("peak.timeMode",(int)mode);PlayerPrefs.SetInt("peak.night",mode==TimeMode.Night?1:0);PlayerPrefs.SetFloat("peak.timeHour",clockHour);PlayerPrefs.Save();
        nextProbe=nextLamps=nextClimate=0;ApplyClimate(true);
        if(!Night)foreach(var l in lamps)if(l)l.enabled=false;
    }
    // A 20-minute game day. The manual day/night presets remain exactly
    // selectable; auto moves continuously through sunrise and sunset.
    const float SecondsPerHour=50;
    void UpdateClock()
    {
        if(CurrentTimeMode!=TimeMode.Automatic)return;
        clockHour=Mathf.Repeat(clockHour+Time.deltaTime/SecondsPerHour,24);
        if(Time.unscaledTime>saveClockAt){saveClockAt=Time.unscaledTime+30;PlayerPrefs.SetFloat("peak.timeHour",clockHour);}
    }
    void ApplyClimate(bool force=false)
    {
        float targetCloud=CurrentWeather==Weather.Clear?.24f:CurrentWeather==Weather.Cloudy?.69f:CurrentWeather==Weather.Rain?.86f:CurrentWeather==Weather.Snow?.86f:1;
        float targetRain=CurrentWeather==Weather.Rain?.65f:CurrentWeather==Weather.Storm?1:0;
        float targetSnow=CurrentWeather==Weather.Snow?1:0;
        float targetDrive=CurrentWeather==Weather.Clear?0:CurrentWeather==Weather.Cloudy?.35f:CurrentWeather==Weather.Rain?.68f:CurrentWeather==Weather.Snow?.48f:1;
        float t=force?1:1-Mathf.Exp(-.11f*2.8f);
        cloud=Mathf.Lerp(cloud,targetCloud,t);rain=Mathf.Lerp(rain,targetRain,t);snow=Mathf.Lerp(snow,targetSnow,t);drive=Mathf.Lerp(drive,targetDrive,t);
        Wetness=Mathf.MoveTowards(Wetness,targetRain,.11f*(targetRain>Wetness?.24f:.055f));
        SnowCoverage=Mathf.MoveTowards(SnowCoverage,targetSnow,.11f*(targetSnow>SnowCoverage?.065f:.025f));
        Shader.SetGlobalFloat("_CityWet",Wetness);Shader.SetGlobalFloat("_CityRain",rain);Shader.SetGlobalFloat("_CitySnow",SnowCoverage);
        float theta=(clockHour-6)*Mathf.PI/12,sunHeight=Mathf.Sin(theta);
        if(CurrentTimeMode==TimeMode.Automatic)
        {
            nightBlend=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.20f,.22f,sunHeight));
            twilight=(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.02f,.38f,Mathf.Abs(sunHeight))));
        }
        else{nightBlend=CurrentTimeMode==TimeMode.Night?1:0;twilight=0;}
        bool wasNight=Night;Night=nightBlend>.42f;if(wasNight!=Night){nextLamps=0;nextProbe=0;if(!Night)foreach(var l in lamps)if(l)l.enabled=false;}
        glow.enabled=nightBlend>.25f;glow.intensity=2.6f*nightBlend;Shader.SetGlobalFloat("_CityNight",nightBlend);
        Vector3 sunDirection,moonDirection;
        if(CurrentTimeMode==TimeMode.Automatic)
        {
            sunDirection=new Vector3(Mathf.Cos(theta)*.96f,sunHeight,-.27f).normalized;
            moonDirection=-sunDirection;
            Vector3 lightDirection=Vector3.Lerp(sunDirection,moonDirection,nightBlend);
            if(lightDirection.sqrMagnitude<.01f)lightDirection=new Vector3(.8f,.12f,-.4f);
            // Directional light remains physically above the floor as sunset passes;
            // the visible sun/moon discs cross the actual horizon independently.
            lightDirection.y=Mathf.Max(.04f,Mathf.Abs(lightDirection.y));sun.transform.rotation=Quaternion.LookRotation(-lightDirection.normalized);
        }
        else
        {
            sun.transform.rotation=Night?Quaternion.Euler(24,135,0):Quaternion.Euler(33,-38,0);
            sunDirection=Night?new Vector3(.7f,-.5f,.2f).normalized:-sun.transform.forward;
            moonDirection=Night?-sun.transform.forward:new Vector3(-.5f,-.65f,.3f).normalized;
        }
        float weatherLight=(1-drive*.66f),dayIntensity=Mathf.Lerp(1.42f,.50f,twilight);
        sun.intensity=Mathf.Lerp(dayIntensity,.64f,nightBlend)*weatherLight+flash*.7f;
        sun.color=Color.Lerp(Color.Lerp(new Color(1,.94f,.82f),new Color(1,.55f,.30f),twilight*.78f),new Color(.52f,.63f,.95f),nightBlend);
        sun.color=Color.Lerp(sun.color,new Color(.78f,.83f,.90f),drive*.8f);
        RenderSettings.ambientSkyColor=Color.Lerp(Color.Lerp(new Color(.66f,.77f,.94f),new Color(.28f,.34f,.55f),nightBlend),Color.Lerp(new Color(.47f,.51f,.57f),new Color(.12f,.16f,.22f),nightBlend),drive);
        RenderSettings.ambientEquatorColor=Color.Lerp(Color.Lerp(new Color(.63f,.65f,.67f),new Color(.25f,.27f,.37f),nightBlend),Color.Lerp(new Color(.44f,.48f,.52f),new Color(.11f,.13f,.18f),nightBlend),drive);
        RenderSettings.ambientGroundColor=Color.Lerp(new Color(.35f,.35f,.36f),new Color(.15f,.16f,.20f),nightBlend);
        Color horizon=Color.Lerp(new Color(.66f,.73f,.80f),new Color(.06f,.08f,.14f),nightBlend);
        horizon=Color.Lerp(horizon,new Color(.73f,.45f,.35f),twilight*(1-drive)*.55f);
        RenderSettings.fogColor=Color.Lerp(horizon,Color.Lerp(new Color(.45f,.51f,.58f),new Color(.045f,.055f,.075f),nightBlend),drive);
        float above=AboveClouds,inside=player?PeakFlightAltitude.InsideCloudBlend(player.transform.position.y):0;
        RenderSettings.fogDensity=(Mathf.Lerp(cinematic?.00013f:.00021f,cinematic?.000105f:.00018f,nightBlend)+drive*.00068f)*(1-above*.58f)+inside*cloud*.00135f;
        if(customSky)
        {
            sky.SetFloat("_Night",nightBlend);sky.SetFloat("_CloudAmount",cloud);sky.SetFloat("_Drive",drive);sky.SetVector("_SunDirection",sunDirection);
            sky.SetVector("_MoonDirection",moonDirection);sky.SetFloat("_Twilight",twilight);sky.SetFloat("_HighAltitude",above);sky.SetFloat("_Flash",flash);
        }
        else{sky.SetFloat("_Exposure",Mathf.Lerp(1.25f,.32f,nightBlend)*(1-drive*.35f));sky.SetColor("_SkyTint",Color.Lerp(new Color(.50f,.52f,.56f),new Color(.11f,.15f,.22f),nightBlend));}
        if(grade){grade.postExposure.value=Mathf.Lerp(Mathf.Lerp(.38f,.20f,drive),.33f,nightBlend);grade.saturation.value=Mathf.Lerp(8,-11,drive);grade.temperature.value=Mathf.Lerp(Mathf.Lerp(6,-11,drive),-5,nightBlend);}
    }
#if PEAK_AUTOTEST
    // Set game-clock samples only; all lighting and shader state is exercised
    // via the same production climate path as the running cycle.
    public void TestTimeHour(float hour){CurrentTimeMode=TimeMode.Automatic;clockHour=Mathf.Repeat(hour,24);nextClimate=0;ApplyClimate(true);}
#endif
    void Update()
    {
        if(!player||Time.deltaTime<=0)return;
        var p=player.transform.position;UpdateClock();
        flash=Mathf.MoveTowards(flash,0,Time.deltaTime*3);
        if(CurrentWeather==Weather.Storm&&Time.time>=nextFlash){nextFlash=Time.time+24+Mathf.Repeat(++flashSerial*11.7f,20);flash=.42f;}else if(CurrentWeather!=Weather.Storm){nextFlash=Time.time+20;flash=0;}
        if(Time.time>=nextClimate){nextClimate=Time.time+.11f;ApplyClimate();}
        if(weatherVisuals){float precipitation=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(600,900,p.y));weatherVisuals.Tick(player.View.transform.position,player.Velocity,rain*precipitation,snow*precipitation,quality,cloud,drive,nightBlend);}
        if(glow.enabled)glow.transform.position=Vector3.Lerp(p+Vector3.up*1.4f,player.View.transform.position,.5f)+Vector3.up*1.3f; // on the side the player sees
        // From above the roofs shadows must reach far; in a street they must be sharp.
        float high=Mathf.Clamp01((p.y-20)/220);QualitySettings.shadowDistance=quality==0?0:quality==1?Mathf.Lerp(50,170,high):Mathf.Lerp(130,520,high);
        // Taken above the roofs: down in the street one bright billboard would colour every window in the city.
        if(probe.enabled&&(probeRender<0||probe.IsFinishedRendering(probeRender))&&(Time.time>=nextProbe||(probe.transform.position-p).sqrMagnitude>600*600)){nextProbe=Time.time+(quality==2?5:9);probe.transform.position=new Vector3(p.x,Mathf.Max(p.y+40,160),p.z);probeRender=probe.RenderProbe();}
        if(!Night||Time.time<nextLamps)return;nextLamps=Time.time+.4f;
        // Every lamp head glows; a few real lights follow the hero between the nearest ones.
        nearby.Clear();foreach(var s in city.LampSpots)if((s-p).sqrMagnitude<65*65)nearby.Add(s);
        nearby.Sort((a,b)=>(a-p).sqrMagnitude.CompareTo((b-p).sqrMagnitude));
        int lampLimit=StreetLampBudget;
        for(int i=0;i<lamps.Length;i++){lamps[i].enabled=i<nearby.Count&&i<lampLimit;if(lamps[i].enabled)lamps[i].transform.position=nearby[i];}
    }
    void OnDestroy()
    {
        if(sky)Destroy(sky);if(sun)Destroy(sun.gameObject);if(probe)Destroy(probe.gameObject);if(glow)Destroy(glow.gameObject);
        Shader.SetGlobalFloat("_CityWet",0);Shader.SetGlobalFloat("_CityRain",0);Shader.SetGlobalFloat("_CitySnow",0);
    }
}
