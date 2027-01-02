using System;
using System.Collections.Generic;
using UnityEngine;

// Nearby scenery traffic and jurisdiction responders; routes are independent from hero missions.
// No simulated timetables. Rail is the checked Williamsburg bridge corridor only.
public sealed class LivingCityTransport : MonoBehaviour
{
    [Serializable] sealed class RoutePack {public int version;public Route[] routes;}
    [Serializable] sealed class Route {public string kind,name;public float[] points;}
    sealed class Path
    {
        public readonly Vector3[] p;public readonly float[] lengths;public readonly float total;public readonly bool loop;
        public Path(Vector3[] a,bool closed){p=a;loop=closed;lengths=new float[a.Length+(closed?1:0)];for(int i=1;i<lengths.Length;i++)lengths[i]=lengths[i-1]+Vector3.Distance(a[i-1],a[i%a.Length]);total=lengths[lengths.Length-1];}
        public Vector3 At(float d,out Vector3 heading)
        {
            d=loop?Mathf.Repeat(d,total):Mathf.Clamp(d,0,total);
            int lo=0,hi=lengths.Length-1;while(hi-lo>1){int mid=(lo+hi)/2;if(lengths[mid]<=d)lo=mid;else hi=mid;}
            var a=p[lo%p.Length];var b=p[(lo+1)%p.Length];heading=(b-a).normalized;return Vector3.Lerp(a,b,(d-lengths[lo])/Mathf.Max(.001f,lengths[lo+1]-lengths[lo]));
        }
    }
    sealed class Carrier {public Transform t,rotor,passenger;public RecoveredPedestrian rider;public string passengerPose;public Path path;public float phase,speed,offset;public string kind;public PeakFloatingCarrier physical;}
    sealed class Unit {public Transform t;public EmergencyVehicleVisual visual;public CityInteractable actor;public Path path;public float distance,nextPath,expires;public bool police;public Vector3 target;public float speed,now;}
    readonly List<Carrier> carriers=new List<Carrier>();readonly List<Unit> units=new List<Unit>();
    readonly List<PeakRailSection> rails=new List<PeakRailSection>();readonly List<Material> localMaterials=new List<Material>();
    public int RailSectionCount=>rails.Count;
    public int BrokenRailCount{get{int n=0;foreach(var r in rails)if(r.Broken)n++;return n;}}
    public int BalloonCount{get{int n=0;foreach(var c in carriers)if(c.kind=="Balloon")n++;return n;}}
    CityLife life;PeakPlayer player;float wantedUntil,lastCrime,lastResponse,nextPolice,nextEmergency;Vector3 crime,emergency;bool fire;int serial,quality=2;bool lastMission;
    public int ActivePolice{get{int n=0;foreach(var u in units)if(u.police&&u.t.gameObject.activeSelf)n++;return n;}}
    public int ActiveEmergency{get{int n=0;foreach(var u in units)if(!u.police&&u.t.gameObject.activeSelf)n++;return n;}}
    public int ActiveFire{get{int n=0;foreach(var u in units)if(u.visual.Kind==EmergencyVehicleVisual.Service.Fire&&u.t.gameObject.activeSelf)n++;return n;}}
    public int ActiveAmbulance{get{int n=0;foreach(var u in units)if(u.visual.Kind==EmergencyVehicleVisual.Service.Ambulance&&u.t.gameObject.activeSelf)n++;return n;}}
    // Civilian traffic yields to a currently moving responder coming up from behind
    // or entering a nearby crossing. This is a bounded speed adjustment, not
    // an automatic attack or a new mission.
    public float YieldMultiplier(Vector3 at,Vector3 laneForward)
    {
        laneForward=Vector3.ProjectOnPlane(laneForward,Vector3.up).normalized;float result=1;
        foreach(var u in units)
        {
            if(!u.t.gameObject.activeSelf||u.path==null||u.now<1||!u.actor||u.actor.Detached||u.actor.Frozen)continue;
            Vector3 to=Vector3.ProjectOnPlane(at-u.t.position,Vector3.up),f=Vector3.ProjectOnPlane(u.t.forward,Vector3.up).normalized;
            float distance=to.magnitude;
            if(distance<.15f||distance>24||Mathf.Abs(at.y-u.t.position.y)>3)continue;
            float approach=Vector3.Dot(to/distance,f);
            if(approach<.32f)continue;
            float lateral=(to-f*Vector3.Dot(to,f)).magnitude;
            bool sameRoad=Vector3.Dot(f,laneForward)>.65f&&lateral<4.6f;
            bool crossing=distance<12&&lateral<6&&Mathf.Abs(Vector3.Dot(f,laneForward))<.85f;
            if(sameRoad||crossing)result=Mathf.Min(result,Mathf.Lerp(.18f,1,Mathf.InverseLerp(3,sameRoad?24:12,distance)));
        }
        return result;
    }
    public float ResponderForwardGap(Vector3 at,Vector3 heading,float front,float halfWidth,Transform ignore)
    {
        float gap=float.PositiveInfinity;
        foreach(var u in units)
        {
            if(u.t==ignore||!u.t.gameObject.activeSelf||u.actor.Detached||u.actor.VisualDestroyed||(u.t.position-at).sqrMagnitude>42*42)continue;
            var center=u.t.TransformPoint(u.visual.ColliderCenter);
            gap=Mathf.Min(gap,CityLife.VehicleForwardGap(at,heading,front,halfWidth,center,u.t.forward,u.visual.ColliderSize.z,u.visual.ColliderSize.x*.5f));
        }
        return gap;
    }
    public int ActiveCarriers{get{int n=0;foreach(var c in carriers)if(c.t.gameObject.activeSelf)n++;return n;}}
    public void SetQuality(int tier){quality=Mathf.Clamp(tier,0,2);}
    public int CarrierCount=>carriers.Count-BalloonCount;
    public void CollectAudioCarriers(List<PeakFoley.VehicleSample> results,Vector3 listener,float radius)
    {
        float r2=radius*radius;
        foreach(var c in carriers)if(c.t.gameObject.activeSelf&&(c.t.position-listener).sqrMagnitude<=r2)
            if(c.physical==null||!c.physical.IsWreck)results.Add(new PeakFoley.VehicleSample(c.t.GetInstanceID(),c.t.position,c.physical&&c.physical.Actor.Detached?c.physical.Actor.Speed:c.speed,c.kind));
        foreach(var u in units)if(u.t.gameObject.activeSelf&&u.path!=null&&(u.t.position-listener).sqrMagnitude<=r2)
            results.Add(new PeakFoley.VehicleSample(u.t.GetInstanceID(),u.t.position,u.actor&&u.actor.Detached?u.actor.Speed:u.now,u.police?"Police":"Emergency"));
    }
    public int WantedLevel=>Time.time<wantedUntil?(wantedUntil-Time.time>30?2:1):0;
    public string Status=>WantedLevel>0?"Police pursuit  "+WantedLevel:ActiveEmergency>0?"Emergency services responding":"";
    public void Begin(CityLife owner,PeakPlayer p)
    {
        life=owner;player=p;var data=Resources.Load<TextAsset>("NYC/transport_routes");if(data)
        {
            var routes=JsonUtility.FromJson<RoutePack>(data.text);
            if(routes!=null&&routes.version==1&&routes.routes!=null)
                foreach(var r in routes.routes)BuildRoute(r);
        }
        // Slow scenic balloon loops. Heights avoid buildings in the authored harbor corridors.
        var balloonRoute=new Path(new[]{new Vector3(-3800,235,-4000),new Vector3(-2800,265,-6500),new Vector3(-4750,255,-7350),new Vector3(-5900,230,-4800)},true);
        MakeCarrier("HotAirBalloon","Balloon",balloonRoute,6.0f,0,balloonRoute.total*.16f);
        MakeCarrier("HotAirBalloon","Balloon",balloonRoute,5.8f,0,balloonRoute.total*.67f);
        MakeUnit("Original_Police",true,false);MakeUnit("Original_Police",true,false);
        MakeUnit("Original_Van",false,false);MakeUnit("Original_Truck",false,true);
        Debug.Log("PeakTransport: READY carriers="+carriers.Count+" responders="+units.Count+" routes use checked water/bridge and scenic air corridors");
    }
    public void ReportCrime(Vector3 at,float severity)
    {
        if(severity<=0)return;
        crime=at;lastCrime=Time.time;wantedUntil=Mathf.Max(wantedUntil,Time.time+Mathf.Lerp(16,45,Mathf.Clamp01(severity/100)));
        // Spawn/route on Update; physical actions are not reported to any external service.
    }
    public void ReportEmergency(Vector3 at,bool fireResponse=false)
    {
        emergency=at;fire=fireResponse;lastResponse=Time.time;nextEmergency=Mathf.Min(nextEmergency,Time.time);
    }
    void BuildRoute(Route r)
    {
        if(r.points==null||r.points.Length<6||r.points.Length%3!=0)return;
        var points=new Vector3[r.points.Length/3];for(int i=0;i<points.Length;i++)points[i]=new Vector3(r.points[3*i],r.points[3*i+1],r.points[3*i+2]);
        bool air=r.kind=="Helicopter"||r.kind=="Airliner"||r.kind=="Biplane";var route=new Path(points,air);if(route.total<60)return;
        if(r.kind=="Train"){for(int i=0;i<3;i++)MakeCarrier("Train",r.kind,route,15,18.4f*i,route.total*.44f);MakeRails(route);}
        else if(r.kind=="Boat"){MakeCarrier("SpeedBoat","Boat",route,11,0,route.total*.27f);MakeCarrier("SportBoat","Boat",route,8,0,route.total*.71f);MakeCarrier("JetSki","Boat",route,14,0,route.total*.5f);}
        else if(air)MakeCarrier(r.kind,r.kind,route,r.kind=="Airliner"?105:r.kind=="Biplane"?38:48,0,route.total*.25f);
    }
    void MakeCarrier(string name,string kind,Path route,float speed,float offset,float phase)
    {
        GameObject o;
        if(kind=="Balloon")
        {
            if(!PeakLandmarkMeshes.Get(497))return;
            o=new GameObject("Original hot air balloon");o.transform.SetParent(transform,false);
            var shader=Shader.Find("Standard");if(!shader){Destroy(o);return;}
            var mat=new Material(shader){name="New balloon fabric palette",color=phase>route.total*.5f?new Color(.13f,.43f,.72f):new Color(.83f,.22f,.10f)};mat.SetFloat("_Glossiness",.12f);localMaterials.Add(mat);
            PeakLandmarkMeshes.Visual("Original 0.72 balloon low mesh #497",o.transform,497,mat,new Vector3(0,20.9f,0),new Vector3(31.9f,41.8f,31.9f));
        }else{var prefab=Resources.Load<GameObject>("Environment/RecoveredTransport/Original_"+name);if(!prefab)return;o=Instantiate(prefab,transform);}
        o.name="Ambient "+name;Transform rotor=null;
        PeakFloatingCarrier physical=null;
        if(kind=="Boat"||kind=="Balloon")
        {
            var renderers=o.GetComponentsInChildren<Renderer>(true);
            if(renderers.Length>0)
            {
                Bounds bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
                var collider=o.AddComponent<BoxCollider>();collider.center=o.transform.InverseTransformPoint(bounds.center);collider.size=Vector3.Max(Vector3.one*.35f,bounds.size*.94f);
                var actor=CityInteractable.Attach(o,CityInteractable.Kind.Vehicle,collider,o.name);
                physical=o.AddComponent<PeakFloatingCarrier>();physical.Begin(actor,collider,kind=="Boat");
            }
        }
        foreach(var t in o.GetComponentsInChildren<Transform>(true))if(t.name=="Main_Rotor"||t.name=="Propeller")rotor=t;
        Transform passenger=null;RecoveredPedestrian rider=null;string passengerPose=null;
        if(kind=="Boat")
        {
            // Original passenger clips are constant seated poses. Place the actor on the reconstructed hull seat, not a walking animation.
            var seat=new GameObject("Recovered passenger seat").transform;seat.SetParent(o.transform,false);
            seat.localPosition=name=="JetSki"?new Vector3(0,.8f,0):name=="SpeedBoat"?new Vector3(.36f,.8f,-1.5f):new Vector3(.45f,.65f,-.8f);
            var ped=RecoveredPedestrian.TryCreate(carriers.Count%10,seat,1.68f);passengerPose=name=="JetSki"?"jetski":name=="SpeedBoat"?"speedboat":"sportboat";
            if(ped&&ped.SetPassengerPose(passengerPose)){passenger=seat;rider=ped;seat.gameObject.SetActive(false);}
            else Destroy(seat.gameObject);
        }
        carriers.Add(new Carrier{t=o.transform,path=route,speed=speed,offset=offset,phase=phase,kind=kind,rotor=rotor,passenger=passenger,rider=rider,passengerPose=passengerPose,physical=physical});o.SetActive(false);
    }
    void MakeRails(Path route)
    {
        var shader=Shader.Find("Standard");if(!shader)return;
        var m=new Material(shader){name="Rail steel",color=new Color(.40f,.43f,.45f)};m.SetFloat("_Metallic",.55f);localMaterials.Add(m);
        // At most 128 portions of the real checked bridge corridor; no new bridge geometry.
        // Preserve the actual route points, group only adjacent nearly straight samples.
        int step=Mathf.Max(1,Mathf.CeilToInt((route.p.Length-1)/128f));
        for(int i=0;i<route.p.Length-1;i+=step)
        {
            int j=Mathf.Min(route.p.Length-1,i+step);var a=route.p[i];var b=route.p[j];if(Vector3.Distance(a,b)<.2f)continue;
            var o=new GameObject("Breakable checked railway "+i);o.transform.SetParent(transform,false);
            var section=o.AddComponent<PeakRailSection>();section.Begin((route.lengths[i]+route.lengths[j])*.5f,a,b,m);rails.Add(section);o.SetActive(false);
        }
    }
    bool RailBlocked(Carrier c,float d,bool forward)
    {
        foreach(var r in rails)if(r.Broken)
        {
            float gap=(r.Distance-d)*(forward?1:-1);
            if(gap>=-46&&gap<26)return true;
        }
        return false;
    }
    void MakeUnit(string model,bool police,bool fireTruck)
    {
        var root=new GameObject(police?"City police cruiser":fireTruck?"City fire response":"City ambulance response").transform;root.SetParent(transform,false);
        var visual=root.gameObject.AddComponent<EmergencyVehicleVisual>();
        if(!visual.Build(police?EmergencyVehicleVisual.Service.Police:fireTruck?EmergencyVehicleVisual.Service.Fire:EmergencyVehicleVisual.Service.Ambulance,model)){Destroy(root.gameObject);return;}
        var collider=root.gameObject.AddComponent<BoxCollider>();collider.center=visual.ColliderCenter;collider.size=visual.ColliderSize*.96f;
        var actor=CityInteractable.Attach(root.gameObject,CityInteractable.Kind.Vehicle,collider,root.name);
        // Route-following remains peaceful by default and respects an actor being held or damaged.
        var unit=new Unit{t=root,visual=visual,actor=actor,police=police,speed=police?20:fireTruck?14.5f:16};units.Add(unit);root.gameObject.SetActive(false);
    }
    void Update()
    {
        if(!player||!player.View)return;
        bool paused=Time.timeScale<=0;foreach(var u in units)if(u.visual&&u.t.gameObject.activeSelf)u.visual.SetPaused(paused);
        if(Time.deltaTime<=0)return;
        var p=player.transform.position;
        var mission=CityGame.Instance?.Missions;bool hasMission=mission&&mission.Active;
        if(hasMission&&!lastMission&&mission.CurrentKind!=SideMissionDirector.MissionKind.Pursuit)ReportEmergency(mission.Target.transform.position,mission.CurrentKind==SideMissionDirector.MissionKind.ClearDebris);
        lastMission=hasMission;
        foreach(var r in rails){bool trainClose=false;foreach(var car in carriers)if(car.kind=="Train"&&car.t.gameObject.activeSelf&&(car.t.position-r.transform.position).sqrMagnitude<9*9){trainClose=true;break;}r.Tick(p,trainClose);}
        foreach(var c in carriers)
        {
            if(c.physical&&c.physical.Actor.Detached)
            {
                if(c.physical.Actor.IsHeld){c.physical.RouteWake(false);if(c.passenger)c.passenger.gameObject.SetActive(false);continue;}
                if(!c.physical.MayReturn(p)){c.physical.RouteWake(false);if(c.passenger)c.passenger.gameObject.SetActive(false);continue;}
                c.physical.ResetRoute();c.t.gameObject.SetActive(false);
            }
            if(c.physical&&c.physical.Actor.Frozen){c.physical.RouteWake(false);continue;}
            float previous=c.phase;c.phase+=Time.deltaTime*c.speed;float d;bool forward=true;
            if(c.path.loop)d=Mathf.Repeat(c.phase,c.path.total);
            else{float v=Mathf.Repeat(c.phase,c.path.total*2);forward=v<c.path.total;d=forward?v:c.path.total*2-v;}
            d+=forward?-c.offset:c.offset;
            if(c.kind=="Train"&&RailBlocked(c,d+(forward?c.offset:-c.offset),forward)){c.phase=previous;float v=Mathf.Repeat(previous,c.path.total*2);forward=v<c.path.total;d=(forward?v:c.path.total*2-v)+(forward?-c.offset:c.offset);}
            bool inRange=c.path.loop||(d>5&&d<c.path.total-5);var pos=c.path.At(d,out Vector3 dir);if(!forward)dir=-dir;
            if(c.kind=="Boat")pos.y+=Mathf.Sin(Time.time*1.8f+c.phase*.12f)*.12f;
            if(c.kind=="Balloon")pos.y+=Mathf.Sin(Time.time*.30f+c.phase*.002f)*4f;
            float radius=c.path.loop?(quality==0?2500:quality==1?3800:5500):(quality==0?1000:quality==1?1600:2200);bool on=inRange&&(pos-p).sqrMagnitude<radius*radius;
            if(c.t.gameObject.activeSelf!=on)c.t.gameObject.SetActive(on);if(!on)continue;
            var orientation=Quaternion.LookRotation(dir.sqrMagnitude>.01f?dir:Vector3.forward);
            if(c.kind=="Boat")orientation*=Quaternion.Euler(Mathf.Sin(Time.time*1.7f+c.phase)*2,0,Mathf.Cos(Time.time*1.3f+c.phase)*3.5f);
            if(c.kind=="Balloon")orientation=Quaternion.Euler(0,Time.time*1.5f,Mathf.Sin(Time.time*.38f)*1.4f);
            c.t.SetPositionAndRotation(pos,orientation);
            if(c.physical){c.physical.IgnoreFloor();c.physical.RouteWake(c.kind=="Boat"&&(pos-p).sqrMagnitude<200*200);}
            if(c.rotor)c.rotor.Rotate(c.kind=="Biplane"?Vector3.forward:Vector3.up,Time.deltaTime*1300,Space.Self);
            if(c.passenger){bool near=(pos-p).sqrMagnitude<(quality==0?55*55:quality==1?90*90:130*130);if(c.passenger.gameObject.activeSelf!=near)c.passenger.gameObject.SetActive(near);if(near&&c.rider&&(!c.rider.PassengerPose||c.rider.CurrentAction!=c.passengerPose)&&!c.rider.SetPassengerPose(c.passengerPose))c.passenger.gameObject.SetActive(false);}
        }
        if(Time.time<wantedUntil&&Time.time>=nextPolice&&p.y<100&&(quality>0||ActivePolice==0)){nextPolice=Time.time+5;var u=units.Find(x=>x.police&&!x.t.gameObject.activeSelf);if(u!=null)Activate(u,p);}
        if(lastResponse>0&&Time.time-lastResponse<20&&Time.time>=nextEmergency)
        {nextEmergency=Time.time+12;var kind=fire?EmergencyVehicleVisual.Service.Fire:EmergencyVehicleVisual.Service.Ambulance;var u=units.Find(x=>!x.t.gameObject.activeSelf&&x.visual.Kind==kind);if(u!=null)Activate(u,emergency);}
        foreach(var u in units)
        {
            if(!u.t.gameObject.activeSelf)continue;
            if(u.actor&&u.actor.IsHeld){u.now=0;u.visual.SignalsAt(Time.time,false,0,p,0,true);continue;}
            if(Time.time>=u.expires||(u.police&&Time.time>=wantedUntil)||(u.t.position-p).sqrMagnitude>650*650||(u.actor&&u.actor.CanRecycle)){u.t.gameObject.SetActive(false);continue;}
            if(u.actor&&(u.actor.Detached||u.actor.Frozen))
            {
                u.now=0;u.visual.SignalsAt(Time.time,false,0,p,0,true);continue;
            }
            Vector3 target=u.police?p:u.target;
            if(u.police&&Time.time>=u.nextPath){u.nextPath=Time.time+4;RefreshRoute(u,target,true);}
            if(u.path==null)continue;
            u.path.At(u.distance,out Vector3 heading);u.path.At(Mathf.Min(u.path.total,u.distance+10),out Vector3 ahead);
            float bend=Vector3.Angle(heading,ahead),remaining=Mathf.Max(0,u.path.total-u.distance);
            float wanted=u.speed*Mathf.Lerp(1,.32f,Mathf.InverseLerp(10,100,bend));
            wanted=Mathf.Min(wanted,Mathf.Sqrt(2*4.5f*remaining));if(remaining<.16f)wanted=0;
            float front=u.visual.ColliderSize.z*.5f+u.visual.ColliderCenter.z,halfWidth=u.visual.ColliderSize.x*.5f;
            float gap=Mathf.Min(life.CivilianForwardGap(u.t.position,heading,front,halfWidth),
                ResponderForwardGap(u.t.position,heading,front,halfWidth,u.t));
            if(!float.IsPositiveInfinity(gap))wanted=Mathf.Min(wanted,PeakTrafficPolicy.StopSpeed(Mathf.Max(0,gap-1.0f)));
            float old=u.now;u.now=Mathf.MoveTowards(u.now,wanted,(wanted>old?4.4f:6.2f)*Time.deltaTime);
            float advance=Mathf.Min(Time.deltaTime*u.now,Mathf.Max(0,gap-.65f));u.now=Mathf.Min(u.now,advance/Time.deltaTime);
            u.distance=Mathf.Min(u.path.total,u.distance+advance);
            var pos=u.path.At(u.distance,out Vector3 dir);
            u.t.SetPositionAndRotation(pos,Quaternion.Slerp(u.t.rotation,Quaternion.LookRotation(dir.sqrMagnitude>.01f?dir:Vector3.forward),1-Mathf.Exp(-7*Time.deltaTime)));
            if(u.distance>=u.path.total-.16f)u.nextPath=Mathf.Min(u.nextPath,Time.time+1);
            u.visual.SignalsAt(Time.time,u.now>.6f&&remaining>.16f,u.now,p,quality,wanted<old-.12f||u.now<.1f);
        }
    }
    void Activate(Unit unit,Vector3 target)
    {
        if(!RefreshRoute(unit,target,false))return;unit.target=target;unit.expires=Time.time+(unit.police?50:55);unit.nextPath=Time.time+4;
        unit.actor?.ResetForPool();unit.now=3.0f;
        unit.t.position=unit.path.At(0,out Vector3 dir);unit.t.rotation=Quaternion.LookRotation(dir);unit.t.gameObject.SetActive(true);unit.visual.SetPaused(false);
    }
    bool RefreshRoute(Unit u,Vector3 target,bool existing)
    {
        if(!life.TryResponderPath(target,existing?(Vector3?)u.t.position:null,out Vector3[] points))return false;
        if(points.Length<2)return false;u.path=new Path(points,false);u.distance=0;return true;
    }
void OnDestroy(){foreach(var m in localMaterials)if(m)Destroy(m);}
#if PEAK_AUTOTEST
    public bool TestCarrier(string kind,out CityInteractable actor,out PeakFloatingCarrier physical,out Vector3 point)
    {
        foreach(var c in carriers)if(c.kind==kind&&c.physical){actor=c.physical.Actor;physical=c.physical;float phase=c.path.loop?Mathf.Repeat(c.phase,c.path.total):Mathf.Repeat(c.phase,c.path.total*2);bool forward=phase<c.path.total;point=c.path.At((forward?phase:c.path.total*2-phase)+(forward?-c.offset:c.offset),out _);return true;}
        actor=null;physical=null;point=Vector3.zero;return false;
    }
    public PeakRailSection TestRail()=>rails.Count>2?rails[rails.Count/2]:null;
    public bool TestRailStops(PeakRailSection r)
    {
        var train=carriers.Find(c=>c.kind=="Train");return r&&r.Broken&&train!=null&&RailBlocked(train,r.Distance-15,true)&&RailBlocked(train,r.Distance+15,false)&&!RailBlocked(train,r.Distance-100,true);
    }

    public bool TestResponderFleet()
    {
        float straight=CityLife.VehicleForwardGap(Vector3.zero,Vector3.forward,2,1,new Vector3(0,0,8),Vector3.forward,4,1);
        float crossing=CityLife.VehicleForwardGap(Vector3.zero,Vector3.forward,2,1,new Vector3(0,0,6),Vector3.right,4,1);
        if(Mathf.Abs(straight-4)>.01f||Mathf.Abs(crossing-3)>.01f||
           !float.IsPositiveInfinity(CityLife.VehicleForwardGap(Vector3.zero,Vector3.forward,2,1,new Vector3(4,0,8),Vector3.forward,4,1))||
           !float.IsPositiveInfinity(CityLife.VehicleForwardGap(Vector3.zero,Vector3.forward,2,1,new Vector3(0,0,-8),Vector3.forward,4,1)))return false;
        int police=0,ambulance=0,fireEngine=0;
        foreach(var u in units)
        {
            if(!u.visual||!u.visual.TestHardware()||!u.actor||!u.t.GetComponent<BoxCollider>())return false;
            if(u.visual.Kind==EmergencyVehicleVisual.Service.Police)police++;
            else if(u.visual.Kind==EmergencyVehicleVisual.Service.Ambulance)ambulance++;
            else fireEngine++;
        }
        return police==2&&ambulance==1&&fireEngine==1;
    }
    public bool TestActiveResponder(EmergencyVehicleVisual.Service service,out Vector3 position,out Vector3 forward)
    {
        foreach(var u in units)
            if(u.t.gameObject.activeSelf&&u.visual.Kind==service&&u.path!=null&&u.path.p.Length>=2&&u.distance>=0&&u.distance<=u.path.total)
            {position=u.t.position;forward=u.t.forward;return true;}
        position=forward=Vector3.zero;return false;
    }
    public bool TestResponderYield()
    {
        foreach(var u in units)if(u.now>1&&u.path!=null&&u.t.gameObject.activeSelf&&u.actor&&!u.actor.Detached)
        {
            var f=u.t.forward;var ahead=u.t.position+f*5;var above=u.t.position+Vector3.up*100;
            if(YieldMultiplier(ahead,f)<.6f&&YieldMultiplier(above,f)>.99f)return true;
        }
        return false;
    }
#endif

}
