using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using OverPeak.World;

namespace OverPeak.Sandbox
{
    // Connects the streamed New York (Scripts/World) to traffic, people, missions, map, light and camera.
    public sealed partial class SandboxGame
    {
        private const float CityCeiling=900;
        private CityStreamer city;
        private readonly Dictionary<Vector2Int,CityRoad[]> cityRoads=new Dictionary<Vector2Int,CityRoad[]>();
        private bool cityRoadsChanged;
        private Vector4 cityMapArea; // minX, minZ, maxX, maxZ
        private Text streetLabel;
        private float nextStreetLabel,nextActorCheck,mapZoom=6;
        private Vector3 cityVelocity,lastCityHero;

        private IEnumerator BuildNewYorkSteps()
        {
            var packFile=Resources.Load<TextAsset>("NYC/city");
            if(packFile==null)yield break;
            Stage("Opening New York...");yield return null;
            var pack=CityPack.Load(packFile.bytes,Resources.Load<TextAsset>("NYC/names").text);
            Resources.UnloadAsset(packFile);
            var area=Resources.Load<TextAsset>("NYC/map").text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            cityMapArea=new Vector4(Parse(area[0]),Parse(area[1]),Parse(area[2]),Parse(area[3]));
            city=CityStreamer.Create(pack,LoadCityMaterials(),Resources.Load<TextAsset>("NYC/land").bytes,Resources.Load<TextAsset>("NYC/landmarks").bytes);
            city.Quality=Mathf.Clamp(PlayerPrefs.GetInt("PeakQualityV9",2),0,2);
            city.RoadsLoaded+=(tile,roads)=>{cityRoads[tile]=roads;cityRoadsChanged=true;};
            city.RoadsUnloaded+=tile=>{cityRoads.Remove(tile);cityRoadsChanged=true;};
            mapExtent=Mathf.Max(-cityMapArea.x,-cityMapArea.y,cityMapArea.z,cityMapArea.w);tallestMapBuilding=120;
            var sun=new GameObject("Sun").AddComponent<Light>();sun.type=LightType.Directional;
            Stage("Building Times Square...");yield return null;
            city.LoadNow(Vector3.zero,Vector3.forward);
            hasRealMap=true;RefreshCityRoads();
            if(roadSpawns.Count==0)throw new InvalidOperationException("New York loaded without streets");
            Debug.Log("New York ready: "+pack.TileCount+" tiles. "+city.Stats);
        }
        private static float Parse(string s)=>float.Parse(s,CultureInfo.InvariantCulture);
        private static World.CityMaterials LoadCityMaterials()
        {
            Material M(string name)=>Resources.Load<Material>("NYC/Materials/"+name)??throw new InvalidOperationException("Missing city material "+name);
            return new World.CityMaterials{city=M("city"),ground=M("ground"),pavement=M("pavement"),grass=M("grass"),garden=M("garden"),water=M("water"),markings=M("markings"),trunk=M("trunk"),leaves=M("leaves"),metal=M("metal"),lampGlow=M("lampGlow"),landmark=M("landmark"),land=M("land")};
        }

        // Cars and walkers keep an index into driveSegments, so re-point them whenever the loaded streets change.
        private void RefreshCityRoads()
        {
            cityRoadsChanged=false;
            var old=driveSegments.ToArray();
            driveSegments.Clear();roadSpawns.Clear();
            var index=new Dictionary<(Vector3,Vector3),int>();
            void Add(Vector3 a,Vector3 b,float width){index[(a,b)]=driveSegments.Count;driveSegments.Add((a,b,width));}
            foreach(var roads in cityRoads.Values)foreach(var road in roads)
            {
                if(road.roadClass==4||road.width<5)continue;
                for(int i=1;i<road.points.Length;i++)
                {
                    Vector3 a=road.points[i-1],b=road.points[i];float length=Vector3.Distance(a,b);
                    if(length<1)continue;
                    Add(a,b,road.width);
                    if(!road.oneWay)Add(b,a,road.width);
                    if(road.elevated||road.roadClass>1)continue;
                    for(float d=4;d<length;d+=8)roadSpawns.Add(Vector3.Lerp(a,b,d/length));
                }
            }
            int Move(int i)=>i>=0&&i<old.Length&&index.TryGetValue((old[i].a,old[i].b),out int now)?now:-1;
            foreach(var car in streetCars)car.segment=Move(car.segment);
            foreach(var c in citizens)c.segment=Move(c.segment);
        }
        private bool Walkable(int i)
        {
            var s=driveSegments[i];
            return s.width<26&&s.a.y<.5f&&s.b.y<.5f&&(s.b-s.a).sqrMagnitude>64;
        }
        // A street in the given distance band; the middle of the view is avoided when possible so nothing pops in.
        private int FindStreet(float min,float max,bool walk)
        {
            int found=-1;
            for(int i=0;i<60&&driveSegments.Count>0;i++)
            {
                int id=UnityEngine.Random.Range(0,driveSegments.Count);
                var s=driveSegments[id];var to=(s.a+s.b)*.5f-hero.position;to.y=0;float d=to.magnitude;
                if(d<min||d>max||(walk?!Walkable(id):(s.b-s.a).sqrMagnitude<64))continue;
                found=id;
                if(d>max*.7f||Vector3.Dot(to,cameraRig.forward)<d*.3f)break;
            }
            return found;
        }

        private void TickNewYork(float dt)
        {
#if PEAK_AUTOTEST
            TickAutoTest();
#endif
            if(city==null)return;
            var moved=(hero.position-lastCityHero)/Mathf.Max(dt,.001f);lastCityHero=hero.position;
            cityVelocity=moved.sqrMagnitude<90000?Vector3.Lerp(cityVelocity,moved,1-Mathf.Exp(-8*dt)):Vector3.zero;
#if PEAK_AUTOTEST
            TickAutoTest();MeasuredCityTick();
#else
            city.Tick(hero.position,cameraRig.position,cameraRig.forward,cityVelocity);
#endif
            if(cityRoadsChanged)RefreshCityRoads();
            if(Time.time>=nextActorCheck){nextActorCheck=Time.time+.5f;KeepActorsNear();TuneCityView();}
            if(streetLabel!=null&&Time.time>=nextStreetLabel)
            {
                nextStreetLabel=Time.time+.5f;
                streetLabel.text=hero.position.y<140?city.StreetName(hero.position):"";
                streetLabel.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(streetLabel.text));
            }
        }
        private bool HeroSettled=>hero.position.y<120&&cityVelocity.sqrMagnitude<45*45;
        // Streets outside the loaded area do not exist, so anything left behind is parked and later reused near the hero.
        private void KeepActorsNear()
        {
            var p=hero.position;
            if(crimeMarker!=null&&(crimePoint-p).sqrMagnitude>600*600)
            {
                foreach(var e in crimeEnemies)if(e.obj!=null){enemyAnimators.Remove(e.obj.GetInstanceID());enemies.Remove(e);Destroy(e.obj);}
                crimeEnemies.Clear();Destroy(crimeMarker);crimeMarker=null;nextCrime=Time.time+15;
            }
            if(rescueVictim!=null&&!carryingVictim&&(rescuePoint-p).sqrMagnitude>600*600)
            {
                ClearEmergencyEffects();Destroy(rescueVictim.gameObject);rescueVictim=null;Destroy(rescueMarker);Destroy(safeMarker);nextRescue=Time.time+8;
            }
            if(carryingVictim&&(safePoint-p).sqrMagnitude>600*600&&HeroSettled){safePoint=IncidentPoint(12,60);safeMarker.transform.position=safePoint+Vector3.up*.2f;}
            if(beacon!=null&&(beaconPoint-p).sqrMagnitude>700*700&&HeroSettled)SpawnBeacon();
            int slot=0;
            foreach(var e in enemies)
            {
                if(e.obj==null)continue;
                bool far=(e.obj.transform.position-p).sqrMagnitude>200*200;
                if(far&&HeroSettled)
                {
                    var spot=IncidentPoint(45,110);far=(spot-p).sqrMagnitude>200*200;
                    if(!far){e.motor.enabled=false;e.obj.transform.position=spot+Vector3.up*.2f+Quaternion.Euler(0,slot++*77,0)*Vector3.forward*1.5f;e.motor.enabled=true;}
                }
                if(e.obj.activeSelf==far)e.obj.SetActive(!far);
            }
            foreach(var car in streetCars)
            {
                if(car.obj==null||car.obj==heldVehicle||car.obj==thrownVehicle||car==drivenCar)continue;
                if(car.segment>=0&&(car.obj.position-p).sqrMagnitude<230*230)continue;
                int id=p.y<160?FindStreet(40,200,false):-1;
                car.segment=id;car.damage=0;
                if(id<0)car.obj.gameObject.SetActive(false);else{car.t=UnityEngine.Random.value*.8f;car.speed=Mathf.Abs(car.speed);}
            }
        }
        // High above the roofs the eye needs long shadows and a deeper near plane; at street level it needs the opposite.
        private void TuneCityView()
        {
            float height=Mathf.Clamp01((hero.position.y-20)/220);
            QualitySettings.shadowDistance=visualQuality==0?18:visualQuality==1?Mathf.Lerp(50,160,height):Mathf.Lerp(110,420,height);
        }

        private void CityMapPanel(RectTransform menu)
        {
            var texture=Resources.Load<Texture2D>("NYC/map");
            var go=new GameObject("New York map",typeof(RectTransform),typeof(RawImage));
            var rect=(RectTransform)go.transform;rect.SetParent(menu,false);
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=new Vector2(340,340);rect.anchoredPosition=new Vector2(0,40);
            float span=1/mapZoom;
            var centre=MapUV(hero.position);
            var view=new Rect(Mathf.Clamp(centre.x-span/2,0,1-span),Mathf.Clamp(centre.y-span/2,0,1-span),span,span);
            var image=go.GetComponent<RawImage>();image.texture=texture;image.uvRect=view;
            void Dot(Vector3 world,Color color)
            {
                var uv=(MapUV(world)-view.position)/span;if(uv.x<0||uv.y<0||uv.x>1||uv.y>1)return;
                var d=Panel("Map marker",Vector2.one*.5f,new Vector2(12,12),Vector2.zero,color);d.SetParent(rect,false);
                d.anchorMin=d.anchorMax=uv;d.anchoredPosition=Vector2.zero;
                d.GetComponent<Image>().sprite=RoundSprite();d.GetComponent<Image>().raycastTarget=false;
            }
            if(rescueVictim!=null)Dot(carryingVictim?safePoint:rescuePoint,Color.yellow);
            if(crimeMarker!=null)Dot(crimePoint,Color.red);
            if(activeVillain!=null&&activeVillain.obj!=null)Dot(activeVillain.obj.transform.position,Color.magenta);
            if(cityWaypoint.HasValue)Dot(cityWaypoint.Value,Color.green);
            Dot(hero.position,Color.cyan);
            Hook(rect,UnityEngine.EventSystems.EventTriggerType.PointerClick,e=>
            {
                if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,e.position,e.pressEventCamera,out var local))return;
                var uv=view.position+(local/340+Vector2.one*.5f)*span;
                cityWaypoint=new Vector3(Mathf.Lerp(cityMapArea.x,cityMapArea.z,uv.x),0,Mathf.Lerp(cityMapArea.y,cityMapArea.w,uv.y));
                CloseGameMenu();PowerMessage("Waypoint set");
            });
        }
        private Vector2 MapUV(Vector3 p)=>new Vector2(Mathf.InverseLerp(cityMapArea.x,cityMapArea.z,p.x),Mathf.InverseLerp(cityMapArea.y,cityMapArea.w,p.z));

        private void BuildStreetLabel()
        {
            streetLabel=Label(Panel("Street name",new Vector2(.5f,0),new Vector2(300,34),new Vector2(0,52),new Color(.04f,.42f,.24f,.9f)),"",19);
            streetLabel.transform.parent.gameObject.SetActive(false);
        }
    }
}
