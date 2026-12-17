using System;
using UnityEngine;
using UnityEngine.UI;
namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private Transform rescueVictim,heldVehicle,thrownVehicle;
        private GameObject rescueMarker,safeMarker;
        private Vector3 rescuePoint,safePoint,throwVelocity;
        private float nextRescue,superCooldown,throwLife;
        private int rescues,reputation;
        private bool carryingVictim;
        private string powerStatus="";
        private float powerStatusUntil;
        private const string HeroWorldKey="peak.hero.world.v1";
        private void InitHeroWorld()
        {
            rescues=PlayerPrefs.GetInt(HeroWorldKey+".rescues",0);reputation=PlayerPrefs.GetInt(HeroWorldKey+".rep",0);
            nextRescue=Time.time+2;
        }
        private void SaveHeroWorld(){PlayerPrefs.SetInt(HeroWorldKey+".rescues",rescues);PlayerPrefs.SetInt(HeroWorldKey+".rep",reputation);}
        private Vector3 IncidentPoint(float min,float max)
        {
            var candidate=Vector3.ProjectOnPlane(hero.position,Vector3.up)+hero.forward*min;
            if(roadSpawns.Count>0)for(int i=0;i<80;i++){var p=roadSpawns[UnityEngine.Random.Range(0,roadSpawns.Count)];float d=Vector3.Distance(Vector3.ProjectOnPlane(hero.position,Vector3.up),p);if(d>=min&&d<=max)return p;}
            return Vector3.ClampMagnitude(candidate,WorldExtent-10);
        }
        private GameObject IncidentMarker(string name,Vector3 p,Color color)
        {
            var o=new GameObject(name);o.transform.position=p+Vector3.up*.12f;
            var line=o.AddComponent<LineRenderer>();line.loop=true;line.useWorldSpace=false;line.positionCount=48;line.startWidth=line.endWidth=.12f;
            line.sharedMaterial=CheckpointMaterial();line.startColor=line.endColor=color;
            for(int i=0;i<48;i++){float a=i*Mathf.PI*2/48;line.SetPosition(i,new Vector3(Mathf.Cos(a)*2,0,Mathf.Sin(a)*2));}
            return o;
        }
        private void SpawnRescue()
        {
            rescuePoint=IncidentPoint(35,135);safePoint=IncidentPoint(12,45);
            rescueVictim=new GameObject("Civilian in distress").transform;rescueVictim.position=rescuePoint;
            var prefab=Resources.Load<GameObject>("RealWorld/Civilian"+(rescues%3))??Resources.Load<GameObject>("RealWorld/Enemy");
            var model=SpawnVisual(prefab,rescueVictim);
            if(model==null){Part("Civilian",PrimitiveType.Capsule,rescueVictim,Vector3.up*.9f,new Vector3(.5f,.85f,.5f),Mat(new Color(.25f,.6f,.85f)));}
            rescueMarker=IncidentMarker("Rescue zone",rescuePoint,new Color(1,.55f,.1f));safeMarker=IncidentMarker("Safe zone",safePoint,Color.green);safeMarker.SetActive(false);
            SpawnEmergencyEffects();
        }
        private void RescueAction()
        {
            if(paused||drivenCar!=null||civilianMode)return;
            if(carryingVictim){if(Vector3.Distance(hero.position,safePoint)>5){PowerMessage("Carry the civilian to the green safe zone.");return;}CompleteRescue();return;}
            if(rescueVictim!=null&&Vector3.Distance(hero.position,rescueVictim.position)<4)
            {
                carryingVictim=true;ClearEmergencyEffects();rescueMarker.SetActive(false);safeMarker.SetActive(true);PowerMessage("Civilian secured. Fly to the safe zone.");return;
            }
            PowerMessage("Approach the orange rescue zone first.");
        }
        private void CompleteRescue()
        {
            carryingVictim=false;ClearEmergencyEffects();rescues++;reputation+=20;score+=350;health=Mathf.Min(maxHealth,health+25);
            if(rescueVictim!=null)Destroy(rescueVictim.gameObject);rescueVictim=null;Destroy(rescueMarker);Destroy(safeMarker);
            nextRescue=Time.time+15;PowerMessage("RESCUE COMPLETE • +20 reputation");PlaySound(rewardSound);Save();
        }
        private void PowerMessage(string s){powerStatus=s;powerStatusUntil=Time.time+4;}
        private string HeroWorldStatus()
        {
            if(Time.time<powerStatusUntil)return powerStatus;
            if(carryingVictim)return $"Deliver civilian: {Mathf.RoundToInt(Vector3.Distance(hero.position,safePoint))}m | REP {reputation}";
            if(rescueVictim!=null)return $"Rescue: {Mathf.RoundToInt(Vector3.Distance(hero.position,rescuePoint))}m | REP {reputation}";
            return $"City patrol | Rescues {rescues} | REP {reputation}"+MissionStatus();
        }
        private void OpenPowersMenu()
        {
            if(gameMenu!=null){CloseGameMenu();return;}paused=true;ResetTouch();ascend=descend=sprint=false;MakeMenu("SUPER POWERS");
            MenuChoice("HEAT VISION",132,()=>{CloseGameMenu();Attack(true);});
            MenuChoice("SHOCKWAVE",67,()=>{CloseGameMenu();SuperPower(false);});
            MenuChoice("FREEZE BREATH",2,()=>{CloseGameMenu();SuperPower(true);});
            MenuChoice(heldVehicle==null?"LIFT VEHICLE":"THROW VEHICLE",-63,()=>{CloseGameMenu();VehiclePower();});
            MenuChoice("SENSES / FLIGHT",-128,OpenSenseMenu);
            MenuChoice("BACK",-198,CloseGameMenu);
        }
        private void DrawHeatRay(Vector3 a,Vector3 b)
        {
            var o=new GameObject("Heat vision ray");var line=o.AddComponent<LineRenderer>();line.positionCount=2;line.SetPosition(0,a);line.SetPosition(1,b);line.startWidth=.045f;line.endWidth=.075f;line.sharedMaterial=CheckpointMaterial();line.startColor=new Color(1,.14f,.025f);line.endColor=new Color(1,.6f,.08f);Destroy(o,.16f);
        }
        private void SuperPower(bool freeze)
        {
            if(civilianMode||drivenCar!=null)return;
            if(superCooldown>0){PowerMessage("Power recharging");return;}superCooldown=freeze?4:3;attackAnim=.4f;
            var center=hero.position+Vector3.up;var aim=cameraRig.forward;
            for(int i=enemies.Count-1;i>=0;i--)
            {
                var e=enemies[i];var delta=e.obj.transform.position+Vector3.up-center;float range=freeze?16:8;
                if(delta.magnitude>range||(freeze&&Vector3.Dot(aim,delta.normalized)<.55f))continue;
                if(Physics.Linecast(center+delta.normalized*.6f,e.obj.transform.position+Vector3.up,out var hit)&&hit.collider.gameObject!=e.obj)continue;
                if(!freeze)e.knockback=delta.normalized*18+Vector3.up*3;
                e.hitTimer=freeze?5:2;e.frozenUntil=Time.time+(freeze?4f:.6f);e.hp-=freeze?22:75;
                ImpactFlash(e.obj.transform.position+Vector3.up,freeze);
                if(e.hp<=0){enemyAnimators.Remove(e.obj.GetInstanceID());Destroy(e.obj);enemies.RemoveAt(i);score+=100;}
            }
            FreezeOrPushTraffic(center,aim,freeze);
            for(int i=0;i<10;i++)ImpactFlash(center+(freeze?aim*2:Vector3.zero)+Quaternion.Euler(0,i*36,0)*Vector3.forward*(freeze?1:4),freeze);
            PlaySound(freeze?beamSound:punchSound);PowerMessage(freeze?"FREEZE BREATH":"SUPER SHOCKWAVE");
        }
        private void VehiclePower()
        {
            if(civilianMode||drivenCar!=null)return;
            if(heldVehicle!=null)
            {
                if(thrownVehicle!=null){PowerMessage("Previous vehicle is still moving.");return;}
                thrownVehicle=heldVehicle;heldVehicle=null;throwVelocity=cameraRig.forward*35+Vector3.up*3;throwLife=2;PowerMessage("Vehicle thrown");return;
            }
            Transform nearest=null;float best=6;
            foreach(var car in streetCars){if(car.obj==null||car.obj==thrownVehicle)continue;float d=Vector3.Distance(hero.position,car.obj.position);if(d<best){best=d;nearest=car.obj;}}
            if(nearest==null){PowerMessage("Move close to a vehicle first.");return;}heldVehicle=nearest;PowerMessage("Vehicle lifted. Choose THROW VEHICLE.");
        }
        private void TickHeroWorld(float dt)
        {
            superCooldown=Mathf.Max(0,superCooldown-dt);
            if(rescueVictim==null&&Time.time>=nextRescue)SpawnRescue();
            if(carryingVictim&&rescueVictim!=null)
            {
                rescueVictim.position=hero.position+hero.right*.85f+Vector3.up*.45f;rescueVictim.rotation=hero.rotation;
                if(Vector3.Distance(hero.position,safePoint)<3.5f&&!flying)CompleteRescue();
            }
            if(heldVehicle!=null){heldVehicle.position=Vector3.Lerp(heldVehicle.position,hero.position+Vector3.up*2.7f+hero.forward*.65f,1-Mathf.Exp(-16*dt));heldVehicle.rotation=hero.rotation;}
            if(thrownVehicle!=null)
            {
                throwLife-=dt;throwVelocity+=Vector3.down*14*dt;Vector3 d=throwVelocity*dt;
                bool collision=Physics.SphereCast(thrownVehicle.position,.7f,d.normalized,out var hit,d.magnitude);
                thrownVehicle.position+=d;thrownVehicle.Rotate(20*dt,0,65*dt);
                if(collision||throwLife<=0||thrownVehicle.position.y<.3f)
                {
                    var p=thrownVehicle.position;ImpactFlash(p,false);
                    for(int i=enemies.Count-1;i>=0;i--){var e=enemies[i];if(Vector3.Distance(e.obj.transform.position,p)>5)continue;e.hp-=85;if(e.hp<=0){enemyAnimators.Remove(e.obj.GetInstanceID());Destroy(e.obj);enemies.RemoveAt(i);score+=100;}}
                    MarkVehicleDamaged(thrownVehicle);thrownVehicle=null;
                }
            }
        }
    }
}
