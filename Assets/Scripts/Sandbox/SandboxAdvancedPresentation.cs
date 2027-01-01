using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;

namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private Material roofMaterial,checkpointMaterial;
        private RectTransform gameMenu;
        private Material skyMaterial;
        private int visualQuality=1;
        private readonly List<StreetCar> streetCars=new List<StreetCar>();
        private readonly List<(Vector3 a,Vector3 b,float width)> driveSegments=new List<(Vector3,Vector3,float)>();
        private class StreetCar {public Transform obj;public int segment;public float t,speed;public float frozenUntil,disabledUntil,damage;}
        private Material RealSurface(string name,Color tint)
        {
            var color=Resources.Load<Texture2D>("Environment/Surfaces/"+name+"Color");
            if(color==null)return Surface(tint,false);
            var m=Mat(tint);m.mainTexture=color;
            var normal=Resources.Load<Texture2D>("Environment/Surfaces/"+name+"Normal");
            if(normal!=null&&m.HasProperty("_BumpMap")){m.SetTexture("_BumpMap",normal);m.EnableKeyword("_NORMALMAP");}
            if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",.12f);
            return m;
        }
        private Material RoofMaterial(){if(roofMaterial==null)roofMaterial=RealSurface("Concrete",new Color(.68f,.69f,.67f));return roofMaterial;}
        private Material ChooseFacade(Material fallback,Vector3 pos)
        {
            float t=Mathf.PerlinNoise(pos.x*.018f+12,pos.z*.018f+17);
            if(t<.38f)return FacadeMaterial(1);
            if(t>.62f)return FacadeMaterial(0);
            return fallback;
        }
        private Material CheckpointMaterial()
        {
            if(checkpointMaterial==null){var shader=Shader.Find("Sprites/Default");checkpointMaterial=new Material(shader);checkpointMaterial.color=new Color(.25f,.95f,1,.9f);}
            return checkpointMaterial;
        }
        private void SetupAdvancedPresentation()
        {
            visualQuality=Mathf.Clamp(PlayerPrefs.GetInt("PeakQualityV9",2),0,2);
            var sky=Shader.Find("Skybox/Procedural");
            if(sky!=null){skyMaterial=new Material(sky);skyMaterial.SetFloat("_AtmosphereThickness",1.1f);skyMaterial.SetColor("_SkyTint",new Color(.55f,.56f,.58f));skyMaterial.SetColor("_GroundColor",new Color(.37f,.39f,.41f));RenderSettings.skybox=skyMaterial;cameraRig.GetComponent<Camera>().clearFlags=CameraClearFlags.Skybox;}
            SetupRealism();
            ApplyQuality(visualQuality);ApplyTime();
            if(hasRealMap)
            {
                try{BuildStreetTraffic();BatchStreetDetails();}catch(Exception ex){Debug.LogWarning("Optional street details: "+ex);}
            }
        }
        private void ApplyQuality(int level)
        {
            visualQuality=level;PlayerPrefs.SetInt("PeakQualityV9",level);
            QualitySettings.shadowDistance=level==0?18:level==1?50:110;
            QualitySettings.shadows=level==0?ShadowQuality.Disable:level==1?ShadowQuality.HardOnly:ShadowQuality.All;
            QualitySettings.shadowResolution=level==2?ShadowResolution.High:ShadowResolution.Medium;
            QualitySettings.antiAliasing=level==2?4:0;
            Application.targetFrameRate=level==2?60:30;
            if(citySun!=null)citySun.shadows=level==0?LightShadows.None:level==1?LightShadows.Hard:LightShadows.Soft;
            ApplyRealismQuality(level);
        }
        private void CloseGameMenu()
        {
            if(gameMenu!=null){Destroy(gameMenu.gameObject);gameMenu=null;}
            updateMenuOpen=false;paused=false;ResetTouch();ascend=descend=sprint=false;touchLook=Vector2.zero;
        }
        private void OpenPauseMenu()
        {
            if(gameMenu!=null){CloseGameMenu();return;}
            paused=true;ResetTouch();ascend=descend=sprint=false;
            MakeMenu("PAUSED");
            MenuChoice("RESUME",132,CloseGameMenu);
            MenuChoice("SETTINGS",56,OpenSettingsMenu);
            MenuChoice("CHANGE HERO",-20,()=>{Destroy(gameMenu.gameObject);gameMenu=null;OpenSuitMenu();});
            MenuChoice("SAVE & RESUME",-96,()=>{Save();CloseGameMenu();});
            MenuChoice("DAY / NIGHT",-162,()=>ToggleTime());
        }
        private void OpenSettingsMenu()
        {
            if(gameMenu!=null){Destroy(gameMenu.gameObject);gameMenu=null;}
            updateMenuOpen=false;paused=true;ResetTouch();ascend=descend=sprint=false;
            MakeMenu("SETTINGS");
            MenuChoice("GRAPHICS: "+new[]{"LOW","MEDIUM","HIGH"}[visualQuality],132,()=>{ApplyQuality((visualQuality+1)%3);OpenSettingsMenu();});
            MenuChoice("CHECK FOR UPDATES",56,OpenUpdateMenu);
            MenuChoice("BACK",-20,()=>{Destroy(gameMenu.gameObject);gameMenu=null;OpenPauseMenu();});
        }
        private void OpenSuitMenu()
        {
            if(gameMenu!=null){Destroy(gameMenu.gameObject);gameMenu=null;}
            paused=true;ResetTouch();ascend=descend=sprint=false;
            MakeMenu("CHOOSE YOUR HERO");
            var names=new[]{"PEAK • CLASSIC","NIGHT GUARD","CRIMSON FORCE","EMERALD WARDEN"};
            for(int i=0;i<4;i++){int index=i;MenuChoice(names[i]+(costume==i?"  •":""),132-i*65,()=>{costume=index;ApplyCostume();Save();CloseGameMenu();});}
            MenuChoice("BACK",-144,CloseGameMenu);
        }
        private void MakeMenu(string heading)
        {
            gameMenu=Panel("Game menu",Vector2.one*.5f,new Vector2(440,540),Vector2.zero,new Color(.035f,.07f,.12f,.98f));
            var title=Panel("Heading",Vector2.one*.5f,new Vector2(400,50),Vector2.zero,Color.clear);
            title.SetParent(gameMenu,false);title.anchorMin=title.anchorMax=Vector2.one*.5f;title.anchoredPosition=new Vector2(0,246);Label(title,heading,28);
        }
        private void MenuChoice(string title,float y,Action click)
        {
            var p=Panel(title,Vector2.one*.5f,new Vector2(350,53),Vector2.zero,new Color(.12f,.22f,.32f));
            p.SetParent(gameMenu,false);p.anchorMin=p.anchorMax=Vector2.one*.5f;p.anchoredPosition=new Vector2(0,y);p.gameObject.AddComponent<Button>().onClick.AddListener(()=>click());Label(p,title,21);
        }
        private void BuildStreetTraffic()
        {
            if(driveSegments.Count==0)return;
            var prefabs=Resources.LoadAll<GameObject>("Environment/Vehicles").Where(p=>p.name.StartsWith("HD")).ToArray();
            if(prefabs.Length==0)prefabs=Resources.LoadAll<GameObject>("Environment/Vehicles");
            if(prefabs.Length==0){Debug.LogWarning("No downloaded vehicle prefabs; street traffic omitted.");return;}
            for(int i=0;i<Mathf.Min(city!=null?32:24,driveSegments.Count);i++)
            {
                int index=(i*37)%driveSegments.Count;
                var root=new GameObject("Street vehicle "+i).transform;
                var obj=Instantiate(prefabs[i%prefabs.Length],root,false);
                var renderers=obj.GetComponentsInChildren<Renderer>();if(renderers.Length==0){Destroy(root.gameObject);continue;}
                Bounds b=renderers[0].bounds;foreach(var rr in renderers)b.Encapsulate(rr.bounds);
                float length=Mathf.Max(b.size.x,b.size.z);if(length<.01f){Destroy(root.gameObject);continue;}
                obj.transform.localScale*=4.1f/length;obj.transform.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z)*(4.1f/length);
                foreach(var c in obj.GetComponentsInChildren<Collider>(true))c.enabled=false;
                streetCars.Add(new StreetCar{obj=root,segment=index,t=(i%5)*.18f,speed=5+i%3});
            }
        }
        private void UpdateStreetTraffic()
        {
            foreach(var car in streetCars)
            {
                if(car.obj==null||car.obj==heldVehicle||car.obj==thrownVehicle||car==drivenCar||car.segment<0||Time.time<car.frozenUntil||Time.time<car.disabledUntil)continue;
                var s=driveSegments[car.segment];float length=Vector3.Distance(s.a,s.b);
                float speedFactor=SignalSpeedFactor(car);
                foreach(var ahead in streetCars){if(ahead==car||ahead.segment!=car.segment||ahead.obj==heldVehicle||ahead.obj==thrownVehicle||ahead==drivenCar)continue;float gap=(ahead.t-car.t)*Mathf.Sign(car.speed)*length;if(gap>0&&gap<9)speedFactor=Mathf.Min(speedFactor,Mathf.Clamp01((gap-4)/5));}
                car.t+=Time.deltaTime*car.speed*speedFactor/Mathf.Max(1,length);
                if(car.t>1)
                {
                    int next=-1;float best=-2;var direction=(s.b-s.a).normalized;
                    for(int i=0;i<driveSegments.Count;i++)
                    {
                        if(i==car.segment)continue;
                        var candidate=driveSegments[i];
                        if((candidate.a-s.b).sqrMagnitude>4)continue;
                        float alignment=Vector3.Dot(direction,(candidate.b-candidate.a).normalized);
                        if(alignment>best){best=alignment;next=i;}
                    }
                    if(next<0){car.t=1;car.speed=-Mathf.Abs(car.speed);}
                    else{car.segment=next;car.t=0;s=driveSegments[next];}
                }
                if(car.t<0){car.t=0;car.speed=Mathf.Abs(car.speed);}
                var d=(s.b-s.a).normalized;car.obj.position=Vector3.Lerp(s.a,s.b,car.t)+Vector3.Cross(Vector3.up,d)*s.width*.24f+Vector3.up*.07f;
                car.obj.rotation=Quaternion.LookRotation(car.speed>=0?d:-d);
                bool visible=(hero.position-car.obj.position).sqrMagnitude<180*180;
                if(car.obj.gameObject.activeSelf!=visible)car.obj.gameObject.SetActive(visible);
            }
        }
        private void BatchStreetDetails()
        {
            if(mapBuildRoot==null)return;
            var groups=new Dictionary<(int,int,Material),List<MeshRenderer>>();
            foreach(var rr in mapBuildRoot.GetComponentsInChildren<MeshRenderer>())
            {
                if(rr.name!="Sidewalk"&&rr.name!="Road marking"&&rr.name!="Mapped street")continue;
                var filter=rr.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null||!filter.sharedMesh.isReadable)continue;
                var p=rr.transform.position;var key=(Mathf.FloorToInt(p.x/70),Mathf.FloorToInt(p.z/70),rr.sharedMaterial);
                if(!groups.TryGetValue(key,out var group)){group=new List<MeshRenderer>();groups[key]=group;}group.Add(rr);
            }
            foreach(var pair in groups)
            {
                var combined=new GameObject("Street tile",typeof(MeshFilter),typeof(MeshRenderer));combined.transform.SetParent(mapBuildRoot,false);
                var list=new List<CombineInstance>();foreach(var rr in pair.Value)list.Add(new CombineInstance{mesh=rr.GetComponent<MeshFilter>().sharedMesh,transform=combined.transform.worldToLocalMatrix*rr.transform.localToWorldMatrix});
                var mesh=new Mesh{indexFormat=IndexFormat.UInt32};mesh.CombineMeshes(list.ToArray(),true,true);PlanarStreetUVs(mesh,combined.transform);combined.GetComponent<MeshFilter>().sharedMesh=mesh;var renderer=combined.GetComponent<MeshRenderer>();renderer.sharedMaterial=pair.Key.Item3;renderer.shadowCastingMode=ShadowCastingMode.Off;
                foreach(var rr in pair.Value){rr.gameObject.SetActive(false);Destroy(rr.gameObject);}
            }
        }
    }
}
