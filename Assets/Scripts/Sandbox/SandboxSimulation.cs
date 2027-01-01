using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private StreetCar drivenCar;
        private bool civilianMode,hyperFlight,senseVision,hearing,automaticWeather=true;
        private float driveSpeed,nextSonicBurst,nextPatrolWave,nextCrime,nextBoss,weatherChange,nextThunder,weatherBlend;
        private int storyChapter,crimesStopped,bossesDefeated,weatherMode;
        private float lastThreatNotice,nextSenseRefresh;
        private GameObject emergencyFx,alienCrystal,bossMarker;
        private Enemy activeVillain;
        private Vector3? cityWaypoint;
        private RectTransform senseLayer;
        private readonly List<Text> senseLabels=new List<Text>();
        private ParticleSystem rain;
        private AudioSource weatherAudio;
        private Texture2D mapTexture;
        private Sprite mapSprite;
        private const string SimKey="peak.simulation.v1";
        private void InitSimulation()
        {
            storyChapter=PlayerPrefs.GetInt(SimKey+".chapter",0);
            crimesStopped=PlayerPrefs.GetInt(SimKey+".crimes",0);bossesDefeated=PlayerPrefs.GetInt(SimKey+".bosses",0);
            weatherMode=Mathf.Clamp(PlayerPrefs.GetInt(SimKey+".weather",0),0,2);
            nextCrime=Time.time+40;nextBoss=Time.time+90;nextPatrolWave=Time.time+25;weatherChange=Time.time+160;
            SetupWeather();SetWeather(weatherMode);BuildSenseUI();InitStreetServices();
        }
        private void SaveSimulation()
        {
            PlayerPrefs.SetInt(SimKey+".chapter",storyChapter);PlayerPrefs.SetInt(SimKey+".crimes",crimesStopped);
            PlayerPrefs.SetInt(SimKey+".bosses",bossesDefeated);PlayerPrefs.SetInt(SimKey+".weather",weatherMode);
        }
        private void OpenCityMenu()
        {
            if(gameMenu!=null)CloseGameMenu();paused=true;ResetTouch();MakeMenu("CITY & HERO");
            MenuChoice("CITY MAP / WAYPOINT",165,OpenCityMap);
            MenuChoice(drivenCar==null?"ENTER VEHICLE":"EXIT VEHICLE",103,()=>{CloseGameMenu();UseVehicle();});
            MenuChoice(civilianMode?"HERO MODE":"CIVILIAN MODE",41,()=>{CloseGameMenu();ToggleCivilian();});
            MenuChoice("WEATHER: "+new[]{"CLEAR","RAIN","STORM"}[weatherMode],-21,()=>{automaticWeather=false;SetWeather((weatherMode+1)%3);OpenCityMenu();});
            MenuChoice("CAMPAIGN / INCIDENTS",-83,OpenCampaign);
            MenuChoice("PHOTO MODE",-145,OpenPhotoMenu);
            MenuChoice("BACK",-207,CloseGameMenu);
        }
        private void OpenSenseMenu()
        {
            if(gameMenu!=null)CloseGameMenu();paused=true;ResetTouch();MakeMenu("SUPER SENSES");
            MenuChoice("X-RAY TRACKING: "+(senseVision?"ON":"OFF"),132,()=>{senseVision=!senseVision;OpenSenseMenu();});
            MenuChoice("SUPER HEARING: "+(hearing?"ON":"OFF"),67,()=>{hearing=!hearing;OpenSenseMenu();});
            MenuChoice("HYPER FLIGHT: "+(hyperFlight?"ON":"OFF"),2,()=>{hyperFlight=!hyperFlight;OpenSenseMenu();});
            MenuChoice("BACK",-144,CloseGameMenu);
        }
        private void ToggleCivilian()
        {
            if(drivenCar!=null||flying||carryingVictim||heldVehicle!=null){PowerMessage("Land and release carried objects first.");return;}
            civilianMode=!civilianMode;
            if(importedHero!=null)importedHero.SetActive(!civilianMode);
            if(civilianMode)
            {
                var p=Resources.Load<GameObject>("RealWorld/Civilian0");
                if(p!=null){civilianVisual=SpawnVisual(p,hero);if(civilianVisual==null){civilianMode=false;if(importedHero!=null)importedHero.SetActive(true);}}
                else{civilianMode=false;if(importedHero!=null)importedHero.SetActive(true);}
            }
            else if(civilianVisual!=null){Destroy(civilianVisual);civilianVisual=null;}
            PowerMessage(civilianMode?"Civilian identity active":"Hero identity active");
        }
        private GameObject civilianVisual;
        private void UseVehicle()
        {
            if(drivenCar!=null)
            {
                var car=drivenCar;
                Vector3 exit=car.obj.position+car.obj.right*2.2f+Vector3.up*.2f;
                if(Physics.CheckCapsule(exit+Vector3.up*.4f,exit+Vector3.up*1.5f,.36f))exit=car.obj.position-car.obj.right*2.2f+Vector3.up*.2f;
                if(Physics.CheckCapsule(exit+Vector3.up*.4f,exit+Vector3.up*1.5f,.36f)){PowerMessage("No room to exit here.");return;}
                drivenCar=null;driveSpeed=0;car.disabledUntil=Time.time+4;
                // Rejoin normal traffic at nearest route segment after the exit cooldown.
                RejoinTraffic(car);hero.position=exit;motor.enabled=true;
                if(importedHero!=null)importedHero.SetActive(!civilianMode);if(civilianVisual!=null)civilianVisual.SetActive(civilianMode);
                foreach(var rr in prototypeRenderers)if(rr!=null)rr.enabled=importedHero==null&&!civilianMode;
                PowerMessage("Vehicle exited");return;
            }
            if(flying||heldVehicle!=null||carryingVictim){PowerMessage("Land and release carried objects first.");return;}
            float best=5;
            foreach(var car in streetCars)
            {
                if(car.obj==null||!car.obj.gameObject.activeSelf||car.damage>=100||car.obj==thrownVehicle)continue;
                float distance=Vector3.Distance(hero.position,car.obj.position);
                if(distance<best){best=distance;drivenCar=car;}
            }
            if(drivenCar==null){PowerMessage("Approach a street vehicle.");return;}
            drivenCar.obj.gameObject.SetActive(true);motor.enabled=false;driveSpeed=0;
            if(importedHero!=null)importedHero.SetActive(false);if(civilianVisual!=null)civilianVisual.SetActive(false);
            foreach(var rr in prototypeRenderers)if(rr!=null)rr.enabled=false;
            PowerMessage("Driving • left stick steers and accelerates");
        }
        private void RejoinTraffic(StreetCar car)
        {
            float best=float.MaxValue;
            for(int i=0;i<driveSegments.Count;i++){var s=driveSegments[i];var delta=s.b-s.a;float t=Mathf.Clamp01(Vector3.Dot(car.obj.position-s.a,delta)/Mathf.Max(.01f,delta.sqrMagnitude));float d=(car.obj.position-Vector3.Lerp(s.a,s.b,t)).sqrMagnitude;if(d<best){best=d;car.segment=i;car.t=t;}}
        }
        private void TickDriving(Vector2 axes,float dt,bool boost)
        {
            if(drivenCar==null)return;
            var car=drivenCar;var tr=car.obj;float target=axes.y*(boost?27:17);
            driveSpeed=Mathf.MoveTowards(driveSpeed,target,dt*(Mathf.Abs(axes.y)>.1f?7:10));
            tr.Rotate(Vector3.up,axes.x*65*dt*Mathf.Clamp01(Mathf.Abs(driveSpeed)/3)*Mathf.Sign(driveSpeed),Space.World);
            Vector3 step=tr.forward*driveSpeed*dt;
            bool blocked=step.sqrMagnitude>.0001f&&Physics.SphereCast(tr.position+Vector3.up*.65f,.65f,step.normalized,out var hit,step.magnitude+1.25f);
            if(!blocked)foreach(var other in streetCars){if(other!=car&&other.obj!=null&&other.obj.gameObject.activeSelf&&(other.obj.position-(tr.position+step)).sqrMagnitude<6){blocked=true;break;}}
            if(blocked){if(Mathf.Abs(driveSpeed)>8){car.damage=Mathf.Min(99,car.damage+10);ImpactFlash(tr.position+tr.forward*1.5f,false);}driveSpeed=0;}
            else tr.position+=step;
            var pos=tr.position;pos.x=Mathf.Clamp(pos.x,-WorldExtent+5,WorldExtent-5);pos.z=Mathf.Clamp(pos.z,-WorldExtent+5,WorldExtent-5);tr.position=pos;
            hero.position=pos;hero.rotation=tr.rotation;
            if(Mathf.Abs(axes.x)>.1f)yaw=Mathf.LerpAngle(yaw,tr.eulerAngles.y,dt*3);
        }
        private bool TryDamageStreetVehicle(Vector3 origin,Vector3 direction,float range,bool beam)
        {
            StreetCar best=null;float dist=range;
            foreach(var car in streetCars){if(car.obj==null||car.obj==heldVehicle||car.obj==thrownVehicle||!car.obj.gameObject.activeSelf)continue;var delta=car.obj.position+Vector3.up*.6f-origin;float d=delta.magnitude;if(d<dist&&Vector3.Dot(direction,delta.normalized)>.68f&&!Physics.Linecast(origin+direction*.55f,car.obj.position+Vector3.up*.6f)){dist=d;best=car;}}
            if(best==null)return false;
            best.damage=Mathf.Min(100,best.damage+(beam?55:38));best.disabledUntil=Time.time+(best.damage>=100?25:4);
            ImpactFlash(best.obj.position+Vector3.up*.7f,beam);
            if(!beam)best.obj.position+=direction*1.5f;
            if(best.damage>=100){MakeSmoke(best.obj.position+Vector3.up*.6f,5);PowerMessage("Vehicle disabled");}
            return true;
        }
        private void MarkVehicleDamaged(Transform target){foreach(var car in streetCars)if(car.obj==target){car.damage=100;car.disabledUntil=Time.time+25;RejoinTraffic(car);MakeSmoke(target.position+Vector3.up*.8f,4);break;}}
        private void FreezeOrPushTraffic(Vector3 center,Vector3 aim,bool freeze)
        {
            foreach(var car in streetCars)
            {
                if(car.obj==null||car==drivenCar||car.obj==heldVehicle||car.obj==thrownVehicle)continue;
                var d=car.obj.position-center;float r=freeze?16:8;
                if(d.magnitude>r||(freeze&&Vector3.Dot(aim,d.normalized)<.55f))continue;
                if(freeze){car.frozenUntil=Time.time+5;ImpactFlash(car.obj.position+Vector3.up*.7f,true);}
                else{car.disabledUntil=Time.time+3;car.obj.position+=d.normalized*2;ImpactFlash(car.obj.position,false);}
            }
        }
        private float SignalSpeedFactor(StreetCar car)
        {
            // Coordinated timed intersection phases; road geometry is still segment-based.
            float progress=car.speed>=0?car.t:1-car.t;
            if(progress<.75f)return 1;
            var segment=driveSegments[car.segment];var dir=segment.b-segment.a;
            bool north=Mathf.Abs(dir.z)>Mathf.Abs(dir.x);
            bool green=(Mathf.FloorToInt(Time.time/12)%2==0)==north;
            return green?1:Mathf.Clamp01((.94f-progress)*10);
        }
        private void KeepWithinDistrict()
        {
            Vector3 p=hero.position;
            if(p.y<-12){Teleport(StreetStart());return;}
            var clamped=new Vector3(Mathf.Clamp(p.x,-WorldExtent+4,WorldExtent-4),Mathf.Min(p.y,city!=null?CityCeiling:178),Mathf.Clamp(p.z,-WorldExtent+4,WorldExtent-4));
            if((clamped-p).sqrMagnitude>.01f){Teleport(clamped);PowerMessage("City boundary • turn back toward downtown");}
        }
        private void HeavyLanding(float speed)
        {
            if(Time.time<nextSonicBurst)return;nextSonicBurst=Time.time+1.2f;
            Vector3 p=hero.position+Vector3.up*.12f;SpawnShockRing(p,9,.55f);
            for(int i=0;i<8;i++)ImpactFlash(p+Quaternion.Euler(0,i*45,0)*Vector3.forward*2,false);
            foreach(var e in enemies){var d=e.obj.transform.position-p;if(d.magnitude<8)e.knockback=d.normalized*15+Vector3.up*3;}
            PlaySound(landSound);
        }
        private void SonicBurst(){SpawnShockRing(hero.position+Vector3.up,8,.35f);PlaySound(launchSound);PowerMessage("HYPER FLIGHT");}
        private void SpawnShockRing(Vector3 point,float radius,float lifetime)
        {
            var o=new GameObject("Pressure ring");o.transform.position=point;
            var line=o.AddComponent<LineRenderer>();line.sharedMaterial=CheckpointMaterial();line.useWorldSpace=false;line.loop=true;line.positionCount=48;line.startWidth=line.endWidth=.10f;line.startColor=line.endColor=new Color(.8f,.95f,1,.75f);
            for(int i=0;i<48;i++){float a=i*Mathf.PI*2/48;line.SetPosition(i,new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)));}
            StartCoroutine(ExpandPressure(o,line,radius,lifetime));
        }
        private IEnumerator ExpandPressure(GameObject o,LineRenderer line,float radius,float life)
        {
            float t=0;while(t<life&&o!=null){t+=Time.deltaTime;float x=Mathf.Clamp01(t/life);o.transform.localScale=Vector3.one*Mathf.Lerp(.5f,radius,x);line.startColor=line.endColor=new Color(.8f,.95f,1,1-x);yield return null;}if(o!=null)Destroy(o);
        }
        private void OpenCampaign()
        {
            if(gameMenu!=null)CloseGameMenu();paused=true;ResetTouch();MakeMenu("CITY CAMPAIGN");
            MenuChoice("CHAPTER "+(storyChapter+1)+" • "+new[]{"FIRST RESPONDER","CITY DEFENDER","THE INVASION","LEGEND"}[Mathf.Min(storyChapter,3)],132,()=>{});
            MenuChoice("RESCUES "+rescues+" / CRIMES "+crimesStopped,67,()=>{});
            MenuChoice("VILLAINS DEFEATED "+bossesDefeated,2,()=>{});
            MenuChoice("TRACK NEXT INCIDENT",-63,()=>{CloseGameMenu();if(rescueVictim!=null)cityWaypoint=carryingVictim?safePoint:rescuePoint;else nextCrime=Time.time+1;});
            MenuChoice("CHALLENGE VILLAIN",-128,()=>{CloseGameMenu();if(activeVillain==null){nextBoss=Time.time+1;manualBossChallenge=true;}});
            MenuChoice("BACK",-198,CloseGameMenu);
        }
        private readonly List<Enemy> crimeEnemies=new List<Enemy>();
        private GameObject crimeMarker;
        private Vector3 crimePoint;
        private void StartCrime()
        {
            crimePoint=IncidentPoint(30,100);crimeMarker=IncidentMarker("Crime in progress",crimePoint,new Color(1,.15f,.12f));
            for(int i=0;i<3;i++)
            {
                Vector3 p=crimePoint+Quaternion.Euler(0,i*120,0)*Vector3.forward*2;
                if(Physics.CheckCapsule(p+Vector3.up*.45f,p+Vector3.up*1.4f,.35f))p=crimePoint;
                var e=MakeIncidentEnemy(p,100,false);crimeEnemies.Add(e);
            }
            DispatchService("ResponsePolice",crimePoint);PowerMessage("Crime reported • red incident marker");
        }
        private Enemy MakeIncidentEnemy(Vector3 p,float hp,bool isBoss)
        {
            var o=new GameObject(isBoss?"Armored invader":"Street criminal");o.transform.position=p;
            var cc=o.AddComponent<CharacterController>();cc.height=isBoss?2.7f:1.8f;cc.radius=isBoss?.55f:.35f;cc.center=Vector3.up*cc.height*.5f;
            if(!TryBuildImportedEnemy(o.transform))BuildEnemyVisual(o.transform,0);
            if(isBoss){foreach(var renderer in o.GetComponentsInChildren<Renderer>()){var block=new MaterialPropertyBlock();block.SetColor("_Color",new Color(.5f,.23f,.64f));renderer.SetPropertyBlock(block);}o.transform.localScale=Vector3.one*1.35f;}
            var e=new Enemy{obj=o,motor=cc,hp=hp,boss=isBoss};enemies.Add(e);return e;
        }
        private float villainAttackAt;private bool manualBossChallenge;
        private void StartVillain()
        {
            Vector3 p=IncidentPoint(55,120);activeVillain=MakeIncidentEnemy(p,560,true);bossMarker=IncidentMarker("Armored invader",p,Color.magenta);
            alienCrystal=Shape("Alien energy crystal",PrimitiveType.Cube,p+Vector3.right*3+Vector3.up*.8f,new Vector3(.7f,1.5f,.7f),HeroGlow(new Color(.25f,1,.15f)),null,false);
            alienCrystal.transform.rotation=Quaternion.Euler(20,35,30);villainAttackAt=Time.time+3;PowerMessage("INVADER DETECTED • alien energy nearby");
        }
        private void TickVillain(Enemy e,float dt)
        {
            if(e.obj==null)return;
            Vector3 delta=hero.position-e.obj.transform.position;Vector3 flat=Vector3.ProjectOnPlane(delta,Vector3.up);
            bool phase2=e.hp<280;float speed=phase2?9:5;
            if(flat.sqrMagnitude>1){e.obj.transform.rotation=Quaternion.Slerp(e.obj.transform.rotation,Quaternion.LookRotation(flat),dt*6);e.motor.Move((flat.normalized*speed+Vector3.up*Mathf.Clamp(delta.y,-6,phase2?7:3))*dt);}
            AnimateEnemy(e.obj,flat.magnitude>1,delta.magnitude<4);
            if(Time.time>=villainAttackAt&&delta.magnitude<45)
            {
                villainAttackAt=Time.time+(phase2?2:3.5f);
                Vector3 from=e.obj.transform.position+Vector3.up*1.6f,to=hero.position+Vector3.up;
                if(!Physics.Linecast(from+delta.normalized*.8f,to,out var hit)||hit.collider.transform.IsChildOf(hero))
                {DrawHeatRay(from,to);if(Time.time>=nextHeroDamage){health-=phase2?12:7;nextHeroDamage=Time.time+.75f;}}
            }
            if(bossMarker!=null)bossMarker.transform.position=e.obj.transform.position;
        }
        private void SpawnEmergencyEffects()
        {
            if(rescueVictim==null)return;
            DispatchService(rescues%3==0?"ResponseFire":"ResponseAmbulance",rescuePoint);
            if(rescues%3==0){emergencyFx=MakeSmoke(rescuePoint+Vector3.up*.4f,0);PowerMessage("Emergency: smoke incident");}
            else if(rescues%3==1){emergencyFx=MakeSmoke(rescuePoint+Vector3.up*.4f,0);PowerMessage("Emergency: road accident");}
            else PowerMessage("Emergency: stranded civilian");
        }
        private GameObject MakeSmoke(Vector3 p,float duration)
        {
            var o=new GameObject("Emergency smoke");o.transform.position=p;
            var ps=o.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.startLifetime=2.8f;main.startSpeed=1.1f;main.startSize=new ParticleSystem.MinMaxCurve(.25f,1.1f);main.startColor=new Color(.18f,.18f,.20f,.65f);main.maxParticles=45;
            var emission=ps.emission;emission.rateOverTime=11;var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Cone;shape.angle=16;shape.radius=.25f;
            var renderer=o.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=CheckpointMaterial();ps.Play();if(duration>0)Destroy(o,duration);return o;
        }
        private void ClearEmergencyEffects(){if(emergencyFx!=null)Destroy(emergencyFx);emergencyFx=null;}
        private void TickSimulation(float dt)
        {
            TickStreetServices(dt);
            if(!civilianMode&&drivenCar==null&&!night&&Time.time>nextHeroDamage+3&&activeVillain==null)health=Mathf.Min(maxHealth,health+dt*.8f);
            if(civilianVisual!=null){var a=civilianVisual.GetComponentInChildren<Animator>();if(a!=null&&a.runtimeAnimatorController!=null)a.SetFloat("Speed",touchMove.magnitude+input.Move.magnitude);}
            if(crimeEnemies.Count==0&&Time.time>=nextCrime){nextCrime=Time.time+60;StartCrime();}
            if(crimeEnemies.Count>0)
            {
                crimeEnemies.RemoveAll(e=>e.obj==null||!enemies.Contains(e));
                if(crimeEnemies.Count==0){crimesStopped++;reputation+=30;score+=500;Destroy(crimeMarker);crimeMarker=null;nextCrime=Time.time+45;PowerMessage("Crime stopped • +30 reputation");Save();}
            }
            if(activeVillain!=null&&(activeVillain.obj==null||!enemies.Contains(activeVillain))){activeVillain=null;bossesDefeated++;reputation+=100;score+=1500;Destroy(bossMarker);Destroy(alienCrystal);nextBoss=Time.time+180;PowerMessage("INVADER DEFEATED");Save();}
            if(activeVillain==null&&Time.time>=nextBoss&&(manualBossChallenge||crimesStopped>=1||rescues>=2)){manualBossChallenge=false;StartVillain();nextBoss=Time.time+180;}
            if(alienCrystal!=null&&Vector3.Distance(hero.position,alienCrystal.transform.position)<8&&!civilianMode){health-=dt*2;lastThreatNotice=Time.time+1;}
            int chapter=rescues>=2?1:0;if(crimesStopped>=2&&chapter>=1)chapter=2;if(bossesDefeated>=1&&chapter>=2)chapter=3;
            if(chapter>storyChapter){storyChapter=chapter;PowerMessage("CAMPAIGN CHAPTER "+(chapter+1)+" UNLOCKED");Save();}
            if(cityWaypoint.HasValue&&Vector3.Distance(hero.position,cityWaypoint.Value)<5){cityWaypoint=null;PowerMessage("Waypoint reached");}
            if(hearing&&Time.time>=nextSenseRefresh){nextSenseRefresh=Time.time+5;if(activeVillain!=null)PowerMessage("Super hearing: armored invader nearby");else if(crimeMarker!=null)PowerMessage("Super hearing: crime in progress");else if(rescueVictim!=null)PowerMessage("Super hearing: civilian calling for help");}
            if(automaticWeather&&Time.time>=weatherChange){weatherChange=Time.time+150;SetWeather((weatherMode+1)%3);if(weatherMode==0){night=!night;ApplyTime();}}
            if(weatherMode==2&&Time.time>=nextThunder){nextThunder=Time.time+UnityEngine.Random.Range(9,21);if(soundEnabled&&weatherAudio!=null)weatherAudio.PlayOneShot(landSound,.45f);}
        }
        private string SimulationStatus()
        {
            if(Time.time<lastThreatNotice)return "ALIEN ENERGY • powers weakened";
            if(Time.time<powerStatusUntil)return powerStatus;
            if(drivenCar!=null)return $"DRIVING | {Mathf.RoundToInt(Mathf.Abs(driveSpeed)*3.6f)} km/h";
            if(activeVillain!=null&&activeVillain.obj!=null)return $"INVADER {Mathf.Max(0,Mathf.CeilToInt(activeVillain.hp))} HP | {(activeVillain.hp<280?"PHASE 2":"PHASE 1")}";
            if(cityWaypoint.HasValue)return $"Waypoint {Mathf.RoundToInt(Vector3.Distance(hero.position,cityWaypoint.Value))}m | REP {reputation}";
            if(crimeMarker!=null)return $"Crime {Mathf.RoundToInt(Vector3.Distance(hero.position,crimePoint))}m | REP {reputation}";
            return HeroWorldStatus();
        }
        private void SetupWeather()
        {
            var o=new GameObject("Local rain volume");rain=o.AddComponent<ParticleSystem>();rain.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=rain.main;main.loop=true;main.startLifetime=.7f;main.startSpeed=0;main.startSize=.025f;main.startColor=new Color(.72f,.83f,1,.6f);main.maxParticles=700;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var shape=rain.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(20,.2f,20);
            var velocity=rain.velocityOverLifetime;velocity.enabled=true;velocity.space=ParticleSystemSimulationSpace.World;velocity.x=new ParticleSystem.MinMaxCurve(2);velocity.y=new ParticleSystem.MinMaxCurve(-23);velocity.z=new ParticleSystem.MinMaxCurve(1);
            var emission=rain.emission;emission.rateOverTime=0;var renderer=o.GetComponent<ParticleSystemRenderer>();renderer.renderMode=ParticleSystemRenderMode.Stretch;renderer.lengthScale=4;renderer.velocityScale=.08f;renderer.sharedMaterial=CheckpointMaterial();rain.Play();
            weatherAudio=o.AddComponent<AudioSource>();weatherAudio.playOnAwake=false;weatherAudio.spatialBlend=0;
        }
        private void SetWeather(int mode){weatherMode=Mathf.Clamp(mode,0,2);if(rain!=null){var e=rain.emission;e.rateOverTime=weatherMode==0?0:weatherMode==1?220:480;}nextThunder=Time.time+5;}
        private void TickWeatherVisuals()
        {
            if(rain==null||hero==null)return;rain.transform.position=hero.position+Vector3.up*12;
            weatherBlend=Mathf.Lerp(weatherBlend,weatherMode==0?0:weatherMode==1?.55f:1,Time.deltaTime*.6f);
            if(citySun!=null)citySun.intensity=(night?NightSunIntensity:DaySunIntensity)*(1-weatherBlend*.55f);
            RenderSettings.fogDensity=Mathf.Lerp(DayHaze01,StormHaze01,weatherBlend);
            RenderSettings.fogColor=Color.Lerp(night?NightHaze:DayHaze,StormHaze,weatherBlend);
        }
        private void BuildSenseUI()
        {
            senseLayer=Panel("Sense indicators",Vector2.one*.5f,new Vector2(1,1),Vector2.zero,Color.clear);senseLayer.GetComponent<Image>().raycastTarget=false;
            for(int i=0;i<12;i++)
            {var t=Label(senseLayer,"",18);t.rectTransform.anchorMin=t.rectTransform.anchorMax=Vector2.one*.5f;t.rectTransform.sizeDelta=new Vector2(100,32);t.color=new Color(1,.25f,.12f);t.gameObject.SetActive(false);senseLabels.Add(t);}
        }
        private void UpdateSenseMarkers()
        {
            if(senseLayer==null)return;
            var cam=cameraRig.GetComponent<Camera>();var parent=(RectTransform)canvas.transform;
            for(int i=0;i<senseLabels.Count;i++)
            {
                var t=senseLabels[i];bool visible=senseVision&&!civilianMode&&!paused&&i<enemies.Count&&enemies[i].obj!=null;
                if(visible){var e=enemies[i];var screen=cam.WorldToScreenPoint(e.obj.transform.position+Vector3.up*1.8f);visible=screen.z>0&&screen.x>=0&&screen.x<=Screen.width&&screen.y>=0&&screen.y<=Screen.height&&Vector3.Distance(hero.position,e.obj.transform.position)<95;
                    if(visible&&RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,screen,null,out var pos)){t.rectTransform.anchoredPosition=pos;t.text="◆ "+Mathf.RoundToInt(Vector3.Distance(hero.position,e.obj.transform.position))+"m";}}
                t.gameObject.SetActive(visible);
            }
        }
        private void BuildMapTexture()
        {
            if(mapTexture!=null)return;const int size=256;mapTexture=new Texture2D(size,size,TextureFormat.RGBA32,false);
            var pixels=new Color32[size*size];for(int i=0;i<pixels.Length;i++)pixels[i]=new Color32(18,30,43,255);
            foreach(var s in driveSegments)
            {
                Vector2 a=MapPixel(s.a,size),b=MapPixel(s.b,size);int steps=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)));
                for(int i=0;i<=steps;i++){var p=Vector2.Lerp(a,b,i/(float)steps);int x=Mathf.RoundToInt(p.x),y=Mathf.RoundToInt(p.y);if(x>=0&&x<size&&y>=0&&y<size)pixels[y*size+x]=new Color32(145,170,184,255);}
            }
            mapTexture.SetPixels32(pixels);mapTexture.Apply();mapSprite=Sprite.Create(mapTexture,new Rect(0,0,size,size),Vector2.one*.5f);
        }
        private Vector2 MapPixel(Vector3 p,int size){return new Vector2((p.x/WorldExtent*.5f+.5f)*(size-1),(p.z/WorldExtent*.5f+.5f)*(size-1));}
        private void MapDot(RectTransform panel,Vector3 p,Color color)
        {
            var d=Panel("Map marker",Vector2.one*.5f,new Vector2(10,10),Vector2.zero,color);d.SetParent(panel,false);d.anchorMin=d.anchorMax=Vector2.one*.5f;d.anchoredPosition=(MapPixel(p,256)/255f-Vector2.one*.5f)*300;d.GetComponent<Image>().sprite=RoundSprite();d.GetComponent<Image>().raycastTarget=false;
        }
        private void OpenCityMap()
        {
            if(gameMenu!=null)CloseGameMenu();paused=true;ResetTouch();MakeMenu("CITY MAP • TAP TO SET WAYPOINT");
            if(city!=null){CityMapPanel(gameMenu);MenuChoice(mapZoom>1?"WHOLE CITY":"NEARBY",-162,()=>{mapZoom=mapZoom>1?1:6;OpenCityMap();});MenuChoice("BACK",-224,CloseGameMenu);return;}
            BuildMapTexture();
            var p=Panel("Road map",Vector2.one*.5f,new Vector2(300,300),Vector2.zero,Color.white);p.SetParent(gameMenu,false);p.anchorMin=p.anchorMax=Vector2.one*.5f;p.anchoredPosition=new Vector2(0,22);p.GetComponent<Image>().sprite=mapSprite;
            MapDot(p,hero.position,Color.cyan);if(rescueVictim!=null)MapDot(p,carryingVictim?safePoint:rescuePoint,Color.yellow);if(crimeMarker!=null)MapDot(p,crimePoint,Color.red);if(activeVillain!=null&&activeVillain.obj!=null)MapDot(p,activeVillain.obj.transform.position,Color.magenta);
            if(cityWaypoint.HasValue)MapDot(p,cityWaypoint.Value,Color.green);
            Hook(p,EventTriggerType.PointerClick,e=>{if(RectTransformUtility.ScreenPointToLocalPointInRectangle(p,e.position,e.pressEventCamera,out var local)){cityWaypoint=new Vector3(local.x/150*WorldExtent,0,local.y/150*WorldExtent);CloseGameMenu();PowerMessage("Waypoint set");}});
            MenuChoice("CLEAR WAYPOINT",-174,()=>{cityWaypoint=null;OpenCityMap();});MenuChoice("BACK",-230,CloseGameMenu);
        }
        private void OpenPhotoMenu()
        {
            if(gameMenu!=null)CloseGameMenu();paused=true;ResetTouch();MakeMenu("PHOTO MODE");
            MenuChoice("CAPTURE CLEAN SCREENSHOT",100,()=>{CloseGameMenu();StartCoroutine(CaptureCleanPhoto());});
            MenuChoice("BACK",-100,CloseGameMenu);
        }
        private IEnumerator CaptureCleanPhoto()
        {
            paused=true;canvas.enabled=false;yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot("Peak-"+System.DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".png");
            yield return null;canvas.enabled=true;paused=false;PowerMessage("Screenshot requested • app capture folder");
        }
    }
}
