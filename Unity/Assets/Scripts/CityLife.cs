using System.Collections.Generic;
using System.Linq;
using OverPeak.World;
using UnityEngine;

// Traffic and people on the streets that are loaded. They are reused near the hero instead of existing city-wide.
public sealed class CityLife : MonoBehaviour
{
    public struct Lane { public Vector3 a,b; public float width; public int roadClass; public CityDistricts.Kind district; public int junction; public float crossWidth; public Vector2Int signalCell; }
    sealed class Car { public Transform t; public int lane; public float along,speed,now; public bool parked; public CityInteractable actor; public string model; public float length,rear; public Transform trailer; public BoxCollider trailerCollider; public float trailerLength; public Vector3 axle; public StradaTrafficVisual strada; public float want; public int planned=-1,reservationLane=-1; public Vector2Int reservationCell; public bool committed,waiting; public float reservationTravel; }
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
    // Low-rate allocation-free ambience snapshot from real resident actors.
    // Distinct road/crowd centers make the background positional, while the
    // existing closest-engine channels handle individual vehicles.
    public PeakCityAmbience.SceneSample CollectCityAmbience(Vector3 at,float radius)
    {
        var res=new PeakCityAmbience.SceneSample{trafficPosition=at,peoplePosition=at};
        Vector3 carSum=Vector3.zero,peopleSum=Vector3.zero;
        float carWeight=0,peopleWeight=0,closestReaction=36*36,r2=radius*radius;
        foreach(var c in cars)
        {
            if(c.parked||c.lane<0||!c.t.gameObject.activeSelf||c.actor.Detached||c.actor.Frozen||c.now<.5f)continue;
            float d=(c.t.position-at).sqrMagnitude;if(d>=r2)continue;
            float w=1/(1+d/225);carSum+=(c.t.position+Vector3.up*.65f)*w;carWeight+=w;res.traffic++;
        }
        foreach(var w in walkers)
        {
            if(w.lane<0||!w.t.gameObject.activeSelf||w.actor.Detached||w.actor.IsHeld||w.actor.Reserved)continue;
            float d=(w.t.position-at).sqrMagnitude;if(d>=r2)continue;
            float weight=1/(1+d/144);peopleSum+=(w.t.position+Vector3.up*1.35f)*weight;peopleWeight+=weight;res.people++;
            if(d>=closestReaction||!w.recovered)continue;
            string action=w.recovered.CurrentAction;
            if(action.StartsWith("cheer",System.StringComparison.Ordinal)||action.StartsWith("boo",System.StringComparison.Ordinal))
            {
                closestReaction=d;res.reactionId=w.t.GetInstanceID();res.reactionPosition=w.t.position+Vector3.up*1.35f;
                res.reaction=action.StartsWith("cheer",System.StringComparison.Ordinal)?PeakCityAmbience.Reaction.Cheer:PeakCityAmbience.Reaction.Disapproval;
            }
        }
        if(carWeight>0)res.trafficPosition=carSum/carWeight;
        if(peopleWeight>0)res.peoplePosition=peopleSum/peopleWeight;
        return res;
    }
    public readonly List<Lane> lanes=new List<Lane>();
    readonly Dictionary<Vector2Int,CityRoad[]> roads=new Dictionary<Vector2Int,CityRoad[]>();
    readonly Dictionary<Vector2Int,List<int>> starts=new Dictionary<Vector2Int,List<int>>(); // lanes by the 4 m cell they start in
    readonly List<Car> cars=new List<Car>(); readonly List<Walker> walkers=new List<Walker>();
    bool changed; float nextCheck,nextTrafficPlan; int quality=2;
    readonly List<int> nearbyLanes=new List<int>();readonly Dictionary<Vector2Int,Car> junctionOwners=new Dictionary<Vector2Int,Car>();
    public int StradaVehicleVariants=>StradaTrafficVisual.VariantCount;
    public int ActiveStradaTraffic=>cars.Count(c=>c.strada!=null&&c.t.gameObject.activeSelf);
    public int ActiveMovingTraffic=>cars.Count(c=>!c.parked&&c.lane>=0&&c.t.gameObject.activeSelf);
    public int ActiveParkedTraffic=>cars.Count(c=>c.parked&&c.lane>=0&&c.t.gameObject.activeSelf);
    public int NearMovingTraffic(Vector3 at,float radius)=>cars.Count(c=>!c.parked&&c.lane>=0&&c.t.gameObject.activeSelf&&(c.t.position-at).sqrMagnitude<radius*radius);
    public int NearPeople(Vector3 at,float radius)=>walkers.Count(w=>w.lane>=0&&w.t.gameObject.activeSelf&&(w.t.position-at).sqrMagnitude<radius*radius);
    public int SignalLaneCount=>lanes.Count(l=>l.junction==2);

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
        Walker audible=null;float nearest=36*36;
        foreach(var w in walkers)
        {
            if(!w.actor||!w.t.gameObject.activeSelf||(w.t.position-at).sqrMagnitude>=radius*radius)continue;
            float d=player?(w.t.position-player.transform.position).sqrMagnitude:float.MaxValue;
            if(!w.actor.Detached&&!w.actor.IsHeld&&!w.actor.Reserved&&Time.time>=w.actor.FearUntil&&d<nearest)
            {nearest=d;audible=w;}
            w.actor.Scare(5);
        }
        // One nearby reaction per crowd event, never a wall of simultaneous
        // screams. Repeat events for the same person are rate-limited.
        if(audible!=null)PeakCityAmbience.NotifyReaction(audible.t.GetInstanceID(),audible.t.position+Vector3.up*1.35f,PeakCityAmbience.Reaction.Alarm);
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
        // The original Strada street fleet is the majority of NYC traffic. Keep recovered Peak
        // originals and articulated trucks for distinct city services and existing interactions.
        var all=originals.Concat(hd.Take(11)).ToArray();if(all.Length==0)all=hd;
        int stradaCount=StradaTrafficVisual.VariantCount;
        for(int i=0;i<90&&(all.Length>0||stradaCount>0);i++)
        {
            var root=new GameObject("Car").transform;root.SetParent(transform,false);
            bool parked=i>=58;StradaTrafficVisual artVisual=null;GameObject model=null;string modelName="";
            // Most common city shapes are Livia/Rocca/Borgo; a few sports cars, a few original Peak vehicles.
            if(stradaCount>0&&(i%5!=4||all.Length==0))
            {
                int id=i%9==0?i/9%3:3+i%3;
                model=StradaTrafficVisual.Create(id,root,i*3+1,parked,out artVisual);modelName=StradaTrafficVisual.Label(id);
            }
            if(!model&&all.Length>0)
            {
                var source=all[(i/5)%all.Length];model=Instantiate(source,root,false);modelName=source.name;
            }
            if(!model){Destroy(root.gameObject);continue;}
            var renderers=model.GetComponentsInChildren<Renderer>();if(renderers.Length==0){Destroy(root.gameObject);continue;}
            var b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);
            float desired=modelName.StartsWith("Original_")?Mathf.Clamp(b.size.z,4.1f,8.8f):4.5f;
            float k=artVisual!=null?1:Mathf.Min(desired/Mathf.Max(.1f,Mathf.Max(b.size.x,b.size.z)),2.55f/Mathf.Max(.1f,b.size.x));model.transform.localScale*=k;model.transform.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z)*k;
            foreach(var childCollider in model.GetComponentsInChildren<Collider>(true))childCollider.enabled=false;
            var collider=root.gameObject.AddComponent<BoxCollider>();collider.center=new Vector3(0,b.size.y*k*.5f,0);collider.size=new Vector3(Mathf.Max(.7f,b.size.x*k),Mathf.Max(.7f,b.size.y*k),Mathf.Max(1.5f,b.size.z*k))*.94f;
            var actor=CityInteractable.Attach(root.gameObject,CityInteractable.Kind.Vehicle,collider,modelName);
            var c=new Car{t=root,lane=-1,speed=9+i%5,parked=parked,actor=actor,model=modelName,strada=artVisual,length=collider.size.z,rear=collider.size.z*.5f};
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
        for(int i=0;i<36&&(people.Length>0||RecoveredPedestrian.VariantCount>0);i++)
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
    // Conservative road-plane envelopes prevent responder bodies passing through
    // traffic. Front gap is measured from the actual vehicle nose, not its pivot.
    public static float VehicleForwardGap(Vector3 at,Vector3 forward,float ownFront,float ownHalfWidth,
        Vector3 other,Vector3 otherForward,float otherLength,float otherHalfWidth)
    {
        if(Mathf.Abs(at.y-other.y)>2.2f)return float.PositiveInfinity;
        forward=Vector3.ProjectOnPlane(forward,Vector3.up).normalized;
        otherForward=Vector3.ProjectOnPlane(otherForward,Vector3.up).normalized;
        if(forward.sqrMagnitude<.5f||otherForward.sqrMagnitude<.5f)return float.PositiveInfinity;
        var right=Vector3.Cross(Vector3.up,forward);var delta=other-at;
        float ahead=Vector3.Dot(delta,forward),side=Mathf.Abs(Vector3.Dot(delta,right));
        float same=Mathf.Abs(Vector3.Dot(forward,otherForward)),cross=Mathf.Abs(Vector3.Dot(right,otherForward));
        float otherFront=otherLength*.5f*same+otherHalfWidth*cross;
        float otherSide=otherLength*.5f*cross+otherHalfWidth*same;
        if(ahead<-.05f||side>ownHalfWidth+otherSide+.15f)return float.PositiveInfinity;
        return Mathf.Max(0,ahead-ownFront-otherFront);
    }
    public float CivilianForwardGap(Vector3 at,Vector3 forward,float ownFront,float ownHalfWidth)
    {
        float gap=float.PositiveInfinity;
        foreach(var c in cars)
        {
            if(c.lane<0||!c.t.gameObject.activeSelf||c.actor.Detached||c.actor.VisualDestroyed||(c.t.position-at).sqrMagnitude>42*42)continue;
            float len=c.rear+c.length*.5f;
            var center=c.t.position+c.t.forward*(c.length*.5f-c.rear)*.5f;
            gap=Mathf.Min(gap,VehicleForwardGap(at,forward,ownFront,ownHalfWidth,center,c.t.forward,len,1.15f));
        }
        return gap;
    }
    bool ResponderEntryClear(Vector3 at,Vector3 dir)
    {
        // Large vehicles use the same route spawn; check both directions.
        if(CivilianForwardGap(at,dir,4.3f,1.3f)<1.5f||CivilianForwardGap(at,-dir,4.3f,1.3f)<1.5f)return false;
        return Transport==null||Transport.ResponderForwardGap(at,dir,4.3f,1.3f,null)>1.5f
            &&Transport.ResponderForwardGap(at,-dir,4.3f,1.3f,null)>1.5f;
    }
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
                if(d<65||d>145||l.a.y>20||i==goal||!ResponderEntryClear(OnLane(l,.15f),(l.b-l.a).normalized))continue;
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
        junctionOwners.Clear();
        foreach(var c in cars){c.lane=Move(c.lane);c.planned=-1;c.committed=false;c.reservationLane=-1;}
        foreach(var w in walkers)w.lane=Move(w.lane);
        // This classifies actual loaded NYC road-graph junctions, including grade separation.
        // A bend/segment boundary alone is not a junction.
        for(int i=0;i<lanes.Count;i++)
        {
            var l=lanes[i];l.signalCell=Cell(l.b);var d=(l.b-l.a).normalized;
            int routes=0,cross=0;bool controlled=false;float crossWidth=0;
            for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
            {
                if(!starts.TryGetValue(l.signalCell+new Vector2Int(x,z),out var list))continue;
                foreach(int candidate in list)
                {
                    var n=lanes[candidate];if((n.a-l.b).sqrMagnitude>4||Mathf.Abs(n.a.y-l.b.y)>.7f)continue;
                    float dot=Vector3.Dot(d,(n.b-n.a).normalized);
                    if(dot<-.94f)continue;routes++;
                    if(Mathf.Abs(dot)>.84f)continue;cross++;crossWidth=Mathf.Max(crossWidth,n.width);
                    if(l.roadClass<=CityRoad.Avenue&&n.roadClass<=CityRoad.Avenue&&(l.roadClass==CityRoad.Avenue||n.roadClass==CityRoad.Avenue)&&l.b.y<.6f)controlled=true;
                }
            }
            l.junction=cross>0&&routes>=2?(controlled?2:1):0;l.crossWidth=crossWidth;lanes[i]=l;
        }
    }
    bool Walkable(in Lane l)=>l.width<26&&l.a.y<.5f&&l.b.y<.5f;
    // Select from a bounded local candidate set instead of repeatedly sampling the entire streamed map.
    void LocalLanes(Vector3 focus)
    {
        nearbyLanes.Clear();for(int i=0;i<lanes.Count;i++){var l=lanes[i];var d=l.b-l.a;float t=Mathf.Clamp01(Vector3.Dot(focus-l.a,d)/Mathf.Max(1,d.sqrMagnitude));if((Vector3.Lerp(l.a,l.b,t)-focus).sqrMagnitude<200*200)nearbyLanes.Add(i);}
    }
    bool SpawnVisible(Vector3 at,float nearDistance)
    {
        if((at-player.transform.position).sqrMagnitude>nearDistance*nearDistance)return false;
        Vector3 v=player.View.WorldToViewportPoint(at+Vector3.up);
        return v.z>0&&v.x>-.12f&&v.x<1.12f&&v.y>-.12f&&v.y<1.12f;
    }
    // Prefers places the camera is not looking at, so nobody appears out of thin air.
    int Find(float min,float max,bool walk,Car car=null)
    {
        int found=-1;float score=-1;var p=player.transform.position;var look=player.View.transform.forward;
        for(int i=0;i<36&&nearbyLanes.Count>0;i++)
        {
            int id=nearbyLanes[Random.Range(0,nearbyLanes.Count)];var l=lanes[id];var d=(l.a+l.b)*.5f-p;d.y=0;float m=d.magnitude;
            if(m<min||m>max||(l.b-l.a).sqrMagnitude<49||walk&&!Walkable(l))continue;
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
                float fit=Vector3.Dot(d,(n.b-n.a).normalized);if(fit<-.94f)continue;fit+=Random.value*.9f; // now and then a turn
                if(fit>best){best=fit;next=id;}
            }
        }
        return next;
    }
    void ReleaseJunction(Car c)
    {
        if(c.committed&&junctionOwners.TryGetValue(c.reservationCell,out var owner)&&owner==c)junctionOwners.Remove(c.reservationCell);
        c.committed=false;c.reservationLane=-1;c.reservationTravel=0;c.waiting=false;
    }
    bool ExitBlocked(Car c)
    {
        if(c.planned<0)return false;
        var next=lanes[c.planned];float length=Vector3.Distance(next.a,next.b);
        foreach(var o in cars)
        {
            if(o==c||o.parked||o.actor.Detached||!o.t.gameObject.activeSelf||o.lane!=c.planned)continue;
            if(o.along*length<o.rear+c.length*.5f+3.5f)return true;
        }
        return false;
    }
    bool JunctionBlocked(Car c,Lane l)
        =>(junctionOwners.TryGetValue(l.signalCell,out var owner)&&owner!=c)||ExitBlocked(c);
    float FollowTarget(Car c,Lane l,float length,float target)
    {
        foreach(var other in cars)
        {
            if(other==c||other.parked||other.actor.Detached||other.lane!=c.lane||other.along<=c.along)continue;
            float gap=(other.along-c.along)*length-other.rear-c.length*.5f;
            if(gap<42)target=Mathf.Min(target,PeakTrafficPolicy.DesiredFollow(gap,c.now,other.now));
        }
        // A hero on the road is a real obstacle, not only a collider the moving car passes through.
        var d=(l.b-l.a).normalized;var delta=player.transform.position-c.t.position;
        float ahead=Vector3.Dot(delta,d),side=Mathf.Abs(Vector3.Dot(delta,Vector3.Cross(Vector3.up,d)));
        if(ahead>0&&ahead<26&&side<1.3f&&Mathf.Abs(delta.y)<2)
            target=Mathf.Min(target,PeakTrafficPolicy.DesiredFollow(ahead-c.length*.5f-.5f,c.now,0));
        return target;
    }
    float TrafficTime
    {
        get{
#if PEAK_AUTOTEST
            if(testTrafficClock>=0)return testTrafficClock;
#endif
            return Time.time;
        }
    }
    void PlanTraffic()
    {
        foreach(var c in cars)
        {
            if(c.parked||c.lane<0||c.actor.Detached||c.actor.Frozen)continue;
            var l=lanes[c.lane];float length=Mathf.Max(.1f,Vector3.Distance(l.a,l.b)),remaining=(1-c.along)*length;
            float speedLimit=l.roadClass==CityRoad.Highway?20:l.roadClass==CityRoad.Ramp?14:l.roadClass==CityRoad.Avenue?13:10;
            c.want=Mathf.Min(speedLimit,c.speed*(l.roadClass>=CityRoad.Highway?1.42f:1f));
            if(c.actor.Reserved)c.want*=1.1f;
            if(c.planned<0&&remaining<48)c.planned=Next(c.lane,c);
            if(c.planned>=0)
            {
                var n=lanes[c.planned];float turn=Vector3.Angle(l.b-l.a,n.b-n.a);
                if(turn>32)c.want=Mathf.Min(c.want,6f+remaining*.35f);
            }
            c.want=FollowTarget(c,l,length,c.want);
            c.want*=Transport?.YieldMultiplier(c.t.position,(l.b-l.a).normalized)??1f;
            if(Transport!=null)
            {
                float gap=Transport.ResponderForwardGap(c.t.position,(l.b-l.a).normalized,c.length*.5f,1.15f,null);
                if(!float.IsPositiveInfinity(gap))c.want=Mathf.Min(c.want,PeakTrafficPolicy.StopSpeed(Mathf.Max(0,gap-1.0f)));
            }
        }
    }
    void Update()
    {
        if(!player||!player.View)return;
        if(changed)Rebuild();
        float dt=Time.deltaTime;if(dt<=0)return;
        var p=player.transform.position;
        Shader.SetGlobalFloat("_CitySignalTime",TrafficTime);
        if(Time.time>=nextCheck)
        {
            nextCheck=Time.time+.4f;LocalLanes(p);int budget=PeakTrafficPolicy.MovingBudget(quality),i=0;
            foreach(var c in cars)
            {
                if(c.parked)continue;
                if(c.actor.Frozen&&c.t.gameObject.activeSelf){i++;continue;}
                if(c.actor.Detached||c.actor.Reserved){if(c.actor.CanRecycle){ReleaseJunction(c);c.actor.ResetForPool();c.lane=-1;c.t.gameObject.SetActive(false);}else continue;}
                if(c.lane>=0&&(c.t.position-p).sqrMagnitude<200*200&&i<budget){i++;continue;}
                ReleaseJunction(c);c.planned=-1;c.lane=-1;c.t.gameObject.SetActive(false);
                if(p.y<180&&i<budget)for(int attempt=0;attempt<4;attempt++)
                {
                    c.lane=Find(26,170,false,c);if(c.lane<0)break;c.along=Random.Range(.10f,.75f);c.now=c.want=c.speed*.8f;
                    Place(c);
                    if((c.t.position-p).sqrMagnitude>=20*20&&!SpawnVisible(c.t.position,72)&&SpawnClear(c)){i++;break;}
                    c.lane=-1;
                }
                c.t.gameObject.SetActive(c.lane>=0);
            }
            budget=PeakTrafficPolicy.ParkedBudget(quality);i=0;
            foreach(var c in cars)
            {
                if(!c.parked)continue;
                if(c.actor.Frozen&&c.t.gameObject.activeSelf){i++;continue;}
                if(c.actor.Detached||c.actor.Reserved){if(c.actor.CanRecycle){c.actor.ResetForPool();c.lane=-1;c.t.gameObject.SetActive(false);}else continue;}
                if(c.lane>=0&&(c.t.position-p).sqrMagnitude<135*135&&i<budget){i++;continue;}
                c.lane=-1;c.t.gameObject.SetActive(false);
                if(p.y<110&&i<budget)for(int attempt=0;attempt<3;attempt++)
                {
                    c.lane=Find(15,125,true,c);if(c.lane<0)break;c.along=Random.Range(.18f,.82f);Place(c);
                    if((c.t.position-p).sqrMagnitude>=12*12&&!SpawnVisible(c.t.position,45)&&SpawnClear(c)&&!cars.Any(o=>o!=c&&o.parked&&o.lane>=0&&(o.t.position-c.t.position).sqrMagnitude<36)){i++;break;}
                    c.lane=-1;
                }
                c.t.gameObject.SetActive(c.lane>=0);
            }
            budget=Mathf.Min(36,Mathf.RoundToInt(PeakTrafficPolicy.WalkerBudget(quality)*CityDistricts.PedestrianDensity(AreaAt(p))));i=0;
            foreach(var w in walkers)
            {
                if(w.actor.Frozen&&w.t.gameObject.activeSelf){i++;continue;}
                if(w.actor.Detached||w.actor.Reserved){if(w.actor.CanRecycle){w.actor.ResetForPool();w.lane=-1;w.t.gameObject.SetActive(false);}else continue;}
                if(w.lane>=0&&(w.t.position-p).sqrMagnitude<130*130&&i<budget){i++;continue;}
                // Check only when recycling a walker, not every rendered frame. A bounded retry avoids
                // sidewalk actors spawning inside a wall, prop, parked car or another civilian.
                w.t.gameObject.SetActive(false);w.lane=-1;w.turnTime=0;w.pace=1;
                if(p.y<90&&i<budget)for(int attempt=0;attempt<5;attempt++)
                {
                    w.lane=Find(15,115,true);w.along=Random.Range(.08f,.92f);
                    if(w.lane<0)break;
                    Place(w);
                    WalkerSpawnChecks++;
                    if((w.t.position-p).sqrMagnitude>10*10&&!SpawnVisible(w.t.position,30)&&WalkerClear(w.t.position)){i++;break;}
                    w.lane=-1;
                }
                w.t.gameObject.SetActive(w.lane>=0);
            }
        }
        if(Time.time>=nextTrafficPlan){nextTrafficPlan=Time.time+.10f;PlanTraffic();}
        foreach(var c in cars)
        {
            if(c.trailerCollider)c.trailerCollider.enabled=!c.actor.IsHeld&&!c.actor.VisualDestroyed;
            if(c.lane<0||c.actor.Detached||c.parked||c.actor.Frozen)
            {
                if(c.lane<0||c.actor.Detached)ReleaseJunction(c);
                if(c.actor.Frozen){c.now=0;c.strada?.Move(0,dt,true);}continue;
            }
            var l=lanes[c.lane];float length=Mathf.Max(.1f,Vector3.Distance(l.a,l.b)),remaining=(1-c.along)*length;
            // Never take an intersection whose exit is blocked. Reserve before crossing the bar,
            // then clear the actual junction even if the light changes while crossing.
            if(c.committed&&c.lane!=c.reservationLane&&c.reservationTravel>Mathf.Max(5,c.rear+3))ReleaseJunction(c);
            bool stop=false;float margin=0,want=c.want;
            if(l.junction!=0&&!c.committed)
            {
                margin=PeakTrafficPolicy.StopMargin(l.crossWidth,c.length,length);
                if(c.planned<0&&remaining<48)c.planned=Next(c.lane,c);
                if(remaining<margin+30)
                {
                    var signal=PeakTrafficPolicy.Signal(PeakTrafficPolicy.EastWest(l.b-l.a),TrafficTime);
                    bool blocked=JunctionBlocked(c,l);
                    stop=PeakTrafficPolicy.MustStop(signal,false,blocked,l.junction==1);
                    if(stop)want=Mathf.Min(want,PeakTrafficPolicy.StopSpeed(Mathf.Max(0,remaining-margin)));
                    else if(remaining<margin+1.3f)
                    {
                        c.committed=true;c.reservationLane=c.lane;c.reservationCell=l.signalCell;c.reservationTravel=0;junctionOwners[l.signalCell]=c;
                    }
                }
            }
            c.waiting=stop&&remaining-margin<1.1f;
            c.now=Mathf.MoveTowards(c.now,want,dt*(want<c.now?PeakTrafficPolicy.Braking:PeakTrafficPolicy.Acceleration));
            float step=c.now*dt;
            if(Transport!=null)
            {
                float gap=Transport.ResponderForwardGap(c.t.position,(l.b-l.a).normalized,c.length*.5f,1.15f,null);
                if(step>Mathf.Max(0,gap-.65f)){step=Mathf.Max(0,gap-.65f);c.now=Mathf.Min(c.now,step/dt);}
            }
            if(stop&&step>=Mathf.Max(0,remaining-margin))
            {
                // A finite integration step cannot overshoot a red/blocked stop line.
                step=Mathf.Max(0,remaining-margin);c.now=0;c.waiting=true;
            }
            foreach(var lead in cars)
            {
                if(lead==c||lead.parked||lead.actor.Detached||lead.lane!=c.lane||lead.along<=c.along)continue;
                float gap=(lead.along-c.along)*length-lead.rear-c.length*.5f;
                if(step>Mathf.Max(0,gap-1.1f)){step=Mathf.Max(0,gap-1.1f);c.now=Mathf.Min(c.now,lead.now);}
            }
            if(c.committed&&c.lane!=c.reservationLane)c.reservationTravel+=step;
            c.along+=step/length;
            if(c.along>=1)
            {
                int next=c.planned>=0?c.planned:Next(c.lane,c);float excess=(c.along-1)*length;c.planned=-1;
                if(next<0&&c.actor.Reserved){c.along=1;c.now=0;ReleaseJunction(c);}
                else
                {
                    c.lane=next;
                    if(next<0){ReleaseJunction(c);c.t.gameObject.SetActive(false);continue;}
                    c.along=Mathf.Clamp01(excess/Mathf.Max(.1f,Vector3.Distance(lanes[next].a,lanes[next].b)));
                }
            }
            Place(c,dt);c.strada?.Move(c.now,dt,c.waiting||want<c.now-.35f||c.now<.15f);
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
#if PEAK_AUTOTEST
    float testTrafficClock=-1;
    // Deterministic setup at a real resident signal-controlled NYC lane; then use the
    // normal City's Update/PlanTraffic/Place path under the shared signal clock.
    public System.Collections.IEnumerator TrafficRuntimeTest(System.Action<bool,string> result)
    {
        var focus=player.transform.position;
        int signalLane=-1;float best=float.MaxValue;
        for(int i=0;i<lanes.Count;i++)
        {
            var l=lanes[i];float len=Vector3.Distance(l.a,l.b),d=(l.b-focus).sqrMagnitude;
            // This test measures signal release on an unobstructed approach. Keep
            // the hero outside the car's 26m obstacle detection corridor.
            var heading=(l.b-l.a).normalized;
            var stopAt=Vector3.Lerp(l.a,l.b,1-PeakTrafficPolicy.StopMargin(l.crossWidth,5,len)/Mathf.Max(.1f,len))
                +Vector3.Cross(Vector3.up,heading)*l.width*.16f;
            if(l.junction==2&&len>32&&d>30*30&&(stopAt-focus).sqrMagnitude>29*29&&d<best){signalLane=i;best=d;}
        }
        var test=cars.FirstOrDefault(c=>!c.parked&&!c.trailer&&c.strada!=null&&!c.actor.Detached&&!c.actor.Reserved);
        var lead=cars.FirstOrDefault(c=>c!=test&&!c.parked&&!c.trailer&&c.strada!=null&&!c.actor.Detached&&!c.actor.Reserved);
        if(signalLane<0||test==null||lead==null){result(false,"no suitable live signal or model");yield break;}
        var saved=cars.Where(c=>!c.actor.Detached&&!c.actor.Reserved).Select(c=>(car:c,hasLane:c.lane>=0,
            a:c.lane>=0?lanes[c.lane].a:Vector3.zero,b:c.lane>=0?lanes[c.lane].b:Vector3.zero,
            along:c.along,now:c.now,want:c.want,active:c.t.gameObject.activeSelf)).ToArray();
        try
        {
            foreach(var old in saved){ReleaseJunction(old.car);old.car.lane=-1;old.car.planned=-1;old.car.t.gameObject.SetActive(false);}
            nextCheck=Time.time+15;nextTrafficPlan=0;
            var l=lanes[signalLane];float len=Vector3.Distance(l.a,l.b);
            float margin=PeakTrafficPolicy.StopMargin(l.crossWidth,test.length,len),bar=1-margin/len;
            test.lane=signalLane;test.along=bar;test.now=4;test.want=10;test.planned=Next(signalLane,test);
            bool east=PeakTrafficPolicy.EastWest(l.b-l.a);testTrafficClock=east?25:1;
            if(test.planned<0){result(false,"signal lane has no directed exit");yield break;}
            Place(test);test.t.gameObject.SetActive(true);
            for(int i=0;i<5;i++)yield return null;
            if(test.now>.05f||!test.waiting||test.along>bar+.003f||test.committed){result(false,"red stop failed");yield break;}
            // Real same-lane leader, stopped at the signal. Verify hard following gap.
            signalLane=test.lane;l=lanes[signalLane];len=Vector3.Distance(l.a,l.b);
            lead.lane=signalLane;lead.along=test.along;lead.now=0;lead.planned=Next(signalLane,lead);Place(lead);lead.t.gameObject.SetActive(true);
            float gapFloor=lead.rear+test.length*.5f+1.1f;
            test.along=Mathf.Max(0,lead.along-(gapFloor+.06f)/len);test.now=9;Place(test);nextTrafficPlan=0;
            for(int i=0;i<6;i++)yield return null;
            if((lead.along-test.along)*len<gapFloor-.03f||test.now>1.2f){result(false,"following gap failed");yield break;}
            lead.lane=-1;lead.t.gameObject.SetActive(false);ReleaseJunction(lead);
            test.along=bar;test.now=0;Place(test);testTrafficClock=east?1:25;nextTrafficPlan=0;
            for(int i=0;i<18;i++)yield return null;
            // Use metres rather than a fraction of a street segment: NYC block
            // lengths vary substantially. At 30Hz with acceleration 2.6 m/s²
            // the expected unobstructed displacement in 18 frames is ~.49m.
            float travelled=(test.along-bar)*len;
            if(test.now<.9f||!test.committed||travelled<.30f){
                result(false,$"green release failed: speed={test.now:F2} wanted={test.want:F2} committed={test.committed} distance={travelled:F3}m laneLength={len:F1} light={PeakTrafficPolicy.Signal(east,TrafficTime)} blocked={JunctionBlocked(test,l)} waiting={test.waiting}");yield break;
            }
            // The car has claimed its junction. Place it just before the boundary and let
            // the next normal gameplay frame carry it onto the planned directed successor.
            int successor=test.planned;if(successor<0){result(false,"missing route");yield break;}
            var end=lanes[test.lane].b;
            test.along=.9999f;test.now=5;Place(test);
            yield return null;yield return null;
            if(test.lane!=successor||(lanes[test.lane].a-end).sqrMagnitude>4.01f){result(false,"directed route transition failed");yield break;}
            result(true,"real red stop, following gap, green release and connected successor");
        }
        finally
        {
            testTrafficClock=-1;junctionOwners.Clear();
            foreach(var old in saved)
            {
                var c=old.car;c.committed=false;c.waiting=false;c.reservationLane=-1;c.planned=-1;c.reservationTravel=0;
                c.lane=old.hasLane?lanes.FindIndex(l=>l.a==old.a&&l.b==old.b):-1;c.along=old.along;c.now=old.now;c.want=old.want;
                if(c.lane>=0)Place(c);c.t.gameObject.SetActive(old.active&&c.lane>=0);
            }
            nextCheck=0;nextTrafficPlan=0;
        }
    }
#endif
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
