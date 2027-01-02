using System.Collections.Generic;
using System.Linq;
using OverPeak.World;
using UnityEngine;

// Traffic and people on the streets that are loaded. They are reused near the hero instead of existing city-wide.
public sealed class CityLife : MonoBehaviour
{
    public struct Lane { public Vector3 a,b; public float width; public int roadClass; public CityDistricts.Kind district; }
    sealed class Car { public Transform t; public int lane; public float along,speed,now; public bool parked; public CityInteractable actor; public string model; public float length,rear; public Transform trailer; public BoxCollider trailerCollider; public float trailerLength; public Vector3 axle; }
    sealed class Walker { public Transform t; public Animator animator; public int lane; public float along,speed,sign,side,sideOffset,turnTime,pace=1; public CityInteractable actor; public RecoveredPedestrian recovered; }

    public PeakPlayer player;
    public LivingCityTransport Transport {get; private set;}
    public RecoveredCityLife RecoveredCity {get;private set;}
    public int TrailerVehicles=>cars.Count(c=>c.trailer&&c.t.gameObject.activeSelf);
    public int TrailerVariants=>RecoveredCity?RecoveredCity.TrailerVariants:0;
    public int BirdVariants=>RecoveredCity?RecoveredCity.BirdVariants:0;
    public int ActiveBirds=>RecoveredCity?RecoveredCity.ActiveBirds:0;
    public CityDistricts.Kind AreaAt(Vector3 p)=>CityDistricts.Classify(p);
    public void CollectAudioCarriers(List<PeakFoley.VehicleSample> results,Vector3 listener,float radius)
    {
        float r2=radius*radius;foreach(var c in cars){if(!c.t.gameObject.activeSelf||c.parked||c.actor.Detached||c.actor.Frozen||c.now<.1f||(c.t.position-listener).sqrMagnitude>r2)continue;results.Add(new PeakFoley.VehicleSample(c.t.GetInstanceID(),c.t.position,c.now,"Car"));}
        Transport?.CollectAudioCarriers(results,listener,radius);
    }
    public readonly List<Lane> lanes=new List<Lane>();
    readonly Dictionary<Vector2Int,CityRoad[]> roads=new Dictionary<Vector2Int,CityRoad[]>();
    readonly Dictionary<Vector2Int,List<int>> starts=new Dictionary<Vector2Int,List<int>>(); // lanes by the 4 m cell they start in
    readonly List<Car> cars=new List<Car>(); readonly List<Walker> walkers=new List<Walker>();
    bool changed; float nextCheck; int quality=2;

    public int Cars => cars.Count(c=>c.lane>=0);
    public int WalkerSpawnChecks {get;private set;}
    public int People => walkers.Count(w=>w.lane>=0);
    public int InteractiveTraffic => cars.Count(c=>c.actor && c.t.gameObject.activeSelf);
    public int InteractivePeople => walkers.Count(w=>w.actor && w.t.gameObject.activeSelf);
    public int RecoveredPeople => walkers.Count(w=>w.recovered && w.recovered.Ready);
    public int OriginalGaitPeople => walkers.Count(w=>w.recovered && w.recovered.UsingOriginalGait);
    public int RecoveredVehicleVariants => Resources.LoadAll<GameObject>("Environment/RecoveredVehicles").Length;
    public CityInteractable TargetNear(CityInteractable.Kind kind,Vector3 at,float min,float max,bool movingOnly=false)
    {
        CityInteractable found=null;float distance=max*max;
        foreach(var a in kind==CityInteractable.Kind.Vehicle?cars.Where(c=>!movingOnly||!c.parked).Select(c=>c.actor):walkers.Select(w=>w.actor))
        {
            if(!a||!a.isActiveAndEnabled||a.Detached||a.Reserved)continue;
            float d=(a.transform.position-at).sqrMagnitude;
            if(d>=min*min&&d<distance){distance=d;found=a;}
        }
        return found;
    }
    public bool SafeSpot(Vector3 from,out Vector3 safe)
    {
        safe=default;float best=80*80;
        foreach(var l in lanes)
        {
            if(!Walkable(l)||Vector3.Distance(l.a,l.b)<6)continue;
            var d=(l.b-l.a).normalized;
            for(int side=-1;side<=1;side+=2)
            {
                var pos=Vector3.Lerp(l.a,l.b,.5f)+Vector3.Cross(Vector3.up,d)*(l.width*.5f+1.2f)*side;
                float delta=(pos-from).sqrMagnitude;if(delta<22*22||delta>=best)continue;
                if(!Physics.Raycast(pos+Vector3.up*4,Vector3.down,out var ground,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||ground.normal.y<.8f||Physics.CheckSphere(ground.point+Vector3.up,.65f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                safe=ground.point+Vector3.up*.12f;best=delta;
            }
        }
        return best<80*80;
    }
    public void ScareNearby(Vector3 at,float radius)
    {
        foreach(var w in walkers)if(w.actor && w.t.gameObject.activeSelf && (w.t.position-at).sqrMagnitude<radius*radius)w.actor.Scare(5);
    }
    public void Listen(CityStreamer city)
    {
        city.RoadsLoaded+=(id,r)=>{roads[id]=r;changed=true;};city.RoadsUnloaded+=id=>{roads.Remove(id);changed=true;};
    }
    public void SetQuality(int q){quality=q;Transport?.SetQuality(q);RecoveredCity?.SetQuality(q);}

    public void Populate()
    {
        RecoveredCity=gameObject.AddComponent<RecoveredCityLife>();RecoveredCity.Begin(player);
        var hd=Resources.LoadAll<GameObject>("Environment/Vehicles");var real=hd.Where(p=>p.name.StartsWith("HD")).ToArray();if(real.Length>0)hd=real;
        var originals=Resources.LoadAll<GameObject>("Environment/RecoveredVehicles").OrderBy(p=>p.name).ToArray();
        // Original models make up most traffic, with NYC HD cars retained for variety.
        var all=originals.Concat(hd.Take(11)).ToArray();if(all.Length==0)all=hd;
        for(int i=0;i<68&&all.Length>0;i++)
        {
            var root=new GameObject("Car").transform;root.SetParent(transform,false);
            var model=Instantiate(all[i%all.Length],root,false);var renderers=model.GetComponentsInChildren<Renderer>();if(renderers.Length==0){Destroy(root.gameObject);continue;}
            var b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);
            float desired=all[i%all.Length].name.StartsWith("Original_")?Mathf.Clamp(b.size.z,4.1f,8.8f):4.5f;float k=Mathf.Min(desired/Mathf.Max(.1f,Mathf.Max(b.size.x,b.size.z)),2.55f/Mathf.Max(.1f,b.size.x));model.transform.localScale*=k;model.transform.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z)*k;
            foreach(var childCollider in model.GetComponentsInChildren<Collider>(true))childCollider.enabled=false;
            var collider=root.gameObject.AddComponent<BoxCollider>();collider.center=new Vector3(0,b.size.y*k*.5f,0);collider.size=new Vector3(Mathf.Max(.7f,b.size.x*k),Mathf.Max(.7f,b.size.y*k),Mathf.Max(1.5f,b.size.z*k))*.94f;
            var actor=CityInteractable.Attach(root.gameObject,CityInteractable.Kind.Vehicle,collider,all[i%all.Length].name);
            var c=new Car{t=root,lane=-1,speed=8+i%5,parked=i>=40,actor=actor,model=all[i%all.Length].name,length=collider.size.z,rear=collider.size.z*.5f};
            if(!c.parked&&c.model.Contains("Original_Truck")&&RecoveredCity.TrailerVariants>0)
            {
                var art=RecoveredCity.GetTrailer(cars.Count);
                var hinge=new GameObject("Articulated "+art.name+" trailer").transform;hinge.SetParent(root,false);hinge.localPosition=Vector3.back*(c.length*.5f+.08f);
                var g=new GameObject("Original trailer mesh");g.transform.SetParent(hinge,false);
                float scale=Mathf.Min(8.5f/art.length,2.36f/art.width);g.transform.localScale=Vector3.one*scale;
                g.AddComponent<MeshFilter>().sharedMesh=art.mesh;g.AddComponent<MeshRenderer>().sharedMaterial=art.material;
                var shape=hinge.gameObject.AddComponent<BoxCollider>();shape.center=new Vector3(0,art.height*scale*.5f,-art.length*scale*.5f);shape.size=new Vector3(art.width,art.height,art.length)*scale*.93f;
                actor.RegisterCompoundShape(shape);c.trailer=hinge;c.trailerCollider=shape;c.trailerLength=art.length*scale;c.rear+=c.trailerLength;c.speed*=.83f;
            }
            root.gameObject.SetActive(false);cars.Add(c);
        }
        var people=Enumerable.Range(0,3).Select(i=>Resources.Load<GameObject>("RealWorld/Civilian"+i)).Where(p=>p).ToArray();
        for(int i=0;i<30&&(people.Length>0||RecoveredPedestrian.VariantCount>0);i++)
        {
            var root=new GameObject("Pedestrian").transform;root.SetParent(transform,false);
            float height=1.64f+i%5*.05f;var recovered=RecoveredPedestrian.TryCreate(i,root,height);Animator animator=null;
            if(!recovered&&people.Length>0){animator=HeroBody.Person(people[i%people.Length],root,height).GetComponentInChildren<Animator>();if(animator){animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.CullCompletely;}}
            if(!recovered&&!animator){Destroy(root.gameObject);continue;}
            var collider=root.gameObject.AddComponent<CapsuleCollider>();collider.height=1.65f;collider.radius=.28f;collider.center=Vector3.up*.83f;
            var actor=CityInteractable.Attach(root.gameObject,CityInteractable.Kind.Person,collider,"Civilian",animator);
            root.gameObject.SetActive(false);walkers.Add(new Walker{t=root,animator=animator,lane=-1,speed=1.15f+i%4*.17f,sign=i%2*2-1,side=i/2%2*2-1,sideOffset=1.0f+(i%3)*.24f,actor=actor,recovered=recovered});
        }
        Transport=gameObject.AddComponent<LivingCityTransport>();Transport.Begin(this,player);
    }

    public void ReportCrime(Vector3 at,float severity)=>Transport?.ReportCrime(at,severity);
    public void ReportEmergency(Vector3 at,bool fire=false)=>Transport?.ReportEmergency(at,fire);

    // Directed road graph routing. Search real loaded street segments; never teleport directly to a target.
    public bool TryResponderPath(Vector3 target,Vector3? source,out Vector3[] points)
    {
        points=System.Array.Empty<Vector3>();if(lanes.Count==0)return false;
        Vector3 Flat(Vector3 a)=>new Vector3(a.x,0,a.z);
        float Progress(Lane l,Vector3 p){var d=Flat(l.b-l.a);return Mathf.Clamp01(Vector3.Dot(Flat(p-l.a),d)/Mathf.Max(.01f,d.sqrMagnitude));}
        Vector3 OnLane(Lane l,float t)
        {var dir=(l.b-l.a).normalized;return Vector3.Lerp(l.a,l.b,t)+Vector3.Cross(Vector3.up,dir)*l.width*.16f+Vector3.up*.04f;}
        int goal=-1;float best=120*120;
        for(int i=0;i<lanes.Count;i++)
        {
            var l=lanes[i];if(Mathf.Abs(l.a.y-l.b.y)>15)continue;
            float d=(Flat(OnLane(l,Progress(l,target))-target)).sqrMagnitude+Mathf.Abs(l.a.y-Mathf.Min(target.y,8))*4;
            if(d<best){goal=i;best=d;}
        }
        if(goal<0)return false;
        // Multi-source BFS permits responders to pick a nearby connected off-screen entry lane.
        var previous=new Dictionary<int,int>();var q=new Queue<int>();
        if(source.HasValue)
        {
            // Snap only a few metres to the closest *directed* loaded lane; longer jumps are forbidden.
            int start=-1;float distance=10*10;
            for(int i=0;i<lanes.Count;i++){
                var l=lanes[i];float d=(OnLane(l,Progress(l,source.Value))-source.Value).sqrMagnitude;
                if(d<distance){distance=d;start=i;}
            }
            if(start<0)return false;q.Enqueue(start);previous[start]=-1;
        }
        else
        {
            var startsNear=new List<(float score,int id)>();
            for(int i=0;i<lanes.Count;i++)
            {
                var l=lanes[i];var v=Flat((l.a+l.b)*.5f-target);float d=v.magnitude;
                if(d<65||d>145||l.a.y>20||i==goal)continue;
                float visible=player&&player.View?Mathf.Max(0,Vector3.Dot(v.normalized,Flat(player.View.transform.forward).normalized)):0;
                startsNear.Add((Mathf.Abs(d-90)+visible*50,i));
            }
            foreach(var c in startsNear.OrderBy(x=>x.score).Take(24)){q.Enqueue(c.id);previous[c.id]=-1;}
        }
        while(q.Count>0&&previous.Count<2200&&!previous.ContainsKey(goal))
        {
            int i=q.Dequeue();var l=lanes[i];var c=Cell(l.b);
            for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
            {
                if(!starts.TryGetValue(new Vector2Int(c.x+x,c.y+z),out var list))continue;
                foreach(int k in list)
                {
                    if(previous.ContainsKey(k)||(lanes[k].a-l.b).sqrMagnitude>4)continue;
                    previous[k]=i;q.Enqueue(k);
                }
            }
        }
        if(!previous.ContainsKey(goal))return false;
        var path=new List<int>();for(int i=goal;i>=0;i=previous[i])path.Add(i);path.Reverse();
        var result=new List<Vector3>();if(source.HasValue)result.Add(source.Value);
        for(int j=0;j<path.Count;j++)
        {
            var l=lanes[path[j]];float from=j==0?(source.HasValue?Progress(l,source.Value):.15f):0;
            float to=j==path.Count-1?Progress(l,target):1;
            if(to<from)return false;
            var a=OnLane(l,from);var b=OnLane(l,to);
            if(result.Count==0||Vector3.Distance(result[result.Count-1],a)>.05f)result.Add(a);
            if(Vector3.Distance(result[result.Count-1],b)>.05f)result.Add(b);
        }
        if(result.Count<2)return false;points=result.ToArray();return true;
    }

    static Vector2Int Cell(Vector3 p)=>new Vector2Int(Mathf.RoundToInt(p.x/4),Mathf.RoundToInt(p.z/4));
    // Cars and walkers hold lane numbers, so they are re-pointed whenever the loaded streets change.
    void Rebuild()
    {
        changed=false;var old=lanes.ToArray();lanes.Clear();starts.Clear();var index=new Dictionary<(Vector3,Vector3),int>();
        void Add(Vector3 a,Vector3 b,float width,int roadClass)
        {
            index[(a,b)]=lanes.Count;var c=Cell(a);if(!starts.TryGetValue(c,out var l))starts[c]=l=new List<int>();l.Add(lanes.Count);lanes.Add(new Lane{a=a,b=b,width=width,roadClass=roadClass,district=CityDistricts.Classify((a+b)*.5f)});
        }
        foreach(var tile in roads.Values)foreach(var r in tile)
        {
            if(r.roadClass==4||r.width<5)continue;
            for(int i=1;i<r.points.Length;i++)
            {
                if((r.points[i]-r.points[i-1]).sqrMagnitude<1)continue;
                Add(r.points[i-1],r.points[i],r.width,r.roadClass);if(!r.oneWay)Add(r.points[i],r.points[i-1],r.width,r.roadClass);
            }
        }
        int Move(int i)=>i>=0&&index.TryGetValue((old[i].a,old[i].b),out int n)?n:-1;
        foreach(var c in cars)c.lane=Move(c.lane);foreach(var w in walkers)w.lane=Move(w.lane);
    }
    bool Walkable(in Lane l)=>l.width<26&&l.a.y<.5f&&l.b.y<.5f;
    // Prefers places the camera is not looking at, so nobody appears out of thin air.
    int Find(float min,float max,bool walk,Car car=null)
    {
        int found=-1;float score=-1;var p=player.transform.position;var look=player.View.transform.forward;
        for(int i=0;i<50&&lanes.Count>0;i++)
        {
            int id=Random.Range(0,lanes.Count);var l=lanes[id];var d=(l.a+l.b)*.5f-p;d.y=0;float m=d.magnitude;
            if(m<min||m>max||(l.b-l.a).sqrMagnitude<64||walk&&!Walkable(l))continue;
            if(car!=null&&car.trailer&&(l.width<13||l.roadClass==CityRoad.Path||l.district==CityDistricts.Kind.Campus||l.district==CityDistricts.Kind.Park||Vector3.Distance(l.a,l.b)<18))continue;
            float prefer=car!=null?CityDistricts.VehiclePreference(l.district,car.model,car.trailer):CityDistricts.PedestrianDensity(l.district);
            float candidate=prefer*(Vector3.Dot(d,look)<m*.3f?1.2f:.65f)*Random.Range(.65f,1.25f);
            if(candidate>score){score=candidate;found=id;}
        }
        return found;
    }
    int Next(int lane,Car car=null)
    {
        var l=lanes[lane];var d=(l.b-l.a).normalized;var c=Cell(l.b);int next=-1;float best=-2;
        for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
        {
            if(!starts.TryGetValue(new Vector2Int(c.x+x,c.y+z),out var list))continue;
            foreach(int id in list)
            {
                var n=lanes[id];if((n.a-l.b).sqrMagnitude>4||car!=null&&car.trailer&&(n.width<13||Vector3.Dot(d,(n.b-n.a).normalized)<.12f))continue;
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
                if(c.actor.Frozen&&c.t.gameObject.activeSelf){i++;continue;}
                if(c.actor.Detached||c.actor.Reserved){if(c.actor.CanRecycle){c.actor.ResetForPool();c.lane=-1;c.t.gameObject.SetActive(false);}else continue;}
                if(c.lane>=0&&(c.t.position-p).sqrMagnitude<240*240&&i++<budget)continue;
                c.lane=p.y<180&&i<budget?Find(45,210,false,c):-1;c.along=Random.value*.8f;c.now=c.speed;
                if(c.lane>=0){c.t.gameObject.SetActive(false);Place(c);if((c.t.position-p).sqrMagnitude<30*30||!SpawnClear(c))c.lane=-1;else i++;}c.t.gameObject.SetActive(c.lane>=0); // solid: never on top of the hero
            }
            budget=quality==0?0:quality==1?14:28;i=0;
            foreach(var c in cars)
            {
                if(!c.parked)continue;
                if(c.actor.Frozen&&c.t.gameObject.activeSelf){i++;continue;}
                if(c.actor.Detached||c.actor.Reserved){if(c.actor.CanRecycle){c.actor.ResetForPool();c.lane=-1;c.t.gameObject.SetActive(false);}else continue;}
                if(c.lane>=0&&(c.t.position-p).sqrMagnitude<130*130&&i++<budget)continue;
                c.lane=p.y<110&&i<budget?Find(12,115,true,c):-1;c.along=Random.Range(.2f,.8f);
                if(c.lane>=0){c.t.gameObject.SetActive(false);Place(c);if((c.t.position-p).sqrMagnitude<10*10||!SpawnClear(c)||cars.Any(o=>o!=c&&o.parked&&o.lane>=0&&(o.t.position-c.t.position).sqrMagnitude<36))c.lane=-1;else i++;}
                c.t.gameObject.SetActive(c.lane>=0);
            }
            budget=Mathf.Min(30,Mathf.RoundToInt((quality==0?10:quality==1?20:30)*CityDistricts.PedestrianDensity(AreaAt(p))));i=0;
            foreach(var w in walkers)
            {
                if(w.actor.Frozen&&w.t.gameObject.activeSelf){i++;continue;}
                if(w.actor.Detached||w.actor.Reserved){if(w.actor.CanRecycle){w.actor.ResetForPool();w.lane=-1;w.t.gameObject.SetActive(false);}else continue;}
                if(w.lane>=0&&(w.t.position-p).sqrMagnitude<120*120&&i++<budget)continue;
                // Check only when recycling a walker, not every rendered frame. A bounded retry avoids
                // sidewalk actors spawning inside a wall, prop, parked car or another civilian.
                w.t.gameObject.SetActive(false);w.lane=-1;w.turnTime=0;w.pace=1;
                if(p.y<90&&i<budget)for(int attempt=0;attempt<5;attempt++)
                {
                    w.lane=Find(18,95,true);w.along=Random.Range(.08f,.92f);
                    if(w.lane<0)break;
                    Place(w);
                    WalkerSpawnChecks++;
                    if((w.t.position-p).sqrMagnitude>10*10&&WalkerClear(w.t.position)){i++;break;}
                    w.lane=-1;
                }
                w.t.gameObject.SetActive(w.lane>=0);
            }
        }
        foreach(var c in cars)
        {
            if(c.trailerCollider)c.trailerCollider.enabled=!c.actor.IsHeld&&!c.actor.VisualDestroyed;
            if(c.lane<0||c.actor.Detached||c.parked||c.actor.Frozen){if(c.actor.Frozen)c.now=0;continue;}
            var l=lanes[c.lane];float length=Vector3.Distance(l.a,l.b),want=c.speed*Mathf.Clamp(l.width/10,.8f,1.5f)*(c.actor.Reserved?1.3f:1);
            foreach(var o in cars){if(o==c||o.actor.Detached||o.lane!=c.lane||o.parked)continue;float gap=(o.along-c.along)*length-o.rear-c.length*.5f;if(gap>-2&&gap<14&&o.along>c.along)want=Mathf.Min(want,Mathf.Max(0,(gap-2)*1.2f));}
            // Shared light phases: north-south and east-west streets take turns.
            if(c.along>.7f&&length>40&&l.a.y<.5f){var d=l.b-l.a;if((Mathf.FloorToInt(Time.time/11)%2==0)!=Mathf.Abs(d.z)>Mathf.Abs(d.x))want=Mathf.Min(want,Mathf.Max(0,(.9f-c.along)*length*.6f));}
            c.now=Mathf.MoveTowards(c.now,want,dt*(want<c.now?9:4));c.along+=dt*c.now/length;
            if(c.along>=1)
            {
                int next=Next(c.lane,c);
                if(next<0&&c.actor.Reserved){c.along=1;c.now=0;} // a mission target stops at a dead end instead of vanishing
                else{c.lane=next;c.along=0;if(next<0){c.t.gameObject.SetActive(false);continue;}}
            }
            Place(c,dt);
        }
        foreach(var w in walkers)
        {
            if(w.lane<0||w.actor.Detached)continue;
            if(w.actor.Frozen){if(w.animator&&w.animator.enabled)w.animator.SetFloat("Speed",0);if(w.recovered){w.recovered.UpdateAmbient(p,true,false,dt);w.recovered.SetMotion(0);}continue;}
            if(w.actor.Reserved){if(w.animator && w.animator.enabled)w.animator.SetFloat("Speed",0);if(w.recovered){w.recovered.UpdateAmbient(p,true,false,dt);w.recovered.SetMotion(0);}continue;}
            var l=lanes[w.lane];bool scared=Time.time<w.actor.FearUntil;
            if(scared){var dir=(l.b-l.a).normalized;if(Vector3.Dot(w.t.position-p,dir)*w.sign<0)w.sign=-w.sign;}
            float social=w.recovered?w.recovered.UpdateAmbient(p,false,scared,dt):1f;
            float length=Mathf.Max(1,Vector3.Distance(l.a,l.b)),pace=scared?1:WalkerPace(w,length);
            if(scared)w.turnTime=0;
            if(w.turnTime>0){w.turnTime=Mathf.Max(0,w.turnTime-dt);pace=0;}
            w.pace=Mathf.MoveTowards(w.pace,pace,dt*(pace<w.pace?5:2.8f));
            float actual=w.speed*(scared?2.6f:1)*social*w.pace;
            w.along+=dt*actual*w.sign/length;
            if(w.along>1||w.along<0)
            {
                w.along=Mathf.Clamp01(w.along);w.sign=-w.sign;w.pace=0;
                w.turnTime=scared?0:.35f+Mathf.Repeat(w.speed*1.37f,.35f);
            }
            Place(w,dt);if(w.animator && w.animator.enabled)w.animator.SetFloat("Speed",(scared?1.4f:.7f)*social*w.pace);if(w.recovered){w.recovered.SetMotion(actual,scared);w.recovered.SetLOD(Vector3.Distance(w.t.position,p));}
        }
    }
    bool SpawnClear(Car c)
    {
        // Avoid spawning a new body over existing traffic, props or building collision.
        float front=c.length*.5f,rear=c.rear;
        var center=c.t.position+c.t.forward*(front-rear)*.5f+Vector3.up*.85f;
        return !Physics.CheckBox(center,new Vector3(1.12f,.48f,(front+rear)*.5f+.35f),c.t.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
    }
    void Place(Car c,float dt=0)
    {
        var l=lanes[c.lane];var d=(l.b-l.a).normalized;
        var at=Vector3.Lerp(l.a,l.b,c.along)+Vector3.Cross(Vector3.up,d)*(c.parked?l.width*.5f-1.15f:l.width*.16f)+Vector3.up*.03f;var turn=Quaternion.LookRotation(d);
        if(dt<=0)c.t.SetPositionAndRotation(at,turn);
        else c.t.SetPositionAndRotation(Vector3.Lerp(c.t.position,at,1-Mathf.Exp(-9*dt)),Quaternion.Slerp(c.t.rotation,turn,1-Mathf.Exp(-5*dt)));
        if(c.trailer)
        {
            Vector3 hitch=c.trailer.position;float baseLength=c.trailerLength*.72f;
            if(dt<=0){c.trailer.rotation=c.t.rotation;c.axle=hitch-c.t.forward*baseLength;}
            else
            {
                var pull=hitch-c.axle;pull.y=0;if(pull.sqrMagnitude<.05f)pull=c.t.forward;
                var wish=Quaternion.LookRotation(pull.normalized);
                // The axle follows the actual hitch with limited articulation; no rigid teleport through turns.
                var limited=Quaternion.RotateTowards(c.t.rotation,wish,42);
                c.trailer.rotation=Quaternion.RotateTowards(c.trailer.rotation,limited,dt*100);
                c.axle=hitch-c.trailer.forward*baseLength;
            }
        }
    }
    static bool WalkerClear(Vector3 at)
    {
        // Test above the curb: avoid the ground itself and keep a person's actual clearance.
        return !Physics.CheckCapsule(at+Vector3.up*.36f,at+Vector3.up*1.39f,.25f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
    }
    float WalkerPace(Walker w,float length)
    {
        float pace=1;
        foreach(var other in walkers)
        {
            if(other==w||other.lane!=w.lane||other.side!=w.side||other.sign!=w.sign||other.actor.Detached)continue;
            float gap=(other.along-w.along)*w.sign*length;
            if(gap>0&&gap<2.1f)pace=Mathf.Min(pace,Mathf.InverseLerp(.65f,2.1f,gap));
        }
        return pace;
    }
    void Place(Walker w,float dt=0)
    {
        var l=lanes[w.lane];var d=(l.b-l.a).normalized;
        var at=Vector3.Lerp(l.a,l.b,w.along)+Vector3.Cross(Vector3.up,d)*(l.width*.5f+w.sideOffset)*w.side+Vector3.up*.12f;
        var rotation=Quaternion.LookRotation(d*w.sign);
        w.t.SetPositionAndRotation(at,dt>0?Quaternion.RotateTowards(w.t.rotation,rotation,dt*360):rotation);
    }
}
