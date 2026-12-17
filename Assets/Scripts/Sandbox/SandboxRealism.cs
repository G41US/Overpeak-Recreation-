using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

namespace OverPeak.Sandbox
{
    // Open-world city look: warm low sun, sky ambient, haze, live reflections, HDR grading and detailed facades.
    public sealed partial class SandboxGame
    {
        private ReflectionProbe cityProbe;
        private float nextProbeRefresh;
        private PostProcessLayer postLayer;
        private AmbientOcclusion postAO;
        private Bloom postBloom;
        private readonly Material[] facadeMats=new Material[3];
        private static readonly Color DaySun=new Color(1f,.86f,.68f),NightSun=new Color(.45f,.56f,.95f);
        private static readonly Color DayHaze=new Color(.71f,.74f,.77f),NightHaze=new Color(.05f,.07f,.12f),StormHaze=new Color(.40f,.43f,.48f);
        private const float DaySunIntensity=1.45f,NightSunIntensity=.28f,DayHazeDensity=.0028f,StormHazeDensity=.011f;

        private void SetupRealism()
        {
            var cam=cameraRig.GetComponent<Camera>();
            cam.allowHDR=true;cam.farClipPlane=620;
            if(citySun!=null)
            {
                citySun.transform.rotation=Quaternion.Euler(31,-38,0);
                citySun.shadowStrength=.85f;citySun.shadowBias=.04f;citySun.shadowNormalBias=.3f;
                RenderSettings.sun=citySun;
            }
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.fogDensity=DayHazeDensity;
            if(skyMaterial!=null)
            {
                skyMaterial.SetFloat("_SunSize",.035f);skyMaterial.SetFloat("_SunSizeConvergence",6f);
                skyMaterial.SetFloat("_AtmosphereThickness",.95f);skyMaterial.SetColor("_GroundColor",new Color(.40f,.38f,.35f));
            }
            QualitySettings.realtimeReflectionProbes=true;
            cityProbe=new GameObject("City reflections").AddComponent<ReflectionProbe>();
            cityProbe.mode=ReflectionProbeMode.Realtime;cityProbe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
            cityProbe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
            cityProbe.resolution=128;cityProbe.hdr=true;cityProbe.size=new Vector3(4000,1200,4000);
            cityProbe.farClipPlane=500;cityProbe.shadowDistance=0;cityProbe.clearFlags=ReflectionProbeClearFlags.Skybox;
            SetupPostProcessing(cam);
        }

        private void SetupPostProcessing(Camera cam)
        {
            var resources=Resources.Load<PostProcessResources>("PeakPostProcessResources");
            if(resources==null){Debug.LogWarning("Post-processing resources missing; grading disabled.");return;}
            var go=cam.gameObject;bool active=go.activeSelf;
            try
            {
                // In a player build the layer has no serialized resources, so hand them over before OnEnable runs.
                go.SetActive(false);
                postLayer=go.AddComponent<PostProcessLayer>();
                postLayer.Init(resources);
                postLayer.volumeTrigger=cam.transform;postLayer.volumeLayer=1;
                go.SetActive(active);

                var grade=ScriptableObject.CreateInstance<ColorGrading>();grade.enabled.Override(true);
                bool hdrGrading=SystemInfo.supports3DRenderTextures&&SystemInfo.supportsComputeShaders;
                grade.gradingMode.Override(hdrGrading?GradingMode.HighDefinitionRange:GradingMode.LowDefinitionRange);
                grade.tonemapper.Override(Tonemapper.ACES);
                grade.postExposure.Override(.45f);
                grade.temperature.Override(9f);grade.tint.Override(2f);
                grade.saturation.Override(14f);grade.contrast.Override(16f);
                // Cool shadows, warm highlights.
                grade.lift.Override(new Vector4(.97f,1f,1.05f,-.015f));
                grade.gain.Override(new Vector4(1.05f,1f,.93f,.02f));

                postBloom=ScriptableObject.CreateInstance<Bloom>();postBloom.enabled.Override(true);
                postBloom.intensity.Override(1.1f);postBloom.threshold.Override(1.35f);postBloom.softKnee.Override(.5f);
                postBloom.diffusion.Override(7f);postBloom.fastMode.Override(true);

                postAO=ScriptableObject.CreateInstance<AmbientOcclusion>();postAO.enabled.Override(true);
                postAO.mode.Override(AmbientOcclusionMode.ScalableAmbientObscurance);
                postAO.intensity.Override(.75f);postAO.radius.Override(.45f);postAO.quality.Override(AmbientOcclusionQuality.Medium);

                var vignette=ScriptableObject.CreateInstance<Vignette>();vignette.enabled.Override(true);
                vignette.intensity.Override(.24f);vignette.smoothness.Override(.42f);

                PostProcessManager.instance.QuickVolume(0,100,grade,postBloom,postAO,vignette);
            }
            catch(Exception ex)
            {
                Debug.LogWarning("Post-processing unavailable: "+ex);
                if(postLayer!=null)Destroy(postLayer);
                postLayer=null;postAO=null;postBloom=null;
                go.SetActive(active);
            }
        }

        private void ApplyRealismQuality(int level)
        {
            var cam=cameraRig!=null?cameraRig.GetComponent<Camera>():null;
            if(cam!=null)cam.allowHDR=level>0;
            QualitySettings.shadowCascades=level==2?2:1;
            if(postLayer!=null)
            {
                postLayer.enabled=level>0;
                // High keeps 4x MSAA; Medium uses cheap FXAA instead.
                postLayer.antialiasingMode=level==1?PostProcessLayer.Antialiasing.FastApproximateAntialiasing:PostProcessLayer.Antialiasing.None;
                postLayer.fastApproximateAntialiasing.fastMode=true;
            }
            if(postAO!=null)postAO.enabled.value=level==2;
            if(postBloom!=null)postBloom.fastMode.value=level<2;
            if(cityProbe!=null){cityProbe.enabled=level>0;cityProbe.resolution=level==2?256:128;nextProbeRefresh=0;}
        }

        private void ApplyRealismTime()
        {
            if(citySun!=null){citySun.intensity=night?NightSunIntensity:DaySunIntensity;citySun.color=night?NightSun:DaySun;}
            RenderSettings.ambientSkyColor=night?new Color(.10f,.13f,.24f):new Color(.50f,.60f,.76f);
            RenderSettings.ambientEquatorColor=night?new Color(.07f,.08f,.12f):new Color(.60f,.58f,.54f);
            RenderSettings.ambientGroundColor=night?new Color(.03f,.03f,.05f):new Color(.30f,.27f,.24f);
            RenderSettings.fogColor=night?NightHaze:DayHaze;
            if(skyMaterial!=null){skyMaterial.SetFloat("_Exposure",night?.20f:1.3f);skyMaterial.SetColor("_SkyTint",night?new Color(.11f,.15f,.28f):new Color(.50f,.52f,.56f));}
            nextProbeRefresh=0;
        }

        private void TickRealism()
        {
            if(cityProbe==null||!cityProbe.enabled||hero==null||Time.time<nextProbeRefresh)return;
            nextProbeRefresh=Time.time+3f;
            cityProbe.transform.position=hero.position+Vector3.up*25;
            cityProbe.RenderProbe();
        }

        // 0 glass offices, 1 brick apartments, 2 stone offices. One texture = 4x4 bays of 4 m x 3 m.
        private Material FacadeMaterial(int style)
        {
            if(facadeMats[style]!=null)return facadeMats[style];
            const int S=512;
            var px=new Color32[S*S];
            for(int y=0;y<S;y++)for(int x=0;x<S;x++)px[y*S+x]=FacadePixel(x,y,style);
            var tex=new Texture2D(S,S,TextureFormat.RGBA32,true);
            tex.SetPixels32(px);tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;tex.anisoLevel=4;tex.Apply(true,true);
            var m=Mat(Color.white);
            m.mainTexture=tex;m.mainTextureScale=new Vector2(.25f,.25f);
            m.SetFloat("_Metallic",style==0?.45f:style==2?.08f:0f);
            // Alpha carries smoothness: glass reflects the sky, walls stay matte.
            m.SetFloat("_GlossMapScale",1f);m.SetFloat("_SmoothnessTextureChannel",1f);m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            return facadeMats[style]=m;
        }

        private static float Hash01(int i,int j,int s)
        {
            unchecked
            {
                uint n=(uint)(i*73856093)^(uint)(j*19349663)^(uint)(s*83492791);
                n^=n>>13;n*=1274126177u;n^=n>>16;
                return (n&0xffff)/65535f;
            }
        }

        private static Color32 Px(float r,float g,float b,float a)=>new Color32((byte)(Mathf.Clamp01(r)*255),(byte)(Mathf.Clamp01(g)*255),(byte)(Mathf.Clamp01(b)*255),(byte)(Mathf.Clamp01(a)*255));

        private static Color32 Glass(float by,float top,int i,int j,int s,float blind)
        {
            float v=Hash01(i,j,s+7),t=Mathf.Clamp01(by/top),k=.8f+.4f*v;
            float r=Mathf.Lerp(.05f,.18f,t)*k,g=Mathf.Lerp(.08f,.26f,t)*k,b=Mathf.Lerp(.11f,.33f,t)*k;
            if(by>top-blind){r=Mathf.Lerp(r,.52f,.55f);g=Mathf.Lerp(g,.49f,.55f);b=Mathf.Lerp(b,.44f,.55f);}
            return Px(r,g,b,.93f);
        }

        private static Color32 FacadePixel(int x,int y,int s)
        {
            const int B=128;
            int i=x/B,j=y/B;float bx=(x%B+.5f)/B*4,by=(y%B+.5f)/B*3;
            float n=Hash01(x,y,s+3)*.06f;
            float blind=Hash01(i,j,s+13)>.45f?Hash01(i,j,s+11)*.9f:0;
            if(s==0)
            {
                if(bx<.05f||bx>3.95f||Mathf.Abs(bx-2)<.04f)return Px(.58f,.61f,.64f,.55f);
                if(by<.5f)return Px(.11f+n,.13f+n,.16f+n,.7f);
                if(by<.58f)return Px(.30f,.32f,.34f,.4f);
                return Glass(by-.58f,2.42f,i,j,s,blind*.6f);
            }
            if(s==1)
            {
                if(bx>1f&&bx<3f&&by>.9f&&by<2.55f)
                {
                    if(bx<1.07f||bx>2.93f||by<.97f||by>2.48f||Mathf.Abs(bx-2)<.035f)return Px(.86f,.85f,.81f,.35f);
                    return Glass(by-.97f,1.51f,i,j,s,blind);
                }
                if(bx>.9f&&bx<3.1f&&by>.78f&&by<=.9f)return Px(.72f+n,.70f+n,.66f+n,.2f);
                if(bx>.95f&&bx<3.05f&&by>=2.55f&&by<2.7f)return Px(.70f+n,.68f+n,.63f+n,.2f);
                int row=(int)(by/.075f);float off=row%2==1?.115f:0;int col=(int)((bx+off)/.23f);
                if(by%.075f<.012f||(bx+off)%.23f<.012f)return Px(.60f,.58f,.54f,.05f);
                float v=Hash01(col+i*40,row+j*60,s+5);
                return Px(.46f+v*.12f+n,.24f+v*.06f+n,.17f+v*.04f+n,.08f);
            }
            if(by>1f&&by<2.5f)
            {
                if(bx%1f<.06f)return Px(.22f,.24f,.26f,.5f);
                return Glass(by-1f,1.5f,i,j,s,blind*.7f);
            }
            if(Mathf.Abs(by-2.75f)<.015f||Mathf.Abs(by-.3f)<.015f)return Px(.52f,.50f,.46f,.1f);
            return Px(.70f+n,.68f+n,.63f+n,.12f);
        }
    }
}
