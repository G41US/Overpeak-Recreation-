using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

// Sun, sky, haze, reflections and colour grading, by day and by night.
public sealed class CityLook : MonoBehaviour
{
    PeakPlayer player; OverPeak.World.CityStreamer city; Light sun,glow; Material sky; ReflectionProbe probe; PostProcessLayer layer; AmbientOcclusion occlusion; Bloom bloom; ColorGrading grade;
    readonly Light[] lamps=new Light[6]; readonly List<Vector3> nearby=new List<Vector3>(); float nextProbe,nextLamps; int quality=2;
    public bool Night { get; private set; }

    public void Begin(PeakPlayer p,OverPeak.World.CityStreamer c)
    {
        player=p;city=c;var cam=p.View;cam.allowHDR=true;cam.clearFlags=CameraClearFlags.Skybox;
        sun=new GameObject("Sun").AddComponent<Light>();sun.type=LightType.Directional;sun.transform.rotation=Quaternion.Euler(33,-38,0);sun.shadowStrength=.85f;sun.shadowBias=.04f;sun.shadowNormalBias=.3f;RenderSettings.sun=sun;
        sky=new Material(Shader.Find("Skybox/Procedural"));sky.SetFloat("_SunSize",.035f);sky.SetFloat("_SunSizeConvergence",6);sky.SetFloat("_AtmosphereThickness",.95f);sky.SetColor("_GroundColor",new Color(.52f,.56f,.60f));RenderSettings.skybox=sky;
        RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;
        QualitySettings.realtimeReflectionProbes=true;
        probe=new GameObject("City reflections").AddComponent<ReflectionProbe>();probe.mode=ReflectionProbeMode.Realtime;probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.hdr=true;probe.size=new Vector3(9000,3000,9000);probe.farClipPlane=600;probe.shadowDistance=0;probe.clearFlags=ReflectionProbeClearFlags.Skybox;
        for(int i=0;i<lamps.Length;i++){var l=lamps[i]=new GameObject("Street light").AddComponent<Light>();l.transform.SetParent(transform);l.type=LightType.Point;l.range=17;l.intensity=3;l.color=new Color(1,.78f,.52f);l.renderMode=LightRenderMode.ForcePixel;l.enabled=false;}
        glow=new GameObject("Hero light").AddComponent<Light>();glow.transform.SetParent(p.transform,false);glow.type=LightType.Point;glow.range=8;glow.intensity=1.5f;glow.color=new Color(.78f,.86f,1);glow.renderMode=LightRenderMode.ForcePixel;
        Grade(cam);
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
        quality=q;
        QualitySettings.shadows=q==0?ShadowQuality.Disable:q==1?ShadowQuality.HardOnly:ShadowQuality.All;QualitySettings.shadowResolution=q==2?ShadowResolution.VeryHigh:ShadowResolution.Medium;QualitySettings.shadowCascades=q==2?4:2;
        QualitySettings.antiAliasing=q==2?4:0;QualitySettings.pixelLightCount=q==2?6:q==1?3:1;QualitySettings.vSyncCount=0;Application.targetFrameRate=q==2?60:30;
        sun.shadows=q==0?LightShadows.None:q==1?LightShadows.Hard:LightShadows.Soft;player.View.allowHDR=q>0;
        if(layer){layer.enabled=q>0;layer.antialiasingMode=q==1?PostProcessLayer.Antialiasing.FastApproximateAntialiasing:PostProcessLayer.Antialiasing.None;layer.fastApproximateAntialiasing.fastMode=true;occlusion.enabled.value=q==2;bloom.fastMode.value=q<2;}
        probe.enabled=q>0;probe.resolution=q==2?256:128;nextProbe=0;
    }
    public void SetNight(bool night)
    {
        Night=night;Shader.SetGlobalFloat("_CityNight",night?1:0);
        glow.enabled=night;sun.intensity=night?.7f:1.5f;sun.color=night?new Color(.55f,.65f,1):new Color(1,.88f,.72f);
        RenderSettings.ambientSkyColor=night?new Color(.34f,.41f,.62f):new Color(.66f,.77f,.94f);RenderSettings.ambientEquatorColor=night?new Color(.29f,.31f,.42f):new Color(.80f,.79f,.77f);RenderSettings.ambientGroundColor=night?new Color(.16f,.15f,.18f):new Color(.46f,.42f,.38f);
        RenderSettings.fogColor=night?new Color(.07f,.09f,.16f):new Color(.66f,.73f,.80f);RenderSettings.fogDensity=night?.00018f:.00021f;
        sky.SetFloat("_Exposure",night?.32f:1.25f);sky.SetColor("_SkyTint",night?new Color(.11f,.15f,.28f):new Color(.50f,.52f,.56f));nextProbe=nextLamps=0;
        if(!night)foreach(var l in lamps)l.enabled=false;
    }
    void Update()
    {
        if(!player||Time.deltaTime<=0)return;
        var p=player.transform.position;
        if(Night)glow.transform.position=Vector3.Lerp(p+Vector3.up*1.4f,player.View.transform.position,.5f)+Vector3.up*1.3f; // on the side the player sees
        // From above the roofs shadows must reach far; in a street they must be sharp.
        float high=Mathf.Clamp01((p.y-20)/220);QualitySettings.shadowDistance=quality==0?0:quality==1?Mathf.Lerp(50,170,high):Mathf.Lerp(130,520,high);
        // Taken above the roofs: down in the street one bright billboard would colour every window in the city.
        if(probe.enabled&&(Time.time>=nextProbe||(probe.transform.position-p).sqrMagnitude>600*600)){nextProbe=Time.time+3;probe.transform.position=new Vector3(p.x,Mathf.Max(p.y+40,160),p.z);probe.RenderProbe();}
        if(!Night||Time.time<nextLamps)return;nextLamps=Time.time+.4f;
        // Every lamp head glows; a few real lights follow the hero between the nearest ones.
        nearby.Clear();foreach(var s in city.LampSpots)if((s-p).sqrMagnitude<65*65)nearby.Add(s);
        nearby.Sort((a,b)=>(a-p).sqrMagnitude.CompareTo((b-p).sqrMagnitude));
        for(int i=0;i<lamps.Length;i++){lamps[i].enabled=i<nearby.Count;if(i<nearby.Count)lamps[i].transform.position=nearby[i];}
    }
}
