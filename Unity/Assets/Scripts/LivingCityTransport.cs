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
    sealed class Carrier {public Transform t,rotor,passenger;public RecoveredPedestrian rider;public string passengerPose;public Path path;public float phase,speed,offset;public string kind;}
    sealed class Unit {public Transform t;public Renderer red,blue;public Path path;public float distance,nextPath,expires;public bool police;public Vector3 target;public float speed;}
    readonly List<Carrier> carriers=new List<Carrier>();readonly List<Unit> units=new List<Unit>();
    CityLife life;PeakPlayer player;float wantedUntil,lastCrime,lastResponse,nextPolice,nextEmergency;Vector3 crime,emergency;bool fire;int serial,quality=2;bool lastMission;
    public int ActivePolice{get{int n=0;foreach(var u in units)if(u.police&&u.t.gameObject.activeSelf)n++;return n;}}
    public int ActiveEmergency{get{int n=0;foreach(var u in units)if(!u.police&&u.t.gameObject.activeSelf)n++;return n;}}
    public int ActiveCarriers{get{int n=0;foreach(var c in carriers)if(c.t.gameObject.activeSelf)n++;return n;}}
    public void SetQuality(int tier){quality=Mathf.Clamp(tier,0,2);}
    public int CarrierCount=>carriers.Count;
    public void CollectAudioCarriers(List<PeakFoley.VehicleSample> results,Vector3 listener,float radius)
    {
        float r2=radius*radius;
        foreach(var c in carriers)if(c.t.gameObject.activeSelf&&(c.t.position-listener).sqrMagnitude<=r2)
            results.Add(new PeakFoley.VehicleSample(c.t.GetInstanceID(),c.t.position,c.speed,c.kind));
        foreach(var u in units)if(u.t.gameObject.activeSelf&&u.path!=null&&(u.t.position-listener).sqrMagnitude<=r2)
            results.Add(new PeakFoley.VehicleSample(u.t.GetInstanceID(),u.t.position,u.distance>=u.path.total-.1f?0:u.speed,u.police?"Police":"Emergency"));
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
        if(r.kind=="Train"){for(int i=0;i<3;i++)MakeCarrier("Train",r.kind,route,15,18.4f*i,route.total*.44f);MakeRails(points);}
        else if(r.kind=="Boat"){MakeCarrier("SpeedBoat","Boat",route,11,0,route.total*.27f);MakeCarrier("SportBoat","Boat",route,8,0,route.total*.71f);MakeCarrier("JetSki","Boat",route,14,0,route.total*.5f);}
        else if(air)MakeCarrier(r.kind,r.kind,route,r.kind=="Airliner"?105:r.kind=="Biplane"?38:48,0,route.total*.25f);
    }
    void MakeCarrier(string name,string kind,Path route,float speed,float offset,float phase)
    {
        var prefab=Resources.Load<GameObject>("Environment/RecoveredTransport/Original_"+name);if(!prefab)return;
        var o=Instantiate(prefab,transform);o.name="Ambient "+name;Transform rotor=null;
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
        carriers.Add(new Carrier{t=o.transform,path=route,speed=speed,offset=offset,phase=phase,kind=kind,rotor=rotor,passenger=passenger,rider=rider,passengerPose=passengerPose});o.SetActive(false);
    }
    void MakeRails(Vector3[] pts)
    {
        var shader=Shader.Find("Sprites/Default");if(!shader)return;
        var m=new Material(shader){color=new Color(.45f,.45f,.46f)};
        for(int side=-1;side<=1;side+=2)
        {
            var go=new GameObject("Bridge rail");go.transform.SetParent(transform,false);var line=go.AddComponent<LineRenderer>();line.useWorldSpace=true;line.sharedMaterial=m;line.positionCount=pts.Length;line.widthMultiplier=.09f;line.numCapVertices=0;
            line.startColor=line.endColor=new Color(.45f,.45f,.46f);
            for(int i=0;i<pts.Length;i++){var f=(pts[Mathf.Min(i+1,pts.Length-1)]-pts[Mathf.Max(i-1,0)]).normalized;line.SetPosition(i,pts[i]+Vector3.Cross(Vector3.up,f)*side*.76f);}
        }
    }
    void MakeUnit(string model,bool police,bool fireTruck)
    {
        var src=Resources.Load<GameObject>("Environment/RecoveredVehicles/"+model);if(!src)return;
        var root=new GameObject(police?"City police cruiser":fireTruck?"City fire response":"City ambulance response").transform;root.SetParent(transform,false);
        var car=Instantiate(src,root);foreach(var c in car.GetComponentsInChildren<Collider>())c.enabled=false;
        var renderers=car.GetComponentsInChildren<Renderer>();if(renderers.Length==0){Destroy(root.gameObject);return;}var b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);
        float len=fireTruck?7.1f:5f,k=Mathf.Min(len/Mathf.Max(.1f,b.size.z),2.35f/Mathf.Max(.1f,b.size.x));car.transform.localScale*=k;car.transform.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z)*k;
        if(!police)foreach(var r in renderers){if(r.name.Contains("Wheel"))continue;foreach(var m in r.materials)m.color=fireTruck?new Color(.65f,.06f,.035f):new Color(.88f,.88f,.84f);}
        float roof=b.size.y*k+.09f;var shader=Shader.Find("Standard");
        Renderer LightBar(float x,Color color){var go=GameObject.CreatePrimitive(PrimitiveType.Cube);Destroy(go.GetComponent<Collider>());go.transform.SetParent(root,false);go.transform.localPosition=new Vector3(x,roof,0);go.transform.localScale=new Vector3(.44f,.16f,.22f);var r=go.GetComponent<Renderer>();r.sharedMaterial=new Material(shader){color=color};return r;}
        var red=LightBar(-.28f,Color.red);var blue=LightBar(.28f,police?new Color(.04f,.3f,1):Color.red);
        // Repainted original van/truck are emergency proxies, not exact NYC fleet models.
        var unit=new Unit{t=root,red=red,blue=blue,police=police,speed=police?21:16};units.Add(unit);root.gameObject.SetActive(false);
    }
    void Update()
    {
        if(!player||!player.View||Time.deltaTime<=0)return;
        var p=player.transform.position;
        var mission=CityGame.Instance?.Missions;bool hasMission=mission&&mission.Active;
        if(hasMission&&!lastMission&&mission.CurrentKind!=SideMissionDirector.MissionKind.Pursuit)ReportEmergency(mission.Target.transform.position,mission.CurrentKind==SideMissionDirector.MissionKind.ClearDebris);
        lastMission=hasMission;
        foreach(var c in carriers)
        {
            c.phase+=Time.deltaTime*c.speed;float d;bool forward=true;
            if(c.path.loop)d=Mathf.Repeat(c.phase,c.path.total);
            else{float v=Mathf.Repeat(c.phase,c.path.total*2);forward=v<c.path.total;d=forward?v:c.path.total*2-v;}
            d+=forward?-c.offset:c.offset;bool inRange=c.path.loop||(d>5&&d<c.path.total-5);var pos=c.path.At(d,out Vector3 dir);if(!forward)dir=-dir;
            if(c.kind=="Boat")pos.y+=Mathf.Sin(Time.time*1.8f+c.offset)*.12f;
            float radius=c.path.loop?(quality==0?2500:quality==1?3800:5500):(quality==0?1000:quality==1?1600:2200);bool on=inRange&&(pos-p).sqrMagnitude<radius*radius;
            if(c.t.gameObject.activeSelf!=on)c.t.gameObject.SetActive(on);if(!on)continue;
            c.t.SetPositionAndRotation(pos,Quaternion.LookRotation(dir.sqrMagnitude>.01f?dir:Vector3.forward));
            if(c.rotor)c.rotor.Rotate(c.kind=="Biplane"?Vector3.forward:Vector3.up,Time.deltaTime*1300,Space.Self);
            if(c.passenger){bool near=(pos-p).sqrMagnitude<(quality==0?55*55:quality==1?90*90:130*130);if(c.passenger.gameObject.activeSelf!=near)c.passenger.gameObject.SetActive(near);if(near&&c.rider&&(!c.rider.PassengerPose||c.rider.CurrentAction!=c.passengerPose)&&!c.rider.SetPassengerPose(c.passengerPose))c.passenger.gameObject.SetActive(false);}
        }
        if(Time.time<wantedUntil&&Time.time>=nextPolice&&p.y<100&&(quality>0||ActivePolice==0)){nextPolice=Time.time+5;var u=units.Find(x=>x.police&&!x.t.gameObject.activeSelf);if(u!=null)Activate(u,p);}
        if(lastResponse>0&&Time.time-lastResponse<20&&Time.time>=nextEmergency)
        {nextEmergency=Time.time+12;var u=units.Find(x=>!x.police&&!x.t.gameObject.activeSelf&&(fire?x.t.name.Contains("fire"):x.t.name.Contains("ambulance")));if(u!=null)Activate(u,emergency);}
        foreach(var u in units)
        {
            if(!u.t.gameObject.activeSelf)continue;
            if(Time.time>=u.expires||(u.police&&Time.time>=wantedUntil)||(u.t.position-p).sqrMagnitude>650*650){u.t.gameObject.SetActive(false);continue;}
            Vector3 target=u.police?p:u.target;
            if(u.police&&Time.time>=u.nextPath){u.nextPath=Time.time+4;RefreshRoute(u,target,true);}
            if(u.path==null)continue;u.distance=Mathf.Min(u.path.total,u.distance+Time.deltaTime*u.speed);
            var pos=u.path.At(u.distance,out Vector3 dir);
            u.t.SetPositionAndRotation(pos,Quaternion.Slerp(u.t.rotation,Quaternion.LookRotation(dir.sqrMagnitude>.01f?dir:Vector3.forward),1-Mathf.Exp(-7*Time.deltaTime)));
            if(u.distance>=u.path.total-.1f)u.nextPath=Mathf.Min(u.nextPath,Time.time+1); // arrived: look again soon, never every frame
            bool phase=Mathf.FloorToInt(Time.time*6)%2==0;u.red.enabled=phase;u.blue.enabled=!phase;
        }
    }
    void Activate(Unit unit,Vector3 target)
    {
        if(!RefreshRoute(unit,target,false))return;unit.target=target;unit.expires=Time.time+(unit.police?50:55);unit.nextPath=Time.time+4;
        unit.t.position=unit.path.At(0,out Vector3 dir);unit.t.rotation=Quaternion.LookRotation(dir);unit.t.gameObject.SetActive(true);
    }
    bool RefreshRoute(Unit u,Vector3 target,bool existing)
    {
        if(!life.TryResponderPath(target,existing?(Vector3?)u.t.position:null,out Vector3[] points))return false;
        if(points.Length<2)return false;u.path=new Path(points,false);u.distance=0;return true;
    }
}
