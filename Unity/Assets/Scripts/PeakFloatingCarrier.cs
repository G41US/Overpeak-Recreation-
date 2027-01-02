using UnityEngine;

// Route actors use the same CityInteractable as ordinary traffic: grab, hold,
// release and damage. The route owner stops driving while detached.
public sealed class PeakFloatingCarrier : MonoBehaviour
{
    CityInteractable actor; Rigidbody body; BoxCollider shape; Collider floor;
    Transform wreck;Material mat,wakeMaterial;TrailRenderer[] wakes;bool boat;float sinkingVelocity,wreckTilt;
    public CityInteractable Actor=>actor;
    public bool IsWreck=>actor&&actor.VisualDestroyed;
    public bool WreckVisible=>wreck&&wreck.gameObject.activeInHierarchy;
    // Only river/ocean boats may ignore this exact artificial backdrop slab.
    // Real shoreline/deck/building colliders never pass this predicate.
    public bool IgnoreCarryFloor(Collider candidate,Vector3 at)=>boat&&candidate&&candidate==floor&&CityGame.Instance&&CityGame.Instance.City&&CityGame.Instance.City.IsBackdropWater(at);
    public float WreckAt{get;private set;}=-1;
    public void Begin(CityInteractable a,BoxCollider collider,bool floating)
    {
        actor=a;body=GetComponent<Rigidbody>();shape=collider;boat=floating;
        var f=GameObject.Find("Safety floor");if(f)floor=f.GetComponent<Collider>();
        var shader=Shader.Find("Standard");if(!shader)return;
        mat=new Material(shader){name="Recovered wreck palette",color=boat?new Color(.28f,.31f,.33f):new Color(.58f,.14f,.08f)};
        mat.SetFloat("_Metallic",boat?.28f:0);mat.SetFloat("_Glossiness",.18f);
        var root=new GameObject("Recovered wreck geometry").transform;root.SetParent(transform,false);
        if(boat)PeakLandmarkMeshes.Visual("Original boat destroyed piece 809",root,809,mat,shape.center,shape.size*.70f);
        else
        {
            PeakLandmarkMeshes.Visual("Original balloon damaged basket 985",root,985,mat,new Vector3(0,1.4f,0),new Vector3(2.25f,2.3f,2.25f));
            PeakLandmarkMeshes.Visual("Original balloon damaged fabric 792",root,792,mat,new Vector3(1,8,0),new Vector3(6,10,2));
        }
        wreck=root;wreck.gameObject.SetActive(false);
        if(boat){
            var wakeShader=Shader.Find("Sprites/Default");if(wakeShader){wakeMaterial=new Material(wakeShader){color=Color.white};wakes=new TrailRenderer[2];
            for(int i=0;i<2;i++){var foam=new GameObject("Waterline wake");foam.transform.SetParent(transform,false);foam.transform.localPosition=new Vector3((i==0?-.25f:.25f)*shape.size.x,-.23f,shape.center.z-shape.size.z*.40f);var trail=wakes[i]=foam.AddComponent<TrailRenderer>();trail.sharedMaterial=wakeMaterial;trail.time=1.7f;trail.startWidth=.42f;trail.endWidth=1.4f;trail.minVertexDistance=.30f;trail.startColor=new Color(.78f,.92f,1,.55f);trail.endColor=new Color(.75f,.93f,1,0);trail.emitting=false;trail.alignment=LineAlignment.View;}}
        }
    }
    public void RouteWake(bool on){if(wakes!=null)foreach(var trail in wakes)if(trail){if(trail.emitting&&!on)trail.Clear();trail.emitting=on;}}
    void OnDisable()=>RouteWake(false);
    public void ResetRoute()
    {
        RouteWake(false);
        if(wreck)wreck.gameObject.SetActive(false);WreckAt=-1;sinkingVelocity=wreckTilt=0;
        if(actor)actor.ResetForPool();
        IgnoreFloor();
    }
    public void IgnoreFloor()
    {
        if(boat&&shape&&floor&&shape.enabled&&gameObject.activeInHierarchy&&!Physics.GetIgnoreCollision(shape,floor))Physics.IgnoreCollision(shape,floor,true);
    }
    public bool MayReturn(Vector3 player)
    {
        if(!actor||actor.IsHeld)return false;
        if(IsWreck)
            return WreckAt>=0&&Time.time-WreckAt>12&&(player-transform.position).sqrMagnitude>120*120;
        return actor.CanRecycle&&(player-transform.position).sqrMagnitude>100*100;
    }
    void FixedUpdate()
    {
        if(!actor)return;IgnoreFloor();
        if(actor.Detached)RouteWake(false);
        if(actor.IsHeld)return;
        if(actor.VisualDestroyed)
        {
            if(WreckAt<0){WreckAt=Time.time;if(wreck)wreck.gameObject.SetActive(true);}
            if(boat){var p=transform.position;p.y=Mathf.MoveTowards(p.y,PeakWaterMovement.Surface-1.5f,Time.fixedDeltaTime*.30f);transform.position=p;}
            else if(transform.position.y>1)
            {
                sinkingVelocity=Mathf.Min(22,sinkingVelocity+6*Time.fixedDeltaTime);transform.position-=Vector3.up*sinkingVelocity*Time.fixedDeltaTime;
                var city=CityGame.Instance?.City;if(city&&city.IsBackdropWater(transform.position)&&transform.position.y<PeakWaterMovement.Surface)transform.position=new Vector3(transform.position.x,PeakWaterMovement.Surface,transform.position.z);
            }
            wreckTilt=Mathf.MoveTowards(wreckTilt,boat?42:25,Time.fixedDeltaTime*12);
            if(wreck)wreck.localRotation=Quaternion.Euler(0,0,wreckTilt);
            return;
        }
        // Released hulls float and lose their throw momentum gradually, rather
        // than route-teleporting or falling through the water surface.
        if(boat&&actor.Detached&&body&&!body.isKinematic)
        {
            var city=CityGame.Instance?.City;var p=transform.position;
            if(city&&city.IsBackdropWater(p)&&p.y<PeakWaterMovement.Surface+.6f)
            {
                var v=body.linearVelocity;float y=(PeakWaterMovement.Surface+.30f-p.y)*7-v.y*2.8f+9.81f;
                body.AddForce(Vector3.up*Mathf.Clamp(y,-16,35),ForceMode.Acceleration);
                body.AddForce(new Vector3(-v.x,0,-v.z)*.40f,ForceMode.Acceleration);
                body.angularVelocity*=Mathf.Exp(-Time.fixedDeltaTime*1.4f);
            }
        }
    }
    void OnDestroy(){if(mat)Destroy(mat);if(wakeMaterial)Destroy(wakeMaterial);}
}

// A breakable section of the checked rail corridor, with a bounded gap and
// bent geometry rather than a disappearing whole railway. Native VAT fracture
// mesh is not used: it is not an intact track shape without its original VAT.
public sealed class PeakRailSection : MonoBehaviour
{
    public float Distance{get;private set;}
    public bool Broken=>until>0;
    float until,health=105;BoxCollider shape;Transform intact,damaged;
    public void Begin(float routeDistance,Vector3 a,Vector3 b,Material material)
    {
        Distance=routeDistance;transform.SetPositionAndRotation((a+b)*.5f,Quaternion.LookRotation(b-a,Vector3.up));
        float length=Vector3.Distance(a,b);shape=gameObject.AddComponent<BoxCollider>();shape.center=new Vector3(0,-.12f,0);shape.size=new Vector3(2.0f,.25f,length);
        intact=new GameObject("Continuous rails").transform;intact.SetParent(transform,false);
        damaged=new GameObject("Bent disconnected rails").transform;damaged.SetParent(transform,false);
        foreach(int side in new[]{-1,1})
        {
            Piece(intact,new Vector3(side*.76f,-.14f,0),new Vector3(.10f,.12f,length),0,material);
            float shortLen=Mathf.Max(.4f,length*.30f);
            Piece(damaged,new Vector3(side*.80f,-.30f,-length*.5f+shortLen*.5f),new Vector3(.12f,.15f,shortLen),side*7,material);
            Piece(damaged,new Vector3(side*.65f,-.45f,length*.5f-shortLen*.5f),new Vector3(.12f,.15f,shortLen),-side*10,material);
        }
        for(int i=-1;i<=1;i++)Piece(intact,new Vector3(0,-.22f,i*length*.33f),new Vector3(1.9f,.08f,.18f),0,material);
        damaged.gameObject.SetActive(false);
    }
    static void Piece(Transform parent,Vector3 p,Vector3 scale,float yaw,Material material)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.transform.SetParent(parent,false);go.transform.localPosition=p;go.transform.localScale=scale;go.transform.localRotation=Quaternion.Euler(0,yaw,yaw==0?0:6*Mathf.Sign(yaw));go.GetComponent<Renderer>().sharedMaterial=material;var c=go.GetComponent<Collider>();c.enabled=false;Destroy(c);
    }
    public void Hit(float strength)
    {
        if(Broken||strength<=0||float.IsNaN(strength)||float.IsInfinity(strength))return;
        health-=strength;if(health>0){CityGame.Instance?.IncidentFx?.Burst(transform.position,false);return;}
        until=Time.time+30;shape.enabled=false;intact.gameObject.SetActive(false);damaged.gameObject.SetActive(true);
        CityGame.Instance?.IncidentFx?.ShatterStructure(transform.position,transform.forward,true);
    }
    public void Tick(Vector3 hero, bool trainClose)
    {
        if(Broken&&Time.time>=until&&(!trainClose||Time.time>=until+6)){until=0;health=105;intact.gameObject.SetActive(true);damaged.gameObject.SetActive(false);}
        bool near=(hero-transform.position).sqrMagnitude<950*950;if(gameObject.activeSelf!=near)gameObject.SetActive(near);
        shape.enabled=near&&!Broken;
    }
}
