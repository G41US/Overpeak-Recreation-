using System.Collections.Generic;
using OverPeak.World;
using UnityEngine;
using UnityEngine.EventSystems;

// Flight, camera, powers and touch input. Root pivot is at the feet; GameHud draws the buttons at the pads' places.
[RequireComponent(typeof(CharacterController))]
public sealed class PeakPlayer : MonoBehaviour
{
    public Vector3 spawn;
    public CityStreamer city;
    public float lookSpeed = 1;
    public bool Flying { get; private set; } = true;
    public float AttackTime { get; private set; }
    public float Speed { get; private set; }
    public Camera View { get; private set; }

    public enum Pad { Walk, Look, Lift, Drop, Boost, Fly, Beam, Pulse, Reset, Punch }
    readonly Dictionary<int, Pad> fingers = new Dictionary<int, Pad>();
    readonly Rect[] pads = new Rect[10];
    readonly Collider[] targets = new Collider[160];
    readonly HashSet<GameObject> struck = new HashSet<GameObject>();
    CharacterController body;
    Vector3 velocity, mouse;
    Vector2 movement, drag, touchMovement, stickVisual;
    Pad mousePad; bool mouseDown;
    float yaw, pitch, heading, flightPitch, turnSide; Vector2 glide; // yaw and pitch are the camera's, heading is the hero's
    float tuck, slideTuck, slipTuck;
    float vertical, nextHit, nextPunch, nextPulse, unit;
    float chaseDistance=5.4f;
    public Vector3 Velocity => velocity;
    public float Yaw => heading;          // where his body faces
    public float Pitch => flightPitch;    // how steeply he really flies, positive down, 0 in a hover
    public float LookYaw => yaw;          // the camera
    public float LookPitch => pitch;
    public Vector2 Stick => movement;
    public Vector2 StickVisual => stickVisual;
    public float Unit => unit;
    public bool Locked => locked;
    public bool Holding => heldDrone;
    public float HitFlash { get; private set; }
    public Rect PadRect(Pad p) => pads[(int)p];
    public bool Pressed(Pad p) => p==Pad.Boost ? locked : p==Pad.Punch ? turbo||Time.time<AttackTime : p==Pad.Beam ? beam : p==Pad.Pulse ? heldDrone : false;
    bool lift, drop, boost, beam, jump, pulse, toggleFlight, reset, punch;
    bool turbo, locked; Vector2 lockVector=Vector2.up;
    public bool Turbo { get; private set; }
    public float Strafe { get; private set; }
    PatrolDrone heldDrone;
    LineRenderer ray, ring;
    Material energy;
    readonly List<RaycastResult> overUi = new List<RaycastResult>();
    const int Mask = Physics.DefaultRaycastLayers;

    void Start()
    {
        body = GetComponent<CharacterController>();
        body.height = 1.88f;
        body.center = Vector3.up * .95f;
        body.radius = .42f;
        body.skinWidth = .045f;
        body.stepOffset = .34f;
        body.minMoveDistance = 0;
        // Ignore Raycast keeps the camera and powers from targeting this capsule.
        gameObject.layer = 2;
        View = Camera.main;
        if (!View) { // scene without a camera
            View = new GameObject("Flight camera", typeof(Camera)).GetComponent<Camera>();
            View.tag = "MainCamera";
            if (!FindAnyObjectByType<AudioListener>()) View.gameObject.AddComponent<AudioListener>();
        }
        View.nearClipPlane = .1f;
        View.farClipPlane = 8000;
        Shader shader = Shader.Find("Sprites/Default");
        if (!shader) shader = Shader.Find("Unlit/Color");
        if (shader) {
            energy = new Material(shader);
            ray = Effect("Beam", 2, .12f);
            ring = Effect("Shock wave", 48, .3f);
            ring.loop = true;
        }
        Respawn();
    }

    LineRenderer Effect(string label, int count, float width)
    {
        var line = new GameObject(label).AddComponent<LineRenderer>();
        line.transform.SetParent(transform,false);
        line.useWorldSpace = true;
        line.sharedMaterial = energy;
        line.positionCount = count;
        line.widthMultiplier = width;
        line.startColor = new Color(1,.92f,.56f);
        line.endColor = new Color(1,.26f,.04f);
        line.enabled = false;
        return line;
    }

    public void Respawn() => MoveTo(spawn);

    public void MoveTo(Vector3 place)
    {
        body.enabled = false;
        transform.SetPositionAndRotation(place, Quaternion.identity);
        body.enabled = true;
        Flying = true;
        velocity = Vector3.zero;
        Speed = vertical = yaw = heading = flightPitch = tuck = slideTuck = slipTuck = AttackTime = nextPunch = nextPulse = nextHit = 0;
        pitch = 11;
        if (ring) ring.enabled = false;
        if (ray) ray.enabled = false;
        ReleaseInput(); heldDrone=null;
        GetComponent<RecoveredFlightHero>()?.ResetPose();
    }

    // Called when a menu opens: fingers that are still down must not keep steering afterwards.
    public void ReleaseInput() { fingers.Clear(); locked=false; movement=touchMovement=stickVisual=glide=Vector2.zero; turnSide=0; mouseDown=false; beam=false; }

    void Layout() {
        Rect safe=Screen.safeArea;
        float u=Mathf.Pow(Screen.width/800f,.9f)*Mathf.Pow(Screen.height/600f,.1f);
        unit=60*u;
        float left=safe.xMin,right=safe.xMax,bottom=Screen.height-safe.yMin,middle=(Screen.height-safe.yMax+Screen.height-safe.yMin)*.5f;
        void Place(Pad p,float x,float y,float w,float h) => pads[(int)p]=new Rect(x-w*u/2,y-h*u/2,w*u,h*u);
        Place(Pad.Walk,left+125*u,bottom-121.5f*u,250,243);
        Place(Pad.Fly,left+33*u,middle-47*u,62,62);
        Place(Pad.Boost,left+125*u,bottom-271*u,Flying?40:0,Flying?40:0);
        Place(Pad.Punch,right-60*u,bottom-60*u,100,100);
        Place(Pad.Beam,right-37.5f*u,bottom-159.8f*u,55,55);
        Place(Pad.Pulse,right-170.1f*u,bottom-42*u,55,55);
        pads[(int)Pad.Look]=pads[(int)Pad.Lift]=pads[(int)Pad.Drop]=pads[(int)Pad.Reset]=new Rect();
    }

    Pad Pick(Vector2 point)
    {
        for(int i=0;i<pads.Length;i++)if(pads[i].width>0&&pads[i].Contains(point))return (Pad)i;
        return Pad.Look;
    }
    // Asks the interface itself: IsPointerOverGameObject only knows a new finger once the event system has run this frame.
    bool OverUi(Vector2 screenPoint)
    {
        var events=EventSystem.current;if(!events)return false;
        events.RaycastAll(new PointerEventData(events){position=screenPoint},overUi);
        return overUi.Count>0;
    }
    void ReadStick(Vector2 point)
    {
        float radius=65*(unit/60);
        var v=(point-pads[(int)Pad.Walk].center)/Mathf.Max(1,radius);v.y=-v.y;
        stickVisual=Vector2.ClampMagnitude(v,1);
        float amount=Mathf.Clamp01((v.magnitude-.09f)/.91f);
        touchMovement=v.normalized*amount;
        if(locked&&touchMovement.sqrMagnitude>.01f)lockVector=touchMovement;
    }
    void Pointer(Pad p,Vector2 point,Vector2 delta,bool begin,ref bool lockToggle)
    {
        switch(p)
        {
            case Pad.Walk:ReadStick(point);break;
            case Pad.Look:drag+=delta;break;
            case Pad.Boost:if(begin)lockToggle=true;break;
            case Pad.Lift:lift=true;jump|=begin;break;
            case Pad.Drop:drop=true;break;
            case Pad.Fly:toggleFlight|=begin;break;
            case Pad.Beam:beam=true;break;
            case Pad.Pulse:pulse|=begin;break;
            case Pad.Punch:if(Flying)turbo=true;else punch|=begin;break;
            case Pad.Reset:reset|=begin;break;
        }
    }
    void ReadInput()
    {
        Layout();movement=drag=Vector2.zero;
        lift=drop=boost=beam=jump=pulse=toggleFlight=reset=punch=turbo=false;
        bool lockToggle=false,usingStick=false;
        float degrees=163.3f/Mathf.Max(330,Mathf.Min(Screen.width,Screen.height)); // per pixel, the same swipe on every screen
        for(int i=0;i<Input.touchCount;i++)
        {
            var t=Input.GetTouch(i);var point=new Vector2(t.position.x,Screen.height-t.position.y);
            bool begin=t.phase==TouchPhase.Began;
            if(begin){if(OverUi(t.position))fingers.Remove(t.fingerId);else fingers[t.fingerId]=Pick(point);}
            if(t.phase==TouchPhase.Ended||t.phase==TouchPhase.Canceled){fingers.Remove(t.fingerId);continue;}
            if(!fingers.TryGetValue(t.fingerId,out Pad p))continue;
            usingStick|=p==Pad.Walk;
            Pointer(p,point,begin?Vector2.zero:t.deltaPosition*degrees,begin,ref lockToggle);
        }
        if(Input.touchCount==0)
        {
            fingers.Clear();Vector3 pos=Input.mousePosition;
            var point=new Vector2(pos.x,Screen.height-pos.y);
            bool begin=Input.GetMouseButtonDown(0);
            if(begin){mouseDown=!OverUi(pos);mousePad=Pick(point);}
            if(!Input.GetMouseButton(0))mouseDown=false;
            if(mouseDown)
            {
                usingStick|=mousePad==Pad.Walk;
                Pointer(mousePad,point,begin?Vector2.zero:(Vector2)(pos-mouse)*degrees,begin,ref lockToggle);
            }
            if(Input.GetMouseButton(1)&&!Input.GetMouseButtonDown(1))drag+=(Vector2)(pos-mouse)*degrees;
        }else mouseDown=false;
        mouse=Input.mousePosition;
        if(!usingStick&&!locked){touchMovement=stickVisual=Vector2.zero;}
        if(lockToggle&&Flying)
        {
            locked=!locked;
            if(locked)
            {
                lockVector=touchMovement.sqrMagnitude>.01f?touchMovement:Vector2.up;
                if(!usingStick){touchMovement=lockVector;stickVisual=lockVector;}
            }
            else if(!usingStick)touchMovement=stickVisual=Vector2.zero;
        }
        movement=locked&&touchMovement.sqrMagnitude<.01f?lockVector:touchMovement;
        int Held(KeyCode k)=>Input.GetKey(k)?1:0;
        movement+=new Vector2(Held(KeyCode.D)+Held(KeyCode.RightArrow)-Held(KeyCode.A)-Held(KeyCode.LeftArrow),Held(KeyCode.W)+Held(KeyCode.UpArrow)-Held(KeyCode.S)-Held(KeyCode.DownArrow));
        movement=Vector2.ClampMagnitude(movement,1);
        boost|=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
        turbo|=Flying&&Input.GetKey(KeyCode.Space);
        toggleFlight|=Input.GetKeyDown(KeyCode.T);beam|=Input.GetKey(KeyCode.E);punch|=Input.GetKeyDown(KeyCode.Q);pulse|=Input.GetKeyDown(KeyCode.R);reset|=Input.GetKeyDown(KeyCode.F9);
#if PEAK_AUTOTEST
        if(testing){movement=testStick;stickVisual=testStick;turbo=testTurbo;beam=lift=drop=pulse=punch=reset=toggleFlight=false;}
#endif
        Turbo=turbo;Strafe=movement.x;
    }

    void OnApplicationFocus(bool hasFocus){if(!hasFocus)ReleaseInput();}

    void Update()
    {
        if (Time.deltaTime<=0 || Screen.width==0 || Screen.height==0) return;
        ReadInput();
        if (reset || transform.position.y < -20) { Respawn(); return; }
        float dt=Mathf.Min(Time.deltaTime,.08f);
        yaw=Mathf.Repeat(yaw+Steering.Glide(ref glide.x,drag.x*lookSpeed,dt),360);
        float tilt=pitch-Steering.Glide(ref glide.y,drag.y*lookSpeed,dt);
        pitch=Mathf.Clamp(tilt,-78,80);if(pitch!=tilt)glide.y=0;
        Quaternion level=Quaternion.Euler(0,yaw,0);
        Quaternion look=Quaternion.Euler(pitch,yaw,0);
        if (toggleFlight) {
            Flying=!Flying;
            if(!Flying){locked=false;touchMovement=stickVisual=Vector2.zero;}
            vertical=0;
            if (Flying && body.isGrounded) velocity.y=12;
        }
        Turn(dt);
        Vector3 wish=level*Vector3.right*movement.x + (Flying?look:level)*Vector3.forward*movement.y;
        if (Flying) {
            // Camera-relative directional flight; original tuning is not recovered.
            if (transform.position.y>900) wish.y=Mathf.Min(wish.y,-.35f);
            velocity=Vector3.Lerp(velocity,Vector3.ClampMagnitude(wish,1)*(turbo?105:boost?45:32),1-Mathf.Exp(-8*dt));
        } else {
            velocity=Vector3.MoveTowards(Vector3.ProjectOnPlane(velocity,Vector3.up),wish*(boost?15:6),100*dt);
            vertical=body.isGrounded && vertical<=0 ? (jump?10:-2) : Mathf.Max(-70,vertical-27*dt);
            velocity.y=vertical;
        }
        // Never outrun the loader into a building that is not solid yet.
        if (city && !city.IsSolid(transform.position+velocity*.3f)) velocity*=Mathf.Exp(-9*dt);
        Vector3 before=transform.position;
        CollisionFlags flags=body.Move(velocity*dt);
        velocity=(transform.position-before)/dt;
        Speed=velocity.magnitude;
        if ((flags & CollisionFlags.Above)!=0) vertical=Mathf.Min(vertical,0);
        if(Flying&&(flags&CollisionFlags.Below)!=0&&wish.y<-.2f)velocity.y=0;
        flightPitch=Mathf.Lerp(flightPitch,Flying?Steering.Climb(velocity):0,1-Mathf.Exp(-8*dt));
    }

    // Powers aim with the camera, so he faces its way while using them; otherwise he turns to where the stick sends him.
    void Turn(float dt)
    {
        bool aiming=beam||punch||pulse||heldDrone||Time.time<AttackTime;
        float push=aiming?1:Mathf.InverseLerp(.06f,.4f,movement.magnitude); // a stick near its centre has no steady direction
        if(push>0)
        {
            float target=aiming?yaw:yaw+Mathf.Atan2(movement.x,movement.y)*Mathf.Rad2Deg;
            float way=Steering.Way(heading,target,ref turnSide);
            heading=Mathf.Repeat(heading+Steering.Step(way,push*(aiming?720:Flying?450:660),push*(aiming?18:Flying?8:14),dt),360);
        }
        else turnSide=0;
        transform.rotation=Quaternion.Euler(0,heading,0);
    }

    void LateUpdate()
    {
        if (!View || Time.deltaTime<=0) return;
        Quaternion aim=Quaternion.Euler(pitch,yaw,0);
        Vector3 focus=transform.position+Vector3.up*(Flying?1.4f:1.6f);
        float fast=Flying?Mathf.Clamp01((Speed-2)/23):0;float want=4.6f+2.4f*fast+(Flying&&Turbo?1.8f:0);
        chaseDistance=Mathf.Lerp(chaseDistance,want,1-Mathf.Exp(-3.8f*Time.deltaTime));
        Vector3 offset=aim*new Vector3(.3f,.9f+1.5f*fast,-chaseDistance);
        // In at once when something is in the way, back out gently. The second move keeps him from filling the view when
        // the ground stops the camera under him, the third looks past his shoulder when a wall leaves no room at all.
        Vector3 at=Reach(focus,offset,.22f,ref tuck),flat=new Vector3(offset.x,0,offset.z);
        float back=Mathf.Min(flat.magnitude,1.8f)-new Vector2(at.x-focus.x,at.z-focus.z).magnitude;
        at=Reach(at,flat.normalized*Mathf.Max(0,back),.2f,ref slideTuck);
        float close=1-Mathf.Clamp01((at-focus).magnitude/1.8f);
        at=Reach(at,aim*new Vector3(.55f,.3f,0)*close,.18f,ref slipTuck);
        View.transform.SetPositionAndRotation(at,aim);
        View.nearClipPlane=Mathf.Clamp((at-focus).magnitude*.1f,.08f,.6f); // a far plane of 8 km needs the near plane as deep as possible
#if PEAK_AUTOTEST
        if(TestSide){var middle=transform.position+Vector3.up*TestAim;View.transform.position=middle+Quaternion.Euler(0,heading+TestAngle,0)*Vector3.forward*TestRange+Vector3.up*TestRange*.17f;View.transform.LookAt(middle);View.fieldOfView=50;return;}
#endif
        View.fieldOfView=Mathf.Lerp(View.fieldOfView,65+fast*17+(Flying&&Turbo?13:0),1-Mathf.Exp(-6*Time.deltaTime));
        if (ray) ray.enabled=beam;
        if (beam) {
            Vector3 from=focus+transform.right*.32f;
            Ray sight=new Ray(View.transform.position,View.transform.forward);
            Vector3 to=Physics.Raycast(sight,out RaycastHit hit,350,Mask,QueryTriggerInteraction.Ignore)?hit.point:sight.GetPoint(350);
            if (Physics.Raycast(from,(to-from).normalized,out RaycastHit target,Vector3.Distance(from,to)+.12f,Mask,QueryTriggerInteraction.Ignore)) {
                to=target.point;
                if (Time.time>=nextHit) {
                    nextHit=Time.time+.11f;
                    ApplyHit(target.collider,18);
                }
            }
            if (ray) { ray.SetPosition(0,from); ray.SetPosition(1,to); }
        }
        if (punch && Time.time>=nextPunch) {
            nextPunch=Time.time+.43f;
            AttackTime=Time.time+.75f;
            Vector3 center=transform.position+Vector3.up;
            Vector3 forward=Flying?View.transform.forward:Quaternion.Euler(0,yaw,0)*Vector3.forward;
            int count=Physics.OverlapSphereNonAlloc(center+forward*1.45f,1.5f,targets,Mask,QueryTriggerInteraction.Ignore);
            Collider nearest=null;
            float best=float.PositiveInfinity;
            for (int i=0;i<count;i++) {
                Collider candidate=targets[i];
                targets[i]=null;
                if (!candidate || candidate.transform.IsChildOf(transform)) continue;
                Vector3 delta=candidate.ClosestPoint(center)-center;
                if (Vector3.Dot(delta,forward)<.12f*delta.magnitude || delta.sqrMagnitude>=best) continue;
                nearest=candidate;
                best=delta.sqrMagnitude;
            }
            if (nearest) ApplyHit(nearest,55);
        }
        // Lift/throw prototype; input mapping corresponds to the original UI.
        if(pulse&&Time.time>=nextPulse){
            AttackTime=Time.time+.75f;nextPulse=Time.time+.4f;
            if(heldDrone){heldDrone.IsHeld=false;heldDrone.Hit(100);heldDrone=null;}
            else {var r=new Ray(View.transform.position,View.transform.forward);if(Physics.SphereCast(r,1.2f,out RaycastHit hit,100,Mask,QueryTriggerInteraction.Ignore)){heldDrone=hit.collider.GetComponentInParent<PatrolDrone>();if(heldDrone)heldDrone.IsHeld=true;}}
        }
        if(heldDrone&&heldDrone.health>0)heldDrone.transform.position=Vector3.Lerp(heldDrone.transform.position,focus+View.transform.forward*12,1-Mathf.Exp(-12*Time.deltaTime));
        if(ring)ring.enabled=false;
    }

    // Moves the camera along a step as far as there is room; tuck remembers how much of the step is still held back.
    static Vector3 Reach(Vector3 from,Vector3 step,float radius,ref float tuck)
    {
        float full=step.magnitude;if(full<.001f){tuck=0;return from;}
        float blocked=Physics.SphereCast(from,radius,step/full,out RaycastHit wall,full,Mask,QueryTriggerInteraction.Ignore)?full-Mathf.Max(0,wall.distance-.06f):0;
        tuck=Mathf.Max(blocked,Mathf.Lerp(tuck,blocked,1-Mathf.Exp(-5*Time.deltaTime)));
        return from+step/full*Mathf.Max(0,full-tuck);
    }

    void ApplyHit(Collider target,float damage)
    {
        if (!target || target.transform.IsChildOf(transform)) return;
        HitFlash=Time.time+.13f;
        target.gameObject.SendMessage("Hit",damage,SendMessageOptions.DontRequireReceiver);
    }

#if PEAK_AUTOTEST
    bool testing,testTurbo; Vector2 testStick; [System.NonSerialized] public bool TestSide; [System.NonSerialized] public float TestAngle=115,TestRange=4.2f,TestAim=1;
    public void TestPose(float y,float p,bool fly,Vector2 stick,bool fast){testing=true;yaw=heading=y;pitch=p;glide=Vector2.zero;turnSide=0;Flying=fly;testStick=stick;testTurbo=fast;}
    public void TestOrbit(float cameraYaw,float cameraPitch){yaw=cameraYaw;pitch=cameraPitch;glide=Vector2.zero;}
#endif

    void OnDestroy()
    {
        if (energy) Destroy(energy);
    }
}

// The sums behind turning and orbiting. Each is exact for its frame, so 30 and 120 frames a second feel the same.
public static class Steering
{
    // How far the camera turns this frame. It trails the finger slightly, and what is left runs out in about .2 s.
    public static float Glide(ref float left,float drag,float dt)
    {
        const float rate=16;
        float before=left,keep=Mathf.Exp(-rate*dt);
        left=before*keep+drag*(1-keep)/(rate*dt);
        return before+drag-left;
    }
    // Degrees to turn by the shorter way. Near 180 a turn already under way keeps its side, or a trembling thumb would flip it.
    public static float Way(float from,float to,ref float side)
    {
        float way=Mathf.DeltaAngle(from,to);
        if(way*side<0&&Mathf.Abs(way)>160)way+=360*side;
        side=Mathf.Abs(way)<1?0:Mathf.Sign(way);
        return way;
    }
    // The part of that turn done in dt: a steady rate that eases in over the last rate/ease degrees.
    public static float Step(float way,float rate,float ease,float dt)
    {
        float size=Mathf.Abs(way),steady=Mathf.Clamp((size-rate/ease)/rate,0,dt);
        return Mathf.Sign(way)*(size-(size-rate*steady)*Mathf.Exp(-ease*(dt-steady)));
    }
    // Slope of the flight in degrees, positive down; it fades out with the speed so that a hover is level.
    public static float Climb(Vector3 v)=>-Mathf.Atan2(v.y,Mathf.Sqrt(v.x*v.x+v.z*v.z))*Mathf.Rad2Deg*Mathf.InverseLerp(1,8,v.magnitude);
}
