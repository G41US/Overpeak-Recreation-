using System.Collections.Generic;
using OverPeak.World;
using UnityEngine;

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
    float yaw, pitch, vertical, nextHit, nextPunch, nextPulse, unit;
    float chaseDistance=5.4f;
    public Vector3 Velocity => velocity;
    public float Yaw => yaw;
    public float Pitch => pitch;
    public Vector2 Stick => movement;
    public Vector2 StickVisual => stickVisual;
    public float Unit => unit;
    public bool Locked => locked;
    public bool Holding => heldDrone || heldWorld;
    public CityInteractable HeldWorld => heldWorld;
    public float HitFlash { get; private set; }
    public Rect PadRect(Pad p) => pads[(int)p];
    public bool Pressed(Pad p) => p==Pad.Boost ? locked : p==Pad.Punch ? turbo||Time.time<AttackTime : p==Pad.Beam ? beam : p==Pad.Pulse ? Holding : false;
    bool lift, drop, boost, beam, jump, pulse, toggleFlight, reset, punch;
    bool turbo, locked; Vector2 lockVector=Vector2.up;
    public bool Turbo { get; private set; }
    public string PowerPose {get;private set;}="";
    public float PowerPoseStarted {get;private set;}
    public float PowerPoseDuration {get;private set;}
    public bool PowerPoseActive => PowerPose!=""&&(Time.time<PowerPoseStarted+PowerPoseDuration||beam||Holding);
    void PosePower(string name,float duration){PowerPose=name;PowerPoseStarted=Time.time;PowerPoseDuration=duration;}
    bool wasBeam;
    public float Strafe { get; private set; }
    PatrolDrone heldDrone; CityInteractable heldWorld;
    LineRenderer ray, rayRight, ring;
    Material energy;
    const int Mask = Physics.DefaultRaycastLayers;

    void Start()
    {
        body = GetComponent<CharacterController>();
        body.height = 1.87f;
        body.center = Vector3.up * .95f;
        body.radius = .30f;
        body.skinWidth = .08f;
        body.stepOffset = .30f;
        body.minMoveDistance = .001f;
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
            ray = Effect("Left eye beam", 2, .075f);
            rayRight = Effect("Right eye beam", 2, .075f);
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
        if(heldWorld){heldWorld.Release(Vector3.zero);heldWorld=null;}
        if(heldDrone){heldDrone.IsHeld=false;heldDrone=null;}
        body.enabled = false;
        transform.SetPositionAndRotation(place, Quaternion.identity);
        body.enabled = true;
        Flying = true;
        velocity = Vector3.zero;
        Speed = vertical = yaw = AttackTime = nextPunch = nextPulse = nextHit = 0;
        pitch = 11;
        if (ring) ring.enabled = false;
        if (ray) ray.enabled = false;if(rayRight)rayRight.enabled=false;
        ReleaseInput(); heldDrone=null;PowerPose="";wasBeam=false;
        GetComponent<RecoveredFlightHero>()?.ResetPose();
    }

    // Called when a menu opens: fingers that are still down must not keep steering afterwards.
    public void ReleaseInput() { fingers.Clear(); locked=false; movement=touchMovement=stickVisual=Vector2.zero; mouseDown=false; beam=false; }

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
        for(int i=0;i<Input.touchCount;i++)
        {
            var t=Input.GetTouch(i);var point=new Vector2(t.position.x,Screen.height-t.position.y);
            bool begin=t.phase==TouchPhase.Began;
            if(begin)fingers[t.fingerId]=Pick(point);
            if(t.phase==TouchPhase.Ended||t.phase==TouchPhase.Canceled){fingers.Remove(t.fingerId);continue;}
            if(!fingers.TryGetValue(t.fingerId,out Pad p))continue;
            usingStick|=p==Pad.Walk;
            Pointer(p,point,t.deltaPosition*(163.3f/Mathf.Max(330,Mathf.Min(Screen.width,Screen.height))),begin,ref lockToggle);
        }
        if(Input.touchCount==0)
        {
            fingers.Clear();Vector3 pos=Input.mousePosition;
            var point=new Vector2(pos.x,Screen.height-pos.y);
            bool begin=Input.GetMouseButtonDown(0);
            if(begin){mouseDown=true;mousePad=Pick(point);}
            if(!Input.GetMouseButton(0))mouseDown=false;
            if(mouseDown)
            {
                usingStick|=mousePad==Pad.Walk;
                Pointer(mousePad,point,begin?Vector2.zero:(Vector2)(pos-mouse)*.229f,begin,ref lockToggle);
            }
            if(Input.GetMouseButton(1)&&!Input.GetMouseButtonDown(1))drag+=(Vector2)(pos-mouse)*.229f;
            mouse=pos;
        }else mouseDown=false;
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
        yaw=Mathf.Repeat(yaw+drag.x*lookSpeed,360);
        pitch=Mathf.Clamp(pitch-drag.y*lookSpeed,-78,80);
        Quaternion heading=Quaternion.Euler(0,yaw,0);
        Quaternion look=Quaternion.Euler(pitch,yaw,0);
        transform.rotation=heading;
        if (toggleFlight) {
            Flying=!Flying;
            if(!Flying){locked=false;touchMovement=stickVisual=Vector2.zero;}
            vertical=0;
            if (Flying && body.isGrounded) velocity.y=12;
        }
        Vector3 wish=heading*Vector3.right*movement.x + (Flying?look:heading)*Vector3.forward*movement.y;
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
    }

    void LateUpdate()
    {
        if (!View || Time.deltaTime<=0) return;
        Quaternion aim=Quaternion.Euler(pitch,yaw,0);
        Vector3 focus=transform.position+Vector3.up*(Flying?1.4f:1.6f);
        float fast=Flying?Mathf.Clamp01((Speed-2)/23):0;float want=4.6f+2.4f*fast+(Flying&&Turbo?1.8f:0);
        chaseDistance=Mathf.Lerp(chaseDistance,want,1-Mathf.Exp(-3.8f*Time.deltaTime));
        Vector3 offset=aim*new Vector3(.3f,.9f+1.5f*fast,-chaseDistance);
        if (Physics.SphereCast(focus,.22f,offset.normalized,out RaycastHit wall,offset.magnitude,Mask,QueryTriggerInteraction.Ignore))
            offset=offset.normalized*Mathf.Max(.05f,wall.distance-.06f);
        View.transform.SetPositionAndRotation(focus+offset,aim);
        View.nearClipPlane=Mathf.Clamp(offset.magnitude*.1f,.08f,.6f); // a far plane of 8 km needs the near plane as deep as possible
#if PEAK_AUTOTEST
        if(TestSide){View.transform.position=focus+Quaternion.Euler(0,yaw+115,0)*Vector3.forward*4.2f+Vector3.up*.5f;View.transform.LookAt(focus-Vector3.up*.3f);return;}
#endif
        View.fieldOfView=Mathf.Lerp(View.fieldOfView,(Flying?78:65)+fast*8+(Flying&&Turbo?9:0),1-Mathf.Exp(-6*Time.deltaTime));
        if(beam&&!wasBeam)PosePower("laserstart",2f);else if(!beam&&wasBeam&&PowerPose=="laserstart")PowerPose="";wasBeam=beam;
        if (ray) ray.enabled=beam;if(rayRight)rayRight.enabled=beam;
        if (beam) {
            Vector3 eyes=transform.position+Vector3.up*(Flying?1.38f:1.65f)+transform.forward*.12f;
            Vector3 from=eyes-transform.right*.075f,otherEye=eyes+transform.right*.075f;
            var visual=GetComponent<RecoveredFlightHero>();if(visual)visual.EyeOrigins(out from,out otherEye);
            Ray sight=new Ray(View.transform.position,View.transform.forward);
            Vector3 to=Physics.Raycast(sight,out RaycastHit hit,350,Mask,QueryTriggerInteraction.Ignore)?hit.point:sight.GetPoint(350);
            if (Physics.Raycast(from,(to-from).normalized,out RaycastHit target,Vector3.Distance(from,to)+.12f,Mask,QueryTriggerInteraction.Ignore)) {
                to=target.point;
                if (Time.time>=nextHit) {
                    nextHit=Time.time+.11f;
                    ApplyHit(target.collider,18);
                }
            }
            if (ray) { ray.SetPosition(0,from); ray.SetPosition(1,to); } if(rayRight){rayRight.SetPosition(0,otherEye);rayRight.SetPosition(1,to);}
        }
        if (punch && Time.time>=nextPunch) {
            nextPunch=Time.time+.43f;
            AttackTime=Time.time+.75f;
            if(Flying)PosePower("airpunch",.75f);else if(boost)PosePower("chargepunch",.9f);
            Vector3 center=transform.position+Vector3.up;
            Vector3 forward=Flying?View.transform.forward:transform.forward;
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
            if (nearest) ApplyHit(nearest,boost?90:55);
        }
        // Lift/throw interacts with actual traffic, civilians, street props and patrol targets.
        if(pulse&&Time.time>=nextPulse){
            AttackTime=Time.time+.75f;nextPulse=Time.time+.4f;
            if(heldWorld){PosePower("carthrow",1.1f);heldWorld.Release(View.transform.forward*(heldWorld.Type==CityInteractable.Kind.Person?8:36)+Vector3.up*3);heldWorld=null;}
            else if(heldDrone){PosePower("carthrow",1.1f);heldDrone.IsHeld=false;heldDrone.Hit(100);heldDrone=null;}
            else
            {
                var r=new Ray(View.transform.position,View.transform.forward);
                if(Physics.SphereCast(r,.8f,out RaycastHit hit,100,Mask,QueryTriggerInteraction.Ignore))
                {
                    var candidate=hit.collider.GetComponentInParent<CityInteractable>();
                    if(candidate && candidate.TryHold()){PosePower("carlift",.85f);heldWorld=candidate;CityGame.Instance?.Life?.ScareNearby(candidate.transform.position,12);}
                    else {heldDrone=hit.collider.GetComponentInParent<PatrolDrone>();if(heldDrone){PosePower("carlift",.85f);heldDrone.IsHeld=true;}}
                }
            }
        }
        if(heldWorld)
        {
            float reach=heldWorld.Type==CityInteractable.Kind.Vehicle?6:3.1f;
            var facing=Quaternion.Euler(0,yaw,0);
            Vector3 at=focus+View.transform.forward*reach+(heldWorld.Type==CityInteractable.Kind.Person?Vector3.down*.45f:Vector3.up*.35f);
            // Avoid aiming held actors through nearby buildings.
            if(Physics.Linecast(focus,at,out RaycastHit obstacle,Mask,QueryTriggerInteraction.Ignore))at=obstacle.point-View.transform.forward*.8f;
            heldWorld.Follow(at,facing,Time.deltaTime);
        }
        if(heldDrone&&heldDrone.health>0)heldDrone.transform.position=Vector3.Lerp(heldDrone.transform.position,focus+View.transform.forward*12,1-Mathf.Exp(-12*Time.deltaTime));
        if(ring)ring.enabled=false;
    }

    void ApplyHit(Collider target,float damage)
    {
        if (!target || target.transform.IsChildOf(transform)) return;
        HitFlash=Time.time+.13f;
        var actor=target.GetComponentInParent<CityInteractable>();
        if(actor){actor.Impact(damage,View?View.transform.forward:transform.forward);CityGame.Instance?.Life?.ScareNearby(target.transform.position,14);}
        else target.gameObject.SendMessage("Hit",damage,SendMessageOptions.DontRequireReceiver);
    }
    public bool ReleaseHeldAt(CityInteractable target,Vector3 point)
    {
        if(!heldWorld||target!=heldWorld)return false;
        heldWorld.SafeRelease(point);heldWorld=null;PowerPose="";return true;
    }
    void OnControllerColliderHit(ControllerColliderHit collision)
    {
        if(!Flying||velocity.sqrMagnitude<225||Time.time<nextHit)return;
        var target=collision.collider.GetComponentInParent<CityInteractable>();
        if(!target){if(velocity.sqrMagnitude>1600&&Mathf.Abs(collision.normal.y)<.45f){nextHit=Time.time+.5f;PosePower("wallhit",.6f);}return;}
        if(target.IsHeld)return;
        nextHit=Time.time+.18f;target.Impact(Mathf.Min(85,velocity.magnitude*2.5f),velocity);
        CityGame.Instance?.Life?.ScareNearby(target.transform.position,18);
    }

#if PEAK_AUTOTEST
    bool testing,testTurbo; Vector2 testStick; [System.NonSerialized] public bool TestSide;
    public bool TestHold(CityInteractable actor){if(!actor.TryHold())return false;heldWorld=actor;return true;}
    public void TestPose(float y,float p,bool fly,Vector2 stick,bool fast){testing=true;yaw=y;pitch=p;Flying=fly;testStick=stick;testTurbo=fast;}
#endif

    void OnDestroy()
    {
        if (energy) Destroy(energy);
    }
}
