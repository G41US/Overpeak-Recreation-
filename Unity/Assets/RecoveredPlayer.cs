using System.Collections.Generic;
using UnityEngine;

// Uses Unity's built-in input manager and IMGUI. Root pivot is at the feet.
[RequireComponent(typeof(CharacterController))]
public sealed class RecoveredPlayer : MonoBehaviour
{
    public Vector3 spawn = new Vector3(-1800, 103, -1170);
    public bool Flying { get; private set; } = true;
    public float AttackTime { get; private set; }
    public float Speed { get; private set; }
    public Camera View { get; private set; }

    enum Pad { Walk, Look, Lift, Drop, Boost, Fly, Beam, Pulse, Reset, Punch }
    readonly Dictionary<int, Pad> fingers = new Dictionary<int, Pad>();
    readonly Rect[] pads = new Rect[10];
    readonly Collider[] targets = new Collider[160];
    readonly HashSet<GameObject> struck = new HashSet<GameObject>();
    CharacterController body;
    Transform visual;
    Vector3 visualHome, velocity, pulseOrigin, mouse;
    Quaternion visualRest;
    Vector2 movement, drag;
    float yaw, pitch, vertical, nextHit, nextPunch, nextPulse, hitFlash, unit;
    float chaseDistance=5.4f;
    bool lift, drop, boost, beam, jump, pulse, toggleFlight, reset, punch;
    bool turbo, locked; Vector2 lockVector=Vector2.up;
    public bool Turbo { get; private set; }
    public float Strafe { get; private set; }
    readonly Dictionary<string,Texture2D> icons=new Dictionary<string,Texture2D>();
    RecoveredDrone heldDrone;
    LineRenderer ray, ring;
    Material energy;
    GUIStyle text;
    Texture2D disc;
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
        visual = transform.Find("Visual");
        if (visual) {
            visualHome = visual.localPosition;
            visualRest = visual.localRotation;
            foreach (Collider c in visual.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }
        View = Camera.main;
        if (!View) {
            View = new GameObject("Flight camera", typeof(Camera)).GetComponent<Camera>();
            View.tag = "MainCamera";
            if (!FindAnyObjectByType<AudioListener>()) View.gameObject.AddComponent<AudioListener>();
        }
        View.nearClipPlane = .07f;
        View.farClipPlane = Mathf.Max(View.farClipPlane, 2400f);
        Shader shader = Shader.Find("Sprites/Default");
        if (!shader) shader = Shader.Find("Unlit/Color");
        if (shader) {
            energy = new Material(shader);
            ray = Effect("Beam", 2, .12f);
            ring = Effect("Shock wave", 48, .3f);
            ring.loop = true;
        }
        disc = new Texture2D(96, 96, TextureFormat.RGBA32, false);
        disc.wrapMode = TextureWrapMode.Clamp;
        for (int y=0; y<96; y++) for (int x=0; x<96; x++) {
            float a = Mathf.Clamp01(47.5f - new Vector2(x-47.5f,y-47.5f).magnitude);
            disc.SetPixel(x,y,new Color(1,1,1,a));
        }
        disc.Apply(false,true);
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

    public void Respawn()
    {
        body.enabled = false;
        transform.SetPositionAndRotation(spawn, Quaternion.identity);
        body.enabled = true;
        Flying = true;
        velocity = Vector3.zero;
        Speed = vertical = yaw = AttackTime = nextPunch = nextPulse = nextHit = 0;
        pitch = 11;
        if (ring) ring.enabled = false;
        if (ray) ray.enabled = false;
        fingers.Clear(); locked=false; heldDrone=null;
    }

    void Layout() {
        Rect safe=Screen.safeArea;
        float u=Mathf.Pow(Screen.width/800f,.9f)*Mathf.Pow(Screen.height/600f,.1f);
        unit=60*u;
        float left=safe.xMin,right=safe.xMax,bottom=Screen.height-safe.yMin,middle=(Screen.height-safe.yMax+Screen.height-safe.yMin)*.5f;
        void Place(Pad p,float x,float y,float w,float h) => pads[(int)p]=new Rect(x-w*u/2,y-h*u/2,w*u,h*u);
        Place(Pad.Walk,left+125*u,bottom-121.5f*u,250,243);
        Place(Pad.Fly,left+29.61f*u,middle-46.92f*u,62,62);
        Place(Pad.Boost,left+125*u,bottom-271*u,Flying?40:0,Flying?40:0);
        Place(Pad.Punch,right-60*u,bottom-60*u,100,100);
        Place(Pad.Beam,right-37.5f*u,bottom-159.8f*u,55,55);
        Place(Pad.Pulse,right-170.1f*u,bottom-42*u,55,55);
        pads[(int)Pad.Look]=pads[(int)Pad.Lift]=pads[(int)Pad.Drop]=pads[(int)Pad.Reset]=new Rect();
    }

    void ReadInput()
    {
        Layout();
        movement = Vector2.zero;
        drag = Vector2.zero;
        lift = drop = boost = beam = jump = pulse = toggleFlight = reset = punch = turbo = false;
        for (int i=0; i<Input.touchCount; i++) {
            Touch t = Input.GetTouch(i);
            Vector2 point = new Vector2(t.position.x, Screen.height-t.position.y);
            bool begin = t.phase == TouchPhase.Began;
            if (begin) {
                Pad selected = Pad.Look;
                for (int j=0; j<pads.Length; j++) {
                    if (pads[j].Contains(point)) { selected=(Pad)j; break; }
                }
                fingers[t.fingerId]=selected;
            }
            if (t.phase==TouchPhase.Ended || t.phase==TouchPhase.Canceled) {
                fingers.Remove(t.fingerId);
                continue;
            }
            if (!fingers.TryGetValue(t.fingerId,out Pad p)) continue;
            switch(p) {
                case Pad.Walk:
                    movement = Vector2.ClampMagnitude((point-pads[0].center)/(1.05f*unit),1);
                    movement.y = -movement.y;
                    if (movement.sqrMagnitude < .012f) movement = Vector2.zero;
                    break;
                case Pad.Look: drag += t.deltaPosition * (160f/Screen.height); break;
                case Pad.Boost: if(begin){locked=!locked;if(locked)lockVector=movement.sqrMagnitude>.01f?movement:Vector2.up;}break;
                case Pad.Lift: lift=true; jump |= begin; break;
                case Pad.Drop: drop=true; break;
                case Pad.Fly: toggleFlight |= begin; break;
                case Pad.Beam: beam=true; break;
                case Pad.Pulse: pulse |= begin; break;
                case Pad.Punch: if(Flying)turbo=true;else punch|=begin;break;
                case Pad.Reset: reset |= begin; break;
            }
        }
        if (Input.touchCount==0) {
            fingers.Clear();
            Vector3 pos=Input.mousePosition;
            if (Input.GetMouseButton(1) && !Input.GetMouseButtonDown(1))
                drag = (Vector2)(pos-mouse)*.22f;
            mouse=pos;
            beam=Input.GetMouseButton(0);
        }
        int Held(KeyCode k) => Input.GetKey(k)?1:0;
        movement += new Vector2(Held(KeyCode.D)+Held(KeyCode.RightArrow)-Held(KeyCode.A)-Held(KeyCode.LeftArrow),Held(KeyCode.W)+Held(KeyCode.UpArrow)-Held(KeyCode.S)-Held(KeyCode.DownArrow));
        if(locked&&Flying&&movement.sqrMagnitude<.01f)movement=lockVector;
        movement=Vector2.ClampMagnitude(movement,1);
        boost |= Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
        turbo |= Flying&&Input.GetKey(KeyCode.Space);
        toggleFlight |= Input.GetKeyDown(KeyCode.T);
        beam |= Input.GetKey(KeyCode.E);
        punch |= Input.GetKeyDown(KeyCode.Q);
        pulse |= Input.GetKeyDown(KeyCode.R);
        reset |= Input.GetKeyDown(KeyCode.F9);
        Turbo=turbo;Strafe=movement.x;
    }

    void Update()
    {
        if (Time.deltaTime<=0 || Screen.width==0 || Screen.height==0) return;
        ReadInput();
        if (reset || transform.position.y < -100) { Respawn(); return; }
        float dt=Mathf.Min(Time.deltaTime,.08f);
        yaw=Mathf.Repeat(yaw+drag.x,360);
        pitch=Mathf.Clamp(pitch-drag.y,-78,80);
        Quaternion heading=Quaternion.Euler(0,yaw,0);
        Quaternion look=Quaternion.Euler(pitch,yaw,0);
        transform.rotation=heading;
        if (toggleFlight) {
            Flying=!Flying;
            if(!Flying)locked=false;
            vertical=0;
            if (Flying && body.isGrounded) velocity.y=12;
        }
        Vector3 wish=heading*Vector3.right*movement.x + (Flying?look:heading)*Vector3.forward*movement.y;
        if (Flying) {
            // Camera-relative directional flight; original tuning is not recovered.
            if (transform.position.y>650) wish.y=Mathf.Min(wish.y,-.35f);
            velocity=Vector3.Lerp(velocity,Vector3.ClampMagnitude(wish,1)*(turbo?105:boost?45:32),1-Mathf.Exp(-8*dt));
        } else {
            velocity=Vector3.MoveTowards(Vector3.ProjectOnPlane(velocity,Vector3.up),wish*(boost?15:6),100*dt);
            vertical=body.isGrounded && vertical<=0 ? (jump?10:-2) : Mathf.Max(-70,vertical-27*dt);
            velocity.y=vertical;
        }
        Vector3 before=transform.position;
        CollisionFlags flags=body.Move(velocity*dt);
        velocity=(transform.position-before)/dt;
        Speed=velocity.magnitude;
        if ((flags & CollisionFlags.Above)!=0) vertical=Mathf.Min(vertical,0);
        if(Flying&&(flags&CollisionFlags.Below)!=0&&wish.y<-.2f)velocity.y=0;
        // HeroMotion now owns body pitch and local pose using original recovered tracks.

    }

    void LateUpdate()
    {
        if (!View || Time.deltaTime<=0) return;
        Quaternion aim=Quaternion.Euler(pitch,yaw,0);
        Vector3 focus=transform.position+Vector3.up*(Flying?1.4f:1.6f);
        float fast=Flying?Mathf.Clamp01((Speed-2)/23):0;float want=5.4f+15.5f*fast+(Flying&&Turbo?15:0);
        chaseDistance=Mathf.Lerp(chaseDistance,want,1-Mathf.Exp(-3.8f*Time.deltaTime));
        Vector3 offset=aim*new Vector3(.3f,1.15f,-chaseDistance);
        if (Physics.SphereCast(focus,.22f,offset.normalized,out RaycastHit wall,offset.magnitude,Mask,QueryTriggerInteraction.Ignore))
            offset=offset.normalized*Mathf.Max(.05f,wall.distance-.06f);
        View.transform.SetPositionAndRotation(focus+offset,aim);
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
            if (nearest) ApplyHit(nearest,55);
        }
        // Lift/throw prototype; input mapping corresponds to the original UI.
        if(pulse&&Time.time>=nextPulse){
            AttackTime=Time.time+.75f;nextPulse=Time.time+.4f;
            if(heldDrone){heldDrone.IsHeld=false;heldDrone.Hit(100);heldDrone=null;}
            else {var r=new Ray(View.transform.position,View.transform.forward);if(Physics.SphereCast(r,1.2f,out RaycastHit hit,100,Mask,QueryTriggerInteraction.Ignore)){heldDrone=hit.collider.GetComponentInParent<RecoveredDrone>();if(heldDrone)heldDrone.IsHeld=true;}}
        }
        if(heldDrone&&heldDrone.health>0)heldDrone.transform.position=Vector3.Lerp(heldDrone.transform.position,focus+View.transform.forward*12,1-Mathf.Exp(-12*Time.deltaTime));
        if(ring)ring.enabled=false;
    }

    void ApplyHit(Collider target,float damage)
    {
        if (!target || target.transform.IsChildOf(transform)) return;
        hitFlash=Time.time+.13f;
        target.gameObject.SendMessage("Hit",damage,SendMessageOptions.DontRequireReceiver);
    }

    void Paint(Rect r,Color color,Texture texture)
    {
        GUI.color=color;
        GUI.DrawTexture(r,texture);
        GUI.color=Color.white;
    }

    void Button(Pad pad,string title,bool active)
    {
        Rect r=pads[(int)pad];
        Paint(r,new Color(1,1,1,.55f),disc);
        r.xMin+=2; r.yMin+=2; r.xMax-=2; r.yMax-=2;
        Paint(r,active?new Color(.95f,.37f,.06f,.92f):new Color(.025f,.07f,.14f,.73f),disc);
        GUI.Label(r,title,text);
    }

    void IconAt(string name,Rect rect){
        if(!icons.TryGetValue(name,out var texture)){texture=Resources.Load<Texture2D>("Controls/"+name);icons[name]=texture;}
        if(texture)GUI.DrawTexture(rect,texture,ScaleMode.ScaleToFit,true);
    }

    void OnGUI()
    {
        if (!disc || Event.current.type!=EventType.Repaint || unit<=0) return;
        if (text==null) {
            text=new GUIStyle(GUI.skin.label);
            text.alignment=TextAnchor.MiddleCenter;
            text.fontStyle=FontStyle.Bold;
            text.normal.textColor=Color.white;
            text.padding=new RectOffset(0,0,0,0);
        }
        Color old=GUI.color;
        bool touch=Application.isMobilePlatform || Input.touchCount>0;
        text.fontSize=Mathf.Max(10,Mathf.RoundToInt(touch?unit*.188f:unit*.14f));
        float left=Screen.safeArea.xMin+.24f*unit;
        float top=Screen.height-Screen.safeArea.yMax+.2f*unit;
        Rect info=new Rect(left,top,unit*3.9f,unit*.54f);
        Paint(info,new Color(.02f,.07f,.13f,.78f),Texture2D.whiteTexture);
        GUI.Label(info,(Flying?"FLIGHT":"GROUND")+"    "+Mathf.RoundToInt(Speed*3.6f)+" km/h    "+Mathf.RoundToInt(transform.position.y)+" m",text);
        float size=Mathf.Max(5,unit*.09f);
        Paint(new Rect((Screen.width-size)*.5f,(Screen.height-size)*.5f,size,size),Time.time<hitFlash?Color.yellow:Color.white,disc);
        string cooldown=Time.time<nextPulse?(nextPulse-Time.time).ToString("0.0"):"PULSE";
        if(touch){
            float u=unit/60f;Vector2 c=pads[0].center;
            Paint(new Rect(c.x-75*u,c.y-75*u,150*u,150*u),new Color(0,0,0,.2f),disc);
            var pos=c+new Vector2(movement.x,-movement.y)*65*u;
            IconAt("Knob",new Rect(pos.x-32*u,pos.y-32*u,64*u,64*u));
            IconAt("Button_Hover",pads[(int)Pad.Fly]);
            if(Flying)IconAt("Tutorial_Button_FlightLock",pads[(int)Pad.Boost]);
            Vector2 ac=pads[(int)Pad.Punch].center;
            IconAt(Flying?"Button_Boost":"Button_Attack",Flying?new Rect(ac.x-87.35f*u,ac.y-81.11f*u,140.09f*u,131.76f*u):new Rect(ac.x-72.91f*u,ac.y-68.86f*u,121.42f*u,114.2f*u));
            Vector2 lr=pads[(int)Pad.Beam].center;
            IconAt("Button_Laser",new Rect(lr.x-29.9f*u,lr.y-40.4f*u,78.63f*u,78.63f*u));
            Vector2 fr=pads[(int)Pad.Pulse].center;
            IconAt("Button_Force",new Rect(fr.x-40.8f*u,fr.y-51.6f*u,80.31f*u,80.31f*u));
        } else {
            Rect footer=new Rect(0,Screen.height-.44f*unit,Screen.width,.44f*unit);
            Paint(footer,new Color(.02f,.07f,.13f,.74f),Texture2D.whiteTexture);
            GUI.Label(footer,"WASD / Arrows Move   RMB Look   T Hover   Space Turbo   Shift Boost   Q Attack   E Laser   R Lift   F9 Reset",text);
        }
        GUI.color=old;
    }

    void OnDestroy()
    {
        if (energy) Destroy(energy);
        if (disc) Destroy(disc);
    }
}
