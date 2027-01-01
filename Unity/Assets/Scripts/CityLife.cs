using System.Collections.Generic;
using System.Linq;
using OverPeak.World;
using UnityEngine;

// Traffic and people on the streets that are loaded. They are reused near the hero instead of existing city-wide.
public sealed class CityLife : MonoBehaviour
{
    public struct Lane { public Vector3 a,b; public float width; }
    sealed class Car { public Transform t; public int lane; public float along,speed,now; public bool parked; }
    sealed class Walker { public Transform t; public Animator animator; public int lane; public float along,speed,sign,side; }

    public PeakPlayer player;
    public readonly List<Lane> lanes=new List<Lane>();
    readonly Dictionary<Vector2Int,CityRoad[]> roads=new Dictionary<Vector2Int,CityRoad[]>();
    readonly Dictionary<Vector2Int,List<int>> starts=new Dictionary<Vector2Int,List<int>>(); // lanes by the 4 m cell they start in
    readonly List<Car> cars=new List<Car>(); readonly List<Walker> walkers=new List<Walker>();
    bool changed; float nextCheck; int quality=2;

    public int Cars => cars.Count(c=>c.lane>=0);
    public int People => walkers.Count(w=>w.lane>=0);
    public void Listen(CityStreamer city)
    {
        city.RoadsLoaded+=(id,r)=>{roads[id]=r;changed=true;};city.RoadsUnloaded+=id=>{roads.Remove(id);changed=true;};
    }
    public void SetQuality(int q){quality=q;}

    public void Populate()
    {
        var all=Resources.LoadAll<GameObject>("Environment/Vehicles");var real=all.Where(p=>p.name.StartsWith("HD")).ToArray();if(real.Length>0)all=real;
        for(int i=0;i<68&&all.Length>0;i++)
        {
            var root=new GameObject("Car").transform;root.SetParent(transform,false);
            var model=Instantiate(all[i%all.Length],root,false);var renderers=model.GetComponentsInChildren<Renderer>();
            var b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);
            float k=4.5f/Mathf.Max(b.size.x,b.size.z);model.transform.localScale*=k;model.transform.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z)*k;
            foreach(var c in model.GetComponentsInChildren<Collider>(true))c.enabled=false;
            root.gameObject.SetActive(false);cars.Add(new Car{t=root,lane=-1,speed=8+i%5,parked=i>=40});
        }
        var people=Enumerable.Range(0,3).Select(i=>Resources.Load<GameObject>("RealWorld/Civilian"+i)).Where(p=>p).ToArray();
        for(int i=0;i<30&&people.Length>0;i++)
        {
            var root=new GameObject("Pedestrian").transform;root.SetParent(transform,false);
            var animator=HeroBody.Person(people[i%people.Length],root,1.64f+i%5*.05f).GetComponentInChildren<Animator>();animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.CullCompletely;
            root.gameObject.SetActive(false);walkers.Add(new Walker{t=root,animator=animator,lane=-1,speed=1.15f+i%4*.17f,sign=i%2*2-1,side=i/2%2*2-1});
        }
    }

    static Vector2Int Cell(Vector3 p)=>new Vector2Int(Mathf.RoundToInt(p.x/4),Mathf.RoundToInt(p.z/4));
    // Cars and walkers hold lane numbers, so they are re-pointed whenever the loaded streets change.
    void Rebuild()
    {
        changed=false;var old=lanes.ToArray();lanes.Clear();starts.Clear();var index=new Dictionary<(Vector3,Vector3),int>();
        void Add(Vector3 a,Vector3 b,float width)
        {
            index[(a,b)]=lanes.Count;var c=Cell(a);if(!starts.TryGetValue(c,out var l))starts[c]=l=new List<int>();l.Add(lanes.Count);lanes.Add(new Lane{a=a,b=b,width=width});
        }
        foreach(var tile in roads.Values)foreach(var r in tile)
        {
            if(r.roadClass==4||r.width<5)continue;
            for(int i=1;i<r.points.Length;i++)
            {
                if((r.points[i]-r.points[i-1]).sqrMagnitude<1)continue;
                Add(r.points[i-1],r.points[i],r.width);if(!r.oneWay)Add(r.points[i],r.points[i-1],r.width);
            }
        }
        int Move(int i)=>i>=0&&index.TryGetValue((old[i].a,old[i].b),out int n)?n:-1;
        foreach(var c in cars)c.lane=Move(c.lane);foreach(var w in walkers)w.lane=Move(w.lane);
    }
    bool Walkable(in Lane l)=>l.width<26&&l.a.y<.5f&&l.b.y<.5f;
    // Prefers places the camera is not looking at, so nobody appears out of thin air.
    int Find(float min,float max,bool walk)
    {
        int found=-1;var p=player.transform.position;var look=player.View.transform.forward;
        for(int i=0;i<50&&lanes.Count>0;i++)
        {
            int id=Random.Range(0,lanes.Count);var l=lanes[id];var d=(l.a+l.b)*.5f-p;d.y=0;float m=d.magnitude;
            if(m<min||m>max||(l.b-l.a).sqrMagnitude<64||walk&&!Walkable(l))continue;
            found=id;if(m>max*.7f||Vector3.Dot(d,look)<m*.3f)break;
        }
        return found;
    }
    int Next(int lane)
    {
        var l=lanes[lane];var d=(l.b-l.a).normalized;var c=Cell(l.b);int next=-1;float best=-2;
        for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
        {
            if(!starts.TryGetValue(new Vector2Int(c.x+x,c.y+z),out var list))continue;
            foreach(int id in list)
            {
                var n=lanes[id];if((n.a-l.b).sqrMagnitude>4)continue;
                float fit=Vector3.Dot(d,(n.b-n.a).normalized);if(fit>-.95f)fit+=Random.value*.9f; // now and then a turn
                if(fit>best){best=fit;next=id;}
            }
        }
        return next;
    }
    void Update()
    {
        if(!player||!player.View)return;
        if(changed)Rebuild();
        float dt=Time.deltaTime;if(dt<=0)return;
        var p=player.transform.position;
        if(Time.time>=nextCheck)
        {
            nextCheck=Time.time+.4f;int budget=quality==0?16:quality==1?28:40,i=0;
            foreach(var c in cars)
            {
                if(c.parked)continue;
                if(c.lane>=0&&(c.t.position-p).sqrMagnitude<240*240&&i++<budget)continue;
                c.lane=p.y<180&&i<budget?Find(45,210,false):-1;c.along=Random.value*.8f;c.now=c.speed;
                if(c.lane>=0){Place(c);i++;}c.t.gameObject.SetActive(c.lane>=0);
            }
            budget=quality==0?0:quality==1?14:28;i=0;
            foreach(var c in cars)
            {
                if(!c.parked||c.lane>=0&&(c.t.position-p).sqrMagnitude<130*130&&i++<budget)continue;
                c.lane=p.y<110&&i<budget?Find(12,115,true):-1;c.along=Random.Range(.2f,.8f);
                if(c.lane>=0){Place(c);if(cars.Any(o=>o!=c&&o.parked&&o.lane>=0&&(o.t.position-c.t.position).sqrMagnitude<36))c.lane=-1;else i++;}
                c.t.gameObject.SetActive(c.lane>=0);
            }
            budget=quality==0?10:quality==1?20:30;i=0;
            foreach(var w in walkers)
            {
                if(w.lane>=0&&(w.t.position-p).sqrMagnitude<120*120&&i++<budget)continue;
                w.lane=p.y<90&&i<budget?Find(18,95,true):-1;w.along=Random.value;
                if(w.lane>=0){Place(w);i++;}w.t.gameObject.SetActive(w.lane>=0);
            }
        }
        foreach(var c in cars)
        {
            if(c.lane<0||c.parked)continue;
            var l=lanes[c.lane];float length=Vector3.Distance(l.a,l.b),want=c.speed*Mathf.Clamp(l.width/10,.8f,1.5f);
            foreach(var o in cars){if(o==c||o.lane!=c.lane||o.parked)continue;float gap=(o.along-c.along)*length;if(gap>0&&gap<14)want=Mathf.Min(want,Mathf.Max(0,(gap-6)*1.2f));}
            // Shared light phases: north-south and east-west streets take turns.
            if(c.along>.7f&&length>40&&l.a.y<.5f){var d=l.b-l.a;if((Mathf.FloorToInt(Time.time/11)%2==0)!=Mathf.Abs(d.z)>Mathf.Abs(d.x))want=Mathf.Min(want,Mathf.Max(0,(.9f-c.along)*length*.6f));}
            c.now=Mathf.MoveTowards(c.now,want,dt*(want<c.now?9:4));c.along+=dt*c.now/length;
            if(c.along>=1){c.lane=Next(c.lane);c.along=0;if(c.lane<0){c.t.gameObject.SetActive(false);continue;}}
            Place(c,dt);
        }
        foreach(var w in walkers)
        {
            if(w.lane<0)continue;
            var l=lanes[w.lane];w.along+=dt*w.speed*w.sign/Mathf.Max(1,Vector3.Distance(l.a,l.b));
            if(w.along>1||w.along<0){w.along=Mathf.Clamp01(w.along);w.sign=-w.sign;}
            Place(w);w.animator.SetFloat("Speed",.7f);
        }
    }
    void Place(Car c,float dt=0)
    {
        var l=lanes[c.lane];var d=(l.b-l.a).normalized;
        var at=Vector3.Lerp(l.a,l.b,c.along)+Vector3.Cross(Vector3.up,d)*(c.parked?l.width*.5f-1.15f:l.width*.16f)+Vector3.up*.03f;var turn=Quaternion.LookRotation(d);
        if(dt<=0)c.t.SetPositionAndRotation(at,turn);
        else c.t.SetPositionAndRotation(Vector3.Lerp(c.t.position,at,1-Mathf.Exp(-9*dt)),Quaternion.Slerp(c.t.rotation,turn,1-Mathf.Exp(-5*dt)));
    }
    void Place(Walker w)
    {
        var l=lanes[w.lane];var d=(l.b-l.a).normalized;
        w.t.SetPositionAndRotation(Vector3.Lerp(l.a,l.b,w.along)+Vector3.Cross(Vector3.up,d)*(l.width*.5f+1.4f)*w.side+Vector3.up*.12f,Quaternion.LookRotation(d*w.sign));
    }
}
