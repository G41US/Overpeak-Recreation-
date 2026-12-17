using System;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private Sprite roundSprite;
        private Material sidewalkMat, stripeMat, poleMat, foliageMat, barkDetailMat;
        private RectTransform radar, radarHero, healthFill, rescueRadar;
        private readonly List<RectTransform> radarDots=new List<RectTransform>();
        private float nextRadar;
        private readonly Queue<GameObject> impactPool=new Queue<GameObject>();
        private readonly List<(GameObject obj,float end)> impacts=new List<(GameObject,float)>();
        private Material impactMaterial;
        private Sprite RoundSprite()
        {
            if(roundSprite!=null)return roundSprite;
            var tex=new Texture2D(96,96,TextureFormat.RGBA32,false);
            for(int y=0;y<96;y++)for(int x=0;x<96;x++){float d=Vector2.Distance(new Vector2(x,y),new Vector2(47.5f,47.5f))/47f;tex.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01((1-d)*20)));}
            tex.Apply();roundSprite=Sprite.Create(tex,new Rect(0,0,96,96),new Vector2(.5f,.5f));return roundSprite;
        }
        private Material Surface(Color tint,bool facade)
        {
            var mat=Mat(tint);var tex=new Texture2D(128,128,TextureFormat.RGBA32,true);var rng=new System.Random(facade?41:73);
            for(int y=0;y<128;y++)for(int x=0;x<128;x++)
            {
                float grain=(float)rng.NextDouble()*.10f;Color c=new Color(.75f+grain,.75f+grain,.75f+grain);
                if(facade)
                {
                    bool window=x>16&&x<112&&y>25&&y<105;
                    c=window?Color.Lerp(new Color(.12f,.23f,.34f),new Color(.42f,.58f,.69f),y/128f):new Color(.76f+grain,.77f+grain,.78f+grain);
                    if(window&&(Mathf.Abs(x-64)<2||Mathf.Abs(y-64)<2))c=new Color(.38f,.43f,.48f);
                    if(y<6)c*=.65f;
                }
                tex.SetPixel(x,y,c);
            }
            tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;tex.Apply(true);mat.mainTexture=tex;return mat;
        }
        private void AddFacadeVariation(Renderer renderer,Vector3 point)
        {
            var block=new MaterialPropertyBlock();float t=Mathf.PerlinNoise(point.x*.06f,point.z*.06f);
            Color c=Color.Lerp(new Color(.67f,.70f,.75f),new Color(.96f,.87f,.72f),t);
            block.SetColor("_Color",c);block.SetColor("_BaseColor",c);renderer.SetPropertyBlock(block,0);
        }
        private void AddStreetDetails(Transform root,Vector3 a,Vector3 b,float width,int index)
        {
            if(width<5)return;
            if(sidewalkMat==null){sidewalkMat=RealSurface("Concrete",new Color(.66f,.67f,.67f));stripeMat=Mat(new Color(.9f,.88f,.75f));poleMat=Mat(new Color(.22f,.25f,.27f));foliageMat=Mat(new Color(.22f,.44f,.21f));barkDetailMat=Mat(new Color(.36f,.25f,.15f));}
            var d=b-a;float len=d.magnitude;if(len<2)return;if(width>=6&&len>=14)driveSegments.Add((a,b,width));var side=Vector3.Cross(Vector3.up,d.normalized);
            foreach(int sign in new[]{-1,1})
            {
                var p=(a+b)/2+side*(width*.5f+.7f)*sign+Vector3.up*.08f;
                var o=Shape("Sidewalk",PrimitiveType.Cube,p,new Vector3(1.4f,.15f,len+.28f),sidewalkMat,root,false);o.transform.rotation=Quaternion.LookRotation(d);
            }
            if(len>5){var p=(a+b)/2+Vector3.up*.06f;var mark=Shape("Road marking",PrimitiveType.Cube,p,new Vector3(.12f,.025f,Mathf.Min(3,len*.5f)),stripeMat,root,false);mark.transform.rotation=Quaternion.LookRotation(d);}
            if(index%9==0&&len>5)
            {
                var p=(a+b)/2+side*(width*.5f+.65f);
                Shape("Lamp pole",PrimitiveType.Cylinder,p+Vector3.up*2.6f,new Vector3(.12f,2.5f,.12f),poleMat,root,false);
                Shape("Lamp head",PrimitiveType.Cube,p+Vector3.up*5.1f,new Vector3(.65f,.16f,.35f),stripeMat,root,false);
                var tree=p+d.normalized*3;Shape("Street tree trunk",PrimitiveType.Cylinder,tree+Vector3.up*1.2f,new Vector3(.28f,1.2f,.28f),barkDetailMat,root,false);
                for(int j=0;j<5;j++){float foliageAngle=j*2.39996f;var offset=new Vector3(Mathf.Cos(foliageAngle)*.55f,j*.12f,Mathf.Sin(foliageAngle)*.55f);Shape("Street tree foliage",PrimitiveType.Sphere,tree+Vector3.up*2.65f+offset,new Vector3(1.35f,1.55f,1.35f),foliageMat,root,false);}
                var bench=tree+d.normalized*1.8f;Shape("Bench seat",PrimitiveType.Cube,bench+Vector3.up*.43f,new Vector3(1.5f,.12f,.44f),barkDetailMat,root,false);Shape("Bench back",PrimitiveType.Cube,bench+Vector3.up*.75f+side*.2f,new Vector3(1.5f,.48f,.10f),barkDetailMat,root,false);
            }
        }
        private void PrepareVisualPolish()
        {
            QualitySettings.shadowDistance=45;QualitySettings.shadows=ShadowQuality.HardOnly;QualitySettings.shadowResolution=ShadowResolution.Medium;
            if(citySun!=null){citySun.shadows=LightShadows.Soft;citySun.shadowStrength=.8f;citySun.color=new Color(1,.93f,.84f);}
            SetupAdvancedPresentation();
            radar=Panel("Radar",new Vector2(0,1),new Vector2(148,148),new Vector2(93,-146),new Color(.05f,.10f,.16f,.8f));radar.GetComponent<Image>().sprite=RoundSprite();radar.GetComponent<Image>().raycastTarget=false;
            radarHero=Panel("Player marker",Vector2.zero,new Vector2(11,11),Vector2.zero,Color.cyan);radarHero.SetParent(radar,false);radarHero.anchorMin=radarHero.anchorMax=Vector2.one*.5f;radarHero.anchoredPosition=Vector2.zero;radarHero.GetComponent<Image>().sprite=RoundSprite();radarHero.GetComponent<Image>().raycastTarget=false;
            rescueRadar=Panel("Rescue direction",Vector2.zero,new Vector2(13,13),Vector2.zero,new Color(1,.65f,.1f));rescueRadar.SetParent(radar,false);rescueRadar.anchorMin=rescueRadar.anchorMax=Vector2.one*.5f;rescueRadar.GetComponent<Image>().sprite=RoundSprite();rescueRadar.GetComponent<Image>().raycastTarget=false;
            for(int i=0;i<12;i++){var dot=Panel("Hostile marker",Vector2.zero,new Vector2(8,8),Vector2.zero,new Color(1,.25f,.23f));dot.SetParent(radar,false);dot.anchorMin=dot.anchorMax=Vector2.one*.5f;dot.GetComponent<Image>().sprite=RoundSprite();dot.GetComponent<Image>().raycastTarget=false;radarDots.Add(dot);}
            var bar=Panel("Health track",new Vector2(.5f,1),new Vector2(260,9),new Vector2(0,-69),new Color(.07f,.12f,.15f,.9f));bar.GetComponent<Image>().raycastTarget=false;
            healthFill=Panel("Health fill",Vector2.zero,new Vector2(260,9),Vector2.zero,new Color(.22f,.92f,.63f));healthFill.SetParent(bar,false);healthFill.anchorMin=healthFill.anchorMax=new Vector2(0,.5f);healthFill.pivot=new Vector2(0,.5f);healthFill.anchoredPosition=Vector2.zero;healthFill.GetComponent<Image>().raycastTarget=false;
            impactMaterial=CheckpointMaterial();
            for(int i=0;i<12;i++)
            {
                var o=new GameObject("Pooled impact sparks");
                var ps=o.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main=ps.main;main.loop=false;main.playOnAwake=false;main.duration=.5f;main.startLifetime=.22f;main.startSpeed=new ParticleSystem.MinMaxCurve(1,4);main.startSize=new ParticleSystem.MinMaxCurve(.06f,.15f);main.startColor=new ParticleSystem.MinMaxGradient(new Color(.25f,.85f,1),new Color(1,.85f,.35f));main.maxParticles=32;
                var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=.1f;
                var renderer=o.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=impactMaterial;
                o.SetActive(false);impactPool.Enqueue(o);
            }
        }
        private void ImpactFlash(Vector3 p,bool beam)
        {
            if(impactPool.Count==0)return;var obj=impactPool.Dequeue();obj.transform.position=p;obj.transform.localScale=Vector3.one;obj.SetActive(true);var ps=obj.GetComponent<ParticleSystem>();ps.Play();ps.Emit(beam?24:12);impacts.Add((obj,Time.time+.32f));
        }
        private void TickVisualPolish()
        {
            for(int i=impacts.Count-1;i>=0;i--){var item=impacts[i];if(Time.time>=item.end){item.obj.SetActive(false);impactPool.Enqueue(item.obj);impacts.RemoveAt(i);}}
            if(!paused)UpdateStreetTraffic();
            TickWeatherVisuals();
            TickRealism();
            if(Time.time<nextRadar)return;nextRadar=Time.time+.15f;
            if(rescueRadar!=null){rescueRadar.gameObject.SetActive(rescueVictim!=null);if(rescueVictim!=null){var p=Quaternion.Euler(0,-yaw,0)*((carryingVictim?safePoint:rescuePoint)-hero.position);rescueRadar.anchoredPosition=Vector2.ClampMagnitude(new Vector2(p.x,p.z)*.85f,60);rescueRadar.GetComponent<Image>().color=carryingVictim?Color.green:new Color(1,.65f,.1f);}}
            if(healthFill!=null)healthFill.sizeDelta=new Vector2(260*Mathf.Clamp01(health/maxHealth),9);
            for(int i=0;i<radarDots.Count;i++)
            {
                bool visible=i<enemies.Count&&enemies[i].obj!=null;radarDots[i].gameObject.SetActive(visible);if(!visible)continue;
                var p=Quaternion.Euler(0,-yaw,0)*(enemies[i].obj.transform.position-hero.position);
                radarDots[i].anchoredPosition=Vector2.ClampMagnitude(new Vector2(p.x,p.z)*1.2f,65);
            }
        }
    }
}
