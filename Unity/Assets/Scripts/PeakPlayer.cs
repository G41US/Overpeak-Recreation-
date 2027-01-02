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
    PeakCinematicTakeoff takeoff;
    PeakWaterMovement water;
    public bool Swimming=>water&&water.InWater;
    public bool Submerged=>water&&water.Submerged;
    public bool GroundTakeoffPreparing=>takeoff&&takeoff.Preparing;
    public float GroundTakeoffPressure=>takeoff?takeoff.Pressure:0;
    public float GroundTakeoffThrust=>takeoff?takeoff.Thrust:0;
    public float AttackTime { get; private set; }
    public float Speed { get; private set; }
    public Camera View { get; private set; }

    public enum Pad { Walk, Look, Lift, Drop, Boost, Fly, Beam, Pulse, Reset, Punch, Stunt, SocialHandshake, SocialHighFive, SocialHug }
    readonly Dictionary<int, Pad> fingers = new Dictionary<int, Pad>();
    readonly Rect[] pads = new Rect[14];
    PeakSocialInteractions social;
    public PeakSocialInteractions Social=>social;
    PeakSocialInteractions.Gesture socialRequest;
    readonly PeakAerialManeuvers aerial=new PeakAerialManeuvers();
    int stuntFinger=-1;
    public PeakAerialManeuvers.Move AerialMove=>aerial.Current;
    public bool AerialBraking=>aerial.Braking;
    public float AerialRoll=>aerial.RollDegrees;
    public bool AerialPadHeld=>aerial.InputHeld;
    public string AerialLabel=>aerial.Label;
    readonly Collider[] targets = new Collider[160];
    readonly HashSet<GameObject> struck = new HashSet<GameObject>();
    CharacterController body;
    Vector3 velocity, mouse;
    Vector2 movement, drag, touchMovement, stickVisual;
    Pad mousePad; bool mouseDown;
    float yaw, pitch, heading, flightPitch, turnSide; Vector2 glide; // yaw and pitch are the camera's, heading is the hero's
    float tuck, slideTuck, slipTuck;
    float vertical, nextHit, nextPunch, nextPulse, unit,nextSoftContact;
    float chaseDistance=4.25f, cameraHeight=.65f, cameraShoulder=.2f, cameraFocusHeight=1.23f;
    FlightEffects cameraMotion;
    public int CameraDistancePreset {get;private set;}=PeakCameraFraming.DefaultPreset;
    public string CameraDistanceLabel=>PeakCameraFraming.Label(CameraDistancePreset);
    public float CameraDesiredDistance {get;private set;}
    public float CameraActualDistance {get;private set;}
    public float CameraTargetFov {get;private set;}
    public bool CameraObstructed {get;private set;}
    public void SetCameraDistancePreset(int preset)
    {
        CameraDistancePreset=PeakCameraFraming.NormalizePreset(preset);
        PlayerPrefs.SetInt(PeakCameraFraming.PreferenceKey,CameraDistancePreset);
    }
    void ResetCameraFraming()
    {
        var frame=PeakCameraFraming.Target(Flying, false,0,CameraDistancePreset);
        chaseDistance=frame.Distance;cameraHeight=frame.Height;cameraShoulder=frame.Shoulder;cameraFocusHeight=frame.FocusHeight;
        tuck=slideTuck=slipTuck=0;CameraDesiredDistance=frame.Distance;CameraActualDistance=0;CameraTargetFov=frame.Fov;
        CameraObstructed=false;if(View)View.fieldOfView=frame.Fov;
    }
    public Vector3 Velocity => velocity;
    // Captured before CharacterController.Move removes the downward component on contact.
    public float LandingImpactSpeed {get;private set;}
    public float Yaw => heading;          // where his body faces
    public float Pitch => flightPitch;    // how steeply he really flies, positive down, 0 in a hover
    public float LookYaw => yaw;          // the camera
    public float LookPitch => pitch;
    public Vector2 Stick => movement;
    public Vector2 StickVisual => stickVisual;
    public const float JoystickRadiusUnits=57f,JoystickBaseSize=132f,JoystickKnobSize=56f,FlightLockHoldSeconds=2f;
    public float JoystickRadius=>JoystickRadiusUnits*(unit/60);
    public float FlightLockProgress=>locked?1:flightLockStarted>=0?Mathf.Clamp01((Time.time-flightLockStarted)/FlightLockHoldSeconds):0;
    float flightLockStarted=-1;
    bool flightLockSuppressed;
    public const float HoverSpeed=5;
    public bool FlightEngaged {get;private set;}
    bool wasEngaged,launchEventSent;float launchAt,groundLaunchAt,uturnAt,uturnUntil,reactionUntil,approachAt;
    string reactionState="";
    public bool FlightLaunchReady=>FlightEngaged&&Time.time>=launchAt;
    public bool UTurnActive=>Flying&&Time.time<uturnUntil;
    public float UTurnSign {get;private set;}
    public string ReactionState=>Time.time<reactionUntil?reactionState:"";
    public float MeleeImpactAt=>impactAt;
    public bool MeleeImpactPending=>impactPending;
    public float LastMeleeImpactTime {get;private set;}
    public event System.Action<string,Vector3> AnimationEvent;
    public void EmitAnimationEvent(string name)=>AnimationEvent?.Invoke(name,transform.position);
    public void ReactToImpact(Vector3 direction,float strength)
    {
        if(strength<=0)return;
        aerial.Cancel();
        reactionState=Flying?(strength>65?"losecontrol":"hitfly"):"pushback";reactionUntil=Time.time+Mathf.Clamp(strength*.012f,.25f,reactionState=="losecontrol"?1.3f:.75f);
        velocity+=Vector3.ClampMagnitude(direction.normalized*strength*.1f,8);
        EmitAnimationEvent("ImpactReaction");
    }
    public bool StickExtended=>stickExtended;
    bool stickExtended;
    int joystickFinger=-1;
    public float Unit => unit;
    public bool Locked => locked;
    public bool Holding => heldDrone || heldWorld;
    public CityInteractable HeldWorld => heldWorld;
    public float HitFlash { get; private set; }
    public Rect PadRect(Pad p) => pads[(int)p];
    public bool Pressed(Pad p) => p==Pad.Boost ? locked||stickExtended : p==Pad.Punch ? turbo||meleeHeld||Time.time<AttackTime : p==Pad.Beam ? beam : p==Pad.Pulse ? Holding : false;
    bool lift, drop, boost, beam, jump, pulse, toggleFlight, reset, punch;
    bool turbo, locked; Vector2 lockVector=Vector2.up;
    public bool Turbo { get; private set; }
    // Public readouts and upgrade knobs for the HUD / skills system.
    public int ComboCount { get; private set; }
    public float ChargeProgress => meleeWasHeld ? Mathf.Clamp01((Time.time-meleeStarted)/ChargeSeconds) : 0;
    public float BeamEnergy { get; private set; } = 1;
    public bool BeamActive => beam;
    public bool IceBeamActive=>beam&&PeakPowerLoadout.BeamDamageScale<.99f;
    public bool BeamCooling { get; private set; }
    public float MeleeDamageMultiplier=1, BeamDamageMultiplier=1, ChargeDamageMultiplier=1, FlightSpeedMultiplier=1, LiftMultiplier=1;
    const float ChargeSeconds=.8f;
    float meleeStarted,comboUntil,impactAt,impactDamage;
    float pendingRange;
    bool meleeHeld,meleeWasHeld,padMelee,impactPending;
    LineRenderer beamGlow,beamGlowRight;
    ParticleSystem beamImpact;
    RecoveredFlightHero beamHero;
    Vector3 beamAimPosition,beamAimDirection;
    public bool BeamLinesActive=>ray&&rayRight&&beamGlow&&beamGlowRight&&ray.enabled&&rayRight.enabled&&beamGlow.enabled&&beamGlowRight.enabled;
    public int LastMeleeHits {get;private set;}
    public float LastMeleeDamage {get;private set;}

    public string PowerPose {get;private set;}="";
    public float PowerPoseStarted {get;private set;}
    public float PowerPoseDuration {get;private set;}
    public bool PowerPoseActive => PowerPose!=""&&(Time.time<PowerPoseStarted+PowerPoseDuration||beam||Holding||(PowerPose=="chargewindup"&&meleeHeld));
    void PosePower(string name,float duration){PowerPose=name;PowerPoseStarted=Time.time;PowerPoseDuration=duration;}
    bool wasBeam;
    public float Strafe { get; private set; }
    PatrolDrone heldDrone; CityInteractable heldWorld;
    float carryThrowAt,carryThrowStarted,carryBlockedAt;
    Vector3 carryThrowDirection;
    public float CarryThrowBlend=>carryThrowAt>0?Mathf.Clamp01((Time.time-carryThrowStarted)/Mathf.Max(.01f,carryThrowAt-carryThrowStarted)):0;
    string HeldAnimation=>heldWorld&&(heldWorld.Type==CityInteractable.Kind.Person||heldWorld.Type==CityInteractable.Kind.Prop&&heldWorld.CarryBounds.size.y<1.1f&&heldWorld.CarryBounds.size.z<1.6f)?"flygrab":"carlift";
    LineRenderer ray, rayRight, ring;
    Material energy;
    readonly List<RaycastResult> overUi = new List<RaycastResult>();
    const int Mask = Physics.DefaultRaycastLayers;

    void Start()
    {
        body = GetComponent<CharacterController>();
        social=gameObject.AddComponent<PeakSocialInteractions>();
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
        CameraDistancePreset=PeakCameraFraming.NormalizePreset(PlayerPrefs.GetInt(PeakCameraFraming.PreferenceKey,PeakCameraFraming.DefaultPreset));
        View.nearClipPlane = .1f;
        View.farClipPlane = 8000;
        Shader shader = Shader.Find("Sprites/Default");
        if (!shader) shader = Shader.Find("Unlit/Color");
        if (shader) {
            energy = new Material(shader);
            ray = Effect("Left eye beam", 2, .028f);
            rayRight = Effect("Right eye beam", 2, .028f);
            beamGlow=Effect("Left eye beam glow",2,.075f);
            beamGlowRight=Effect("Right eye beam glow",2,.075f);
            ray.startWidth=rayRight.startWidth=.018f;ray.endWidth=rayRight.endWidth=.042f;
            beamGlow.startWidth=beamGlowRight.startWidth=.045f;beamGlow.endWidth=beamGlowRight.endWidth=.10f;
            beamGlow.startColor=beamGlowRight.startColor=new Color(1,.22f,.04f,.38f);
            beamGlow.endColor=beamGlowRight.endColor=new Color(1,.4f,.06f,.12f);
            var impactObject=new GameObject("Beam contact sparks");impactObject.transform.SetParent(transform,false);
            beamImpact=impactObject.AddComponent<ParticleSystem>();beamImpact.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=beamImpact.main;main.loop=false;main.playOnAwake=false;main.maxParticles=40;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.startLifetime=.18f;main.startSpeed=new ParticleSystem.MinMaxCurve(.4f,3);main.startSize=new ParticleSystem.MinMaxCurve(.03f,.10f);
            main.startColor=new ParticleSystem.MinMaxGradient(new Color(1,.85f,.2f),new Color(1,.2f,.04f));
            var emission=beamImpact.emission;emission.enabled=false;
            beamImpact.GetComponent<ParticleSystemRenderer>().sharedMaterial=energy;
            ring = Effect("Shock wave", 48, .3f);
            ring.loop = true;
        }
        gameObject.AddComponent<EyeLaserPass>();
        takeoff=gameObject.AddComponent<PeakCinematicTakeoff>();
        water=gameObject.AddComponent<PeakWaterMovement>();water.Begin(this,body);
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
        if(takeoff)takeoff.ResetEffect();
        if(water)water.ResetWater();
        if(heldWorld){heldWorld.Release(Vector3.zero);heldWorld=null;}
        carryThrowAt=carryThrowStarted=carryBlockedAt=0;
        if(heldDrone){heldDrone.IsHeld=false;heldDrone=null;}
        body.enabled = false;
        place.y=Mathf.Min(place.y,PeakFlightAltitude.Ceiling);
        transform.SetPositionAndRotation(place, Quaternion.identity);
        body.enabled = true;
        Flying = true;
        velocity = Vector3.zero;LandingImpactSpeed=0;
        Speed = vertical = yaw = heading = flightPitch = tuck = slideTuck = slipTuck = AttackTime = nextPunch = nextPulse = nextHit = 0;
        pitch = 11;
        ResetCameraFraming();
        if (ring) ring.enabled = false;
        if (ray) ray.enabled = false;if(rayRight)rayRight.enabled=false;
        ReleaseInput(); heldDrone=null;PowerPose="";wasBeam=false;
        ComboCount=0;comboUntil=0;BeamEnergy=1;BeamCooling=false;
        LastMeleeHits=0;LastMeleeDamage=0;impactPending=false;
        if(beamGlow)beamGlow.enabled=false;if(beamGlowRight)beamGlowRight.enabled=false;if(beamImpact)beamImpact.Clear();
        GetComponent<LowAltitudeFlightEffects>()?.ResetEnvironmentalWake();
        GetComponent<RecoveredFlightHero>()?.ResetPose();
    }

    // Called when a menu opens: fingers that are still down must not keep steering afterwards.
    public void ReleaseInput() { if(social)social.Cancel(); if(carryThrowAt>0&&heldWorld){carryThrowAt=0;PosePower(HeldAnimation,.15f);}aerial.Reset();stuntFinger=-1; if(takeoff){if(takeoff.Preparing){Flying=false;vertical=0;velocity=Vector3.zero;}takeoff.ResetEffect();} fingers.Clear(); joystickFinger=-1;locked=stickExtended=FlightEngaged=wasEngaged=launchEventSent=false;ResetFlightLockDwell();launchAt=groundLaunchAt=uturnAt=uturnUntil=reactionUntil=0; movement=touchMovement=stickVisual=glide=Vector2.zero; turnSide=0; mouseDown=false; beam=false;meleeHeld=meleeWasHeld=padMelee=impactPending=false;if(PowerPose=="chargewindup"||PowerPose=="laserstart")PowerPose=Holding?HeldAnimation:"";if(ray)ray.enabled=false;if(rayRight)rayRight.enabled=false;if(beamGlow)beamGlow.enabled=false;if(beamGlowRight)beamGlowRight.enabled=false;wasBeam=false;
#if PEAK_AUTOTEST
        testGestureHeld=testGestureWasHeld=testFlightLockTap=testStuntHeld=testStuntWasHeld=testStuntPicked=false;
#endif
    }

    void ResetFlightLockDwell(){flightLockStarted=-1;flightLockSuppressed=false;}
    void ClearFlightLatch(bool dropStickOwner=false)
    {
        locked=stickExtended=FlightEngaged=false;ResetFlightLockDwell();
        touchMovement=stickVisual=Vector2.zero;
        if(!dropStickOwner)return;
        // A collision/landing must not instantly restart cruise with a finger
        // that is still held down; require a new gesture but retain other pads.
        if(joystickFinger>=0)fingers.Remove(joystickFinger);
        joystickFinger=-1;
        if(mouseDown&&mousePad==Pad.Walk)mouseDown=false;
#if PEAK_AUTOTEST
        testGestureHeld=testGestureWasHeld=false;
#endif
    }
    void Layout() {
        Rect safe=Screen.safeArea;
        float u=Mathf.Pow(Screen.width/800f,.9f)*Mathf.Pow(Screen.height/600f,.1f)*PeakOptions.ControlScale;
        unit=60*u;
        float left=safe.xMin,right=safe.xMax,bottom=Screen.height-safe.yMin,middle=(Screen.height-safe.yMax+Screen.height-safe.yMin)*.5f;
        void Place(Pad p,float x,float y,float w,float h) => pads[(int)p]=new Rect(x-w*u/2,y-h*u/2,w*u,h*u);
        // Compact original-style joystick. The upper target is closer but its
        // touch box remains just outside the ordinary joystick zone at every scale.
        Place(Pad.Walk,left+114*u,bottom-105*u,228,176);
        Place(Pad.Fly,left+33*u,middle-47*u,62,62);
        Place(Pad.Boost,left+114*u,bottom-219*u,Flying?40:0,Flying?40:0);
        Place(Pad.Punch,right-60*u,bottom-60*u,100,100);
        Place(Pad.Beam,right-37.5f*u,bottom-159.8f*u,55,55);
        Place(Pad.Pulse,right-170.1f*u,bottom-42*u,55,55);
        // Contextual stunt pad: flies clear of beam/punch/force and left latch.
        // On short landscape screens keep it below the safe top and energy HUD.
        float stuntY=Mathf.Max(Screen.height-safe.yMax+70*u,bottom-231*u);
        bool showStunt=Flying&&FlightEngaged&&stuntY<bottom-181*u;
        Place(Pad.Stunt,right-117*u,stuntY,showStunt?63:0,showStunt?63:0);
        if(social)social.Scan();
        float socialLeft=left+234*u,socialRight=right-204*u,socialGap=(socialRight-socialLeft)/Mathf.Max(u,.01f);
        float socialW=Mathf.Min(74,(socialGap-12)/3),socialX=(socialLeft+socialRight)*.5f;
        bool showSocial=social&&social.Available&&socialW>=45;
        Place(Pad.SocialHandshake,socialX-(socialW+4)*u,bottom-28*u,showSocial?socialW:0,showSocial?34:0);
        Place(Pad.SocialHighFive,socialX,bottom-28*u,showSocial?socialW:0,showSocial?34:0);
        Place(Pad.SocialHug,socialX+(socialW+4)*u,bottom-28*u,showSocial?socialW:0,showSocial?34:0);
        pads[(int)Pad.Look]=pads[(int)Pad.Lift]=pads[(int)Pad.Drop]=pads[(int)Pad.Reset]=new Rect();
    }

    Pad Pick(Vector2 point,bool canReclaim)
    {
        // A latched knob remains a real grab target even after the initial
        // finger leaves. Use the visible knob radius (slightly larger than
        // its icon) so a new finger can pull it back down naturally.
        if(canReclaim&&Flying&&locked&&
            Vector2.Distance(point,pads[(int)Pad.Boost].center)<=JoystickKnobSize*(unit/60)*.5f)
            return Pad.Walk;
        // At the largest HUD scales the hover button can overlap the outer
        // invisible stick touch zone; its actual icon remains directly tappable.
        if(pads[(int)Pad.Fly].Contains(point))return Pad.Fly;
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
        Vector2 center=pads[(int)Pad.Walk].center,target=pads[(int)Pad.Boost].center;
        float radius=Mathf.Max(1,JoystickRadius);
        var pixels=point-center;pixels.y=-pixels.y;
        var v=pixels/radius;
        float targetRise=center.y-target.y, halfTarget=pads[(int)Pad.Boost].width*.5f;
        // One uninterrupted joystick drag. Enter only at the real upper icon;
        // on the way down, hold until re-entering the ordinary ring.
        bool corridor=Flying&&targetRise>radius&&halfTarget>0&&pixels.y>radius&&Mathf.Abs(pixels.x)<=halfTarget+radius*.24f;
        bool atTarget=corridor&&pixels.y>=targetRise-halfTarget&&Mathf.Abs(pixels.x)<=halfTarget;
        if(!corridor){
            // Deliberate return to the ordinary ring (or sideways out of the
            // vertical flight lane) cancels the latch, even with the same finger.
            locked=stickExtended=false;ResetFlightLockDwell();
        }
        else {
            if(!stickExtended&&(atTarget||locked))stickExtended=true;
            // Only uninterrupted ownership of the extended target can latch.
            // Moving off the target, even inside the lane, restarts the hold.
            if(!atTarget||!stickExtended)ResetFlightLockDwell();
            else if(!locked&&!flightLockSuppressed){
                if(flightLockStarted<0)flightLockStarted=Time.time;
                if(Time.time-flightLockStarted>=FlightLockHoldSeconds){
                    locked=true;lockVector=Vector2.up;flightLockStarted=-1;
                }
            }
        }
        if(corridor)
        {
            float y=Mathf.Min(pixels.y,targetRise);
            stickVisual=new Vector2(pixels.x,y)/radius;
        }
        else stickVisual=Vector2.ClampMagnitude(v,1);
        float amount=Mathf.Clamp01((v.magnitude-.09f)/.91f);
        touchMovement=stickExtended?Vector2.up:v.normalized*amount;
        if(locked&&stickExtended)lockVector=touchMovement;
    }
    void FinishStick(bool usingStick,bool lockToggle)
    {
        // Preserve deliberate second-finger lock/unlock for an already
        // extended stick. The normal one-finger route is a two-second dwell;
        // a standalone upper tap while unlocked cannot start flight.
        if(lockToggle&&Flying&&(locked||usingStick&&stickExtended)){
            locked=!locked;
            if(locked)lockVector=Vector2.up;
            flightLockStarted=-1;
            flightLockSuppressed=!locked&&usingStick; // no auto-relatch until leaving target
        }
        if(!usingStick){
            stickExtended=false;ResetFlightLockDwell();
            if(locked&&Flying){
                touchMovement=lockVector;
                float rise=pads[(int)Pad.Walk].center.y-pads[(int)Pad.Boost].center.y;
                stickVisual=Vector2.up*(rise/Mathf.Max(1,JoystickRadius));
            }else touchMovement=stickVisual=Vector2.zero;
        }
        movement=touchMovement;
        FlightEngaged=Flying&&(usingStick?stickExtended:locked);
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
            case Pad.Punch:
                // Capture the mode at press to avoid turning a charged attack into
                // turbo when a second finger moves the joystick.
                if(begin)padMelee=!Flying||!FlightEngaged;
                if(padMelee)meleeHeld=true;else if(Flying)turbo=true;
                break;
            case Pad.Reset:reset|=begin;break;
            case Pad.Stunt:aerial.Pointer(point,begin,Mathf.Max(.5f,unit/60));break;
            case Pad.SocialHandshake:if(begin)socialRequest=PeakSocialInteractions.Gesture.Handshake;break;
            case Pad.SocialHighFive:if(begin)socialRequest=PeakSocialInteractions.Gesture.HighFive;break;
            case Pad.SocialHug:if(begin)socialRequest=PeakSocialInteractions.Gesture.Hug;break;
        }
    }
    void ReadInput()
    {
        Layout();aerial.BeginInputFrame();movement=drag=Vector2.zero;
        lift=drop=boost=beam=jump=pulse=toggleFlight=reset=punch=turbo=false;
        socialRequest=PeakSocialInteractions.Gesture.None;
        bool lockToggle=false,usingStick=false;meleeHeld=false;
        float degrees=163.3f/Mathf.Max(330,Mathf.Min(Screen.width,Screen.height)); // per pixel, the same swipe on every screen
        for(int i=0;i<Input.touchCount;i++)
        {
            var t=Input.GetTouch(i);var point=new Vector2(t.position.x,Screen.height-t.position.y);
            bool begin=t.phase==TouchPhase.Began;
            if(begin){
                if(OverUi(t.position))fingers.Remove(t.fingerId);
                else {
                    Pad picked=Pick(point,joystickFinger<0);
                    if((picked!=Pad.Walk||joystickFinger<0)&&(picked!=Pad.Stunt||stuntFinger<0)){
                        fingers[t.fingerId]=picked;
                        if(picked==Pad.Walk){joystickFinger=t.fingerId;ResetFlightLockDwell();}
                        else if(picked==Pad.Stunt)stuntFinger=t.fingerId;
                    }
                }
            }
            if(t.phase==TouchPhase.Ended||t.phase==TouchPhase.Canceled){
                if(joystickFinger==t.fingerId){
                    joystickFinger=-1;stickExtended=false;ResetFlightLockDwell();
                    if(t.phase==TouchPhase.Canceled)locked=false;
                }
                if(stuntFinger==t.fingerId){stuntFinger=-1;if(t.phase==TouchPhase.Canceled)aerial.Cancel();}
                fingers.Remove(t.fingerId);continue;
            }
            if(!fingers.TryGetValue(t.fingerId,out Pad p))continue;
            usingStick|=p==Pad.Walk;
            Pointer(p,point,begin?Vector2.zero:t.deltaPosition*degrees,begin,ref lockToggle);
        }
        if(Input.touchCount==0)
        {
            fingers.Clear();joystickFinger=stuntFinger=-1;Vector3 pos=Input.mousePosition;
            var point=new Vector2(pos.x,Screen.height-pos.y);
            bool begin=Input.GetMouseButtonDown(0);
            if(begin){mouseDown=!OverUi(pos);mousePad=Pick(point,true);if(mousePad==Pad.Walk)ResetFlightLockDwell();}
            if(!Input.GetMouseButton(0))mouseDown=false;
            if(mouseDown)
            {
                usingStick|=mousePad==Pad.Walk;
                Pointer(mousePad,point,begin?Vector2.zero:(Vector2)(pos-mouse)*degrees,begin,ref lockToggle);
            }
            if(Input.GetMouseButton(1)&&!Input.GetMouseButtonDown(1))drag+=(Vector2)(pos-mouse)*degrees;
        }else mouseDown=false;
        mouse=Input.mousePosition;
#if PEAK_AUTOTEST
        if(testing&&testGesture){
            // Test uses the same production Pointer->ReadStick and FinishStick
            // pipeline as the live primary finger. No separate gesture maths.
            bool begin=testGestureHeld&&!testGestureWasHeld;lockToggle=false;
            if(begin){testGesturePad=Pick(testGesturePoint,true);if(testGesturePad==Pad.Walk)ResetFlightLockDwell();}
            usingStick=testGestureHeld&&testGesturePad==Pad.Walk;
            if(testGestureHeld&&(testGesturePad==Pad.Walk||testGesturePad==Pad.Boost||testGesturePad==Pad.Fly))
                Pointer(testGesturePad,testGesturePoint,Vector2.zero,begin,ref lockToggle);
            testGestureWasHeld=testGestureHeld;
            if(testFlightLockTap){Pointer(Pad.Boost,pads[(int)Pad.Boost].center,Vector2.zero,true,ref lockToggle);testFlightLockTap=false;}
        }
        // Independent test finger still traverses Pick and Pointer, exactly as
        // the right-side touch used alongside the left joystick/latch.
        if(testing){
            bool stuntBegin=testStuntHeld&&!testStuntWasHeld;
            if(stuntBegin)testStuntPicked=Pick(testStuntPoint,true)==Pad.Stunt;
            if(testStuntHeld&&testStuntPicked)Pointer(Pad.Stunt,testStuntPoint,Vector2.zero,stuntBegin,ref lockToggle);
            testStuntWasHeld=testStuntHeld;
            if(testSocialTap){var p=Pick(testSocialPoint,false);if(p==Pad.SocialHandshake||p==Pad.SocialHighFive||p==Pad.SocialHug)Pointer(p,testSocialPoint,Vector2.zero,true,ref lockToggle);testSocialTap=false;}
        }
#endif
        FinishStick(usingStick,lockToggle);
        int Held(KeyCode k)=>Input.GetKey(k)?1:0;
        Vector2 keyboard=new Vector2(Held(KeyCode.D)+Held(KeyCode.RightArrow)-Held(KeyCode.A)-Held(KeyCode.LeftArrow),Held(KeyCode.W)+Held(KeyCode.UpArrow)-Held(KeyCode.S)-Held(KeyCode.DownArrow));
        movement=Vector2.ClampMagnitude(movement+keyboard,1);
        if(Flying&&keyboard.sqrMagnitude>.01f)FlightEngaged=true;
        boost|=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
        turbo|=Flying&&Input.GetKey(KeyCode.Space);
        toggleFlight|=Input.GetKeyDown(KeyCode.T);beam|=Input.GetKey(KeyCode.E);meleeHeld|=Input.GetKey(KeyCode.Q);pulse|=Input.GetKeyDown(KeyCode.R);reset|=Input.GetKeyDown(KeyCode.F9);
        if(Input.GetKeyDown(KeyCode.G))socialRequest=PeakSocialInteractions.Gesture.Handshake;
        if(Input.GetKeyDown(KeyCode.H))socialRequest=PeakSocialInteractions.Gesture.HighFive;
        if(Input.GetKeyDown(KeyCode.J))socialRequest=PeakSocialInteractions.Gesture.Hug;
        aerial.Keyboard(Input.GetKeyDown(KeyCode.Z)?PeakAerialManeuvers.Move.RollLeft:
            Input.GetKeyDown(KeyCode.X)?PeakAerialManeuvers.Move.RollRight:
            Input.GetKeyDown(KeyCode.C)?PeakAerialManeuvers.Move.Climb:
            Input.GetKeyDown(KeyCode.V)?PeakAerialManeuvers.Move.Dive:PeakAerialManeuvers.Move.None,Input.GetKey(KeyCode.B));
#if PEAK_AUTOTEST
        if(testing){
            if(!testGesture){movement=testStick;stickVisual=testStick;FlightEngaged=Flying&&testStick.sqrMagnitude>.01f;turbo=testTurbo;}
            else {movement=touchMovement;turbo=false;FlightEngaged=Flying&&(usingStick?stickExtended:locked);}
            beam=testBeamHeld;lift=drop=pulse=punch=reset=meleeHeld=false;
            pulse=testCarryPulse;testCarryPulse=false;
            if(!testGesture||testGesturePad!=Pad.Fly)toggleFlight=false;
        }
#endif
        turbo&=FlightEngaged;Turbo=turbo;Strafe=movement.x;
    }

    void OnApplicationFocus(bool hasFocus){if(!hasFocus)ReleaseInput();}
    void OnApplicationPause(bool paused){if(paused)ReleaseInput();}

    void Update()
    {
        if (Time.deltaTime<=0 || Screen.width==0 || Screen.height==0) return;
        ReadInput();
        if (reset || transform.position.y < -20) { Respawn(); return; }
        float dt=Mathf.Min(Time.deltaTime,.08f);
        if(social)social.Tick(dt,socialRequest,movement.sqrMagnitude>.025f||toggleFlight||beam||meleeHeld||pulse||jump||Holding||Flying||Time.time<AttackTime||ReactionState!="");
        Vector3 priorWaterVelocity=velocity;
        LandingImpactSpeed=0;
        TickCombatInput(dt);
        yaw=Mathf.Repeat(yaw+Steering.Glide(ref glide.x,drag.x*lookSpeed,dt),360);
        float tilt=pitch-Steering.Glide(ref glide.y,(PeakOptions.InvertLookY?-drag.y:drag.y)*lookSpeed,dt);
        pitch=Mathf.Clamp(tilt,-78,80);if(pitch!=tilt)glide.y=0;
        Quaternion level=Quaternion.Euler(0,yaw,0);
        Quaternion look=Quaternion.Euler(pitch,yaw,0);
        if (toggleFlight) {
            // Catch the real grounded toggle before Flying changes. Ground boost
            // crouches on the street until the recovered .875s launch marker.
            bool staged=!Flying&&takeoff&&takeoff.Begin(Time.time,body.isGrounded);
            Flying=!Flying;
            if(!Flying){ClearFlightLatch();if(takeoff)takeoff.CancelMotion();}
            vertical=0;
            if(Flying){groundLaunchAt=Time.time+PeakAnimationTiming.GroundLaunch;launchEventSent=false;if(body.isGrounded&&!staged)velocity.y=12;}
        }
        if(takeoff){if(!Flying&&takeoff.Preparing)takeoff.CancelMotion();takeoff.Tick(Time.time);}
        TickFlightMarkers();
        Turn(dt);
        Vector3 wish=level*Vector3.right*movement.x + (Flying&&FlightEngaged?look:level)*Vector3.forward*movement.y;
        if (Flying) {
            // Camera-relative directional flight; original tuning is not recovered.
            if(transform.position.y>=PeakFlightAltitude.Ceiling&&wish.y>0)wish.y=0;
            Vector3 horizontal=Vector3.ProjectOnPlane(velocity,Vector3.up),desired=Vector3.ProjectOnPlane(wish,Vector3.up);
            if(FlightLaunchReady&&!UTurnActive&&horizontal.sqrMagnitude>100&&desired.sqrMagnitude>.4f&&Vector3.Dot(horizontal.normalized,desired.normalized)<-.86f){
                float sign=Vector3.Cross(horizontal,desired).y;UTurnSign=sign<0?-1:1;
                uturnAt=Time.time+PeakAnimationTiming.UTurn;uturnUntil=Time.time+.65f;
            }
            if(UTurnActive&&uturnAt>0&&Time.time>=uturnAt){uturnAt=0;EmitAnimationEvent("UTurnFlightForce");EmitAnimationEvent("SFX_SonicBoom");}
            // Stunt control uses only an independent contextual pad. Never
            // reinterpret an ordinary joystick drag, lock dwell or camera swipe.
            bool stuntAllowed=FlightLaunchReady&&!UTurnActive&&!body.isGrounded&&!beam&&!meleeHeld&&!pulse&&!Holding&&!PowerPoseActive&&Time.time>=AttackTime&&ReactionState=="";
            bool safeRoll=true,safeDive=true;
            if(aerial.NeedsClearance)
            {
                float range=Mathf.Max(8,Speed*.24f+3);
                if(Physics.Raycast(transform.position+Vector3.up*.35f,Vector3.down,out RaycastHit floor,range,Mask,QueryTriggerInteraction.Ignore))
                {safeRoll=floor.distance>3.5f;safeDive=floor.distance>range*.90f;}
            }
            aerial.Tick(dt,stuntAllowed,safeRoll,safeDive,PeakFlightAltitude.CanClimb(transform.position.y),Speed);
            if(aerial.Braking){turbo=false;Turbo=false;}
            float maxSpeed=FlightLaunchReady?(turbo?105:boost?45:32)*PeakProgression.FlightMultiplier*Mathf.Clamp(FlightSpeedMultiplier,.1f,5):HoverSpeed;
            if(heldWorld)maxSpeed*=heldWorld.CarrySpeedScale;
            Vector3 desiredVelocity=UTurnActive&&uturnAt>0?Vector3.zero:Vector3.ClampMagnitude(wish,1)*maxSpeed;
            if(!FlightLaunchReady)desiredVelocity.y=0;
            if(aerial.Braking)velocity=PeakAerialManeuvers.BrakeVelocity(velocity,dt);
            else {
                desiredVelocity=aerial.ShapeTarget(desiredVelocity,level*Vector3.forward,transform.position.y);
                velocity=PeakFlightResponse.Step(velocity,desiredVelocity,dt,FlightEngaged,FlightLaunchReady,UTurnActive&&uturnAt>0);
            }
        } else {
            aerial.Reset();
            velocity=Vector3.MoveTowards(Vector3.ProjectOnPlane(velocity,Vector3.up),wish*(boost?15:6)*(heldWorld?heldWorld.CarrySpeedScale:1),100*dt);
            vertical=body.isGrounded && vertical<=0 ? (jump?10:-2) : Mathf.Max(-70,vertical-27*dt);
            velocity.y=vertical;
        }
        if(social&&social.Active){var align=social.ApproachVelocity;velocity.x=align.x;velocity.z=align.z;}
        // Keep the recovered ground windup stationary, then blend a short upward
        // impulse into normal flight. CharacterController still handles all contacts.
        if(takeoff&&Flying)velocity=takeoff.ResolveVelocity(velocity);
        if(water){velocity=water.ShapeVelocity(velocity,priorWaterVelocity,wish,Flying,FlightEngaged,Turbo,dt);if(water.InWater){aerial.Cancel();vertical=velocity.y;}}
        if(Flying&&velocity.y>0)velocity.y=PeakFlightAltitude.LimitUpward(velocity.y,transform.position.y,dt);
        // Never outrun the loader into a building that is not solid yet.
        if (city && !city.IsSolid(transform.position+velocity*.3f)) velocity*=Mathf.Exp(-9*dt);
        Vector3 before=transform.position;
        bool groundedBefore=body.isGrounded;float descending=Mathf.Max(0,-velocity.y);
        bool stuntBeforeCollision=aerial.Active;
        CollisionFlags flags=body.Move(velocity*dt);
        if(stuntBeforeCollision&&flags!=CollisionFlags.None)aerial.Cancel();
        if(!groundedBefore&&(flags&CollisionFlags.Below)!=0&&descending>=PeakFlightResponse.LandingThreshold)LandingImpactSpeed=descending;
        velocity=(transform.position-before)/dt;
        Speed=velocity.magnitude;
        if(water)water.AfterMove(before,Speed);
        if ((flags & CollisionFlags.Above)!=0){vertical=Mathf.Min(vertical,0);if(takeoff)takeoff.StopThrust();}
        if(Flying&&(flags&CollisionFlags.Below)!=0&&(wish.y<-.2f||stuntBeforeCollision)){
            velocity.y=0;
            if(locked)ClearFlightLatch(true);
        }
        flightPitch=Mathf.Lerp(flightPitch,Flying&&FlightEngaged?Steering.Climb(velocity):0,1-Mathf.Exp(-8*dt));
    }

    void TickFlightMarkers()
    {
        if(!Flying){wasEngaged=launchEventSent=false;launchAt=groundLaunchAt=uturnAt=uturnUntil=0;return;}
        if(FlightEngaged&&!wasEngaged){launchAt=groundLaunchAt>Time.time?groundLaunchAt:Time.time+PeakAnimationTiming.HoverLaunch;launchEventSent=false;}
        if(!FlightEngaged){uturnAt=uturnUntil=0;launchAt=0;}
        // Ground boost's original marker fires even if the hero settles into hover.
        if(!launchEventSent&&((FlightEngaged&&Time.time>=launchAt)||(groundLaunchAt>0&&Time.time>=groundLaunchAt))){
            launchEventSent=true;groundLaunchAt=0;EmitAnimationEvent("StartFlight");EmitAnimationEvent("SFX_SonicBoom");
        }
        wasEngaged=FlightEngaged;
    }
    // Powers aim with the camera, so he faces its way while using them; otherwise he turns to where the stick sends him.
    void Turn(float dt)
    {
        bool aiming=beam||meleeHeld||pulse||Holding||Time.time<AttackTime;
        float push=aiming?1:Mathf.InverseLerp(.06f,.4f,movement.magnitude); // a stick near its centre has no steady direction
        if(push>0)
        {
            float target=aiming?yaw:yaw+Mathf.Atan2(movement.x,movement.y)*Mathf.Rad2Deg;
            float way=Steering.Way(heading,target,ref turnSide);
            heading=Mathf.Repeat(heading+Steering.Step(way,push*(aiming?720:Flying?450:660),push*(aiming?18:Flying?8:14),dt),360);
        }
        else turnSide=0;
        if(social&&social.Active)heading=Mathf.MoveTowardsAngle(heading,social.FaceYaw,dt*540);
        transform.rotation=Quaternion.Euler(0,heading,0);
    }

    void LateUpdate()
    {
        if (!View || Time.deltaTime<=0) return;
        Quaternion aim=Quaternion.Euler(pitch,yaw,0);
        Vector3 focus=transform.position+Vector3.up*(Flying?1.4f:1.6f);
        if(!cameraMotion)cameraMotion=GetComponent<FlightEffects>();
        var framing=PeakCameraFraming.Target(Flying,Turbo,Speed,CameraDistancePreset,cameraMotion?cameraMotion.MotionEffectsStrength:1f);
        float dt=Time.deltaTime;
        chaseDistance=PeakCameraFraming.Smooth(chaseDistance,framing.Distance,dt);
        cameraHeight=PeakCameraFraming.Smooth(cameraHeight,framing.Height,dt);
        cameraShoulder=PeakCameraFraming.Smooth(cameraShoulder,framing.Shoulder,dt);
        cameraFocusHeight=PeakCameraFraming.Smooth(cameraFocusHeight,framing.FocusHeight,dt);
        // Keep the powers' existing focus unchanged; camera framing has its own pivot.
        Vector3 cameraFocus=transform.position+Vector3.up*cameraFocusHeight;
        Vector3 offset=aim*new Vector3(cameraShoulder,cameraHeight,-chaseDistance);
        CameraDesiredDistance=framing.Distance;
        // In at once when something is in the way, back out gently. The second move keeps him from filling the view when
        // the ground stops the camera under him, the third looks past his shoulder when a wall leaves no room at all.
        Vector3 at=Reach(cameraFocus,offset,.22f,ref tuck),flat=new Vector3(offset.x,0,offset.z);
        float back=Mathf.Min(flat.magnitude,1.8f)-new Vector2(at.x-cameraFocus.x,at.z-cameraFocus.z).magnitude;
        at=Reach(at,flat.normalized*Mathf.Max(0,back),.2f,ref slideTuck);
        float close=1-Mathf.Clamp01((at-cameraFocus).magnitude/1.8f);
        at=Reach(at,aim*new Vector3(.55f,.3f,0)*close,.18f,ref slipTuck);
        CameraActualDistance=(at-cameraFocus).magnitude;
        CameraObstructed=tuck>.03f||slideTuck>.03f||slipTuck>.03f;
        CameraTargetFov=CameraObstructed?PeakCameraFraming.TuckedFov(framing.Fov,CameraActualDistance/Mathf.Max(.01f,offset.magnitude)):framing.Fov;
        View.transform.SetPositionAndRotation(at,aim);
        beamAimPosition=at;beamAimDirection=aim*Vector3.forward;
        if(beam&&!wasBeam)PosePower("laserstart",2f);else if(!beam&&wasBeam&&PowerPose=="laserstart")PowerPose=Holding?HeldAnimation:"";wasBeam=beam;
        View.nearClipPlane=Mathf.Clamp(CameraActualDistance*.1f,.08f,.6f); // a far plane of 8 km needs the near plane as deep as possible
#if PEAK_AUTOTEST
        if(TestSide){var middle=transform.position+Vector3.up*TestAim;View.transform.position=middle+Quaternion.Euler(0,heading+TestAngle,0)*Vector3.forward*TestRange+Vector3.up*TestRange*.17f;View.transform.LookAt(middle);View.fieldOfView=50;return;}
#endif
        View.fieldOfView=PeakCameraFraming.Smooth(View.fieldOfView,CameraTargetFov,dt,CameraObstructed?12:6);

        if(impactPending&&approachAt>0&&Time.time>=approachAt){approachAt=0;EmitAnimationEvent("MoveToTarget");}
        if(impactPending&&Time.time>=impactAt){impactPending=false;LastMeleeImpactTime=Time.time;EmitAnimationEvent("Hit");ResolveMelee();}
        // Physical grab requires close contact, even though the camera can
        // see further. Actual hand attachment is updated after hero animation.
        if(heldWorld&&carryThrowAt>0&&Time.time>=carryThrowAt)CompleteCarryThrow();
        if(pulse&&Time.time>=nextPulse)
        {
            nextPulse=Time.time+.40f;
            if(heldWorld)
            {
                if(carryThrowAt<=0)
                {
                    if(heldWorld.Type==CityInteractable.Kind.Person&&TrySafeCarrySetDown()){}
                    else
                    {
                        carryThrowStarted=Time.time;
                        carryThrowAt=Time.time+(heldWorld.HeavyCarry?.52f:heldWorld.Type==CityInteractable.Kind.Vehicle?.37f:.24f);
                        carryThrowDirection=View.transform.forward;
                        AttackTime=Time.time+1.1f;PosePower("carthrow",1.1f);
                    }
                }
            }
            else if(heldDrone){AttackTime=Time.time+.75f;PosePower("carthrow",1.1f);heldDrone.IsHeld=false;heldDrone.Hit(100);heldDrone=null;}
            else if(!PeakPowerLoadout.TrySignature(this))
            {
                var r=new Ray(View.transform.position,View.transform.forward);
                if(Physics.SphereCast(r,.8f,out RaycastHit hit,100,Mask,QueryTriggerInteraction.Ignore))
                {
                    var candidate=hit.collider.GetComponentInParent<CityInteractable>();
                    if(candidate)
                    {
                        float reach=Flying?7.5f:5f;
                        if((hit.collider.ClosestPoint(focus)-focus).sqrMagnitude<=reach*reach)BeginCarry(candidate);
                        else CityGame.Instance?.Say("Move closer to grab");
                    }
                    else {heldDrone=hit.collider.GetComponentInParent<PatrolDrone>();if(heldDrone&&!heldDrone.IsBoss){AttackTime=Time.time+.75f;PosePower("carlift",.85f);heldDrone.IsHeld=true;}else heldDrone=null;}
                }
            }
        }
        if(heldDrone&&heldDrone.health>0)heldDrone.transform.position=Vector3.Lerp(heldDrone.transform.position,focus+View.transform.forward*12,1-Mathf.Exp(-12*Time.deltaTime));
        if(ring)ring.enabled=false;
    }

    bool BeginCarry(CityInteractable actor)
    {
        if(Holding||!actor||!actor.TryHold())return false;
        heldWorld=actor;carryThrowAt=carryThrowStarted=carryBlockedAt=0;
        AttackTime=Time.time+actor.LiftWindup;PosePower(HeldAnimation,actor.LiftWindup);
        if(!actor.Reserved)CityGame.Instance?.Life?.ScareNearby(actor.transform.position,actor.Type==CityInteractable.Kind.Person?7:12);
        return true;
    }
    bool TrySafeCarrySetDown()
    {
        if(!heldWorld||heldWorld.Type!=CityInteractable.Kind.Person)return false;
        // Look for a level, collision-free surface within easy reach of the
        // hero. At altitude the throw remains deliberate, never an auto-drop.
        var root=transform.position;const int mask=Physics.DefaultRaycastLayers&~(1<<2)&~(1<<4);
        for(int i=0;i<4;i++)
        {
            float angle=i==0?0:i==1?85:i==2?-85:180;
            Vector3 spot=root+Quaternion.Euler(0,angle,0)*transform.forward*1.65f;
            if(!Physics.Raycast(spot+Vector3.up,Vector3.down,out var floor,3.1f,mask,QueryTriggerInteraction.Ignore)||floor.normal.y<.65f)continue;
            spot=floor.point+Vector3.up*.06f;
            if(heldWorld.CarryPlacementClear(spot,Quaternion.Euler(0,heading,0)))return ReleaseHeldAt(heldWorld,spot);
        }
        return false;
    }
    void CompleteCarryThrow()
    {
        if(!heldWorld){carryThrowAt=0;return;}
        var actor=heldWorld;
        if(!actor.Reserved)CityGame.Instance?.Life?.ReportCrime(actor.transform.position,actor.Type==CityInteractable.Kind.Person?90:55);
        Vector3 drive=carryThrowDirection.normalized*actor.ThrowSpeed*PeakProgression.LiftMultiplier*Mathf.Clamp(LiftMultiplier,.1f,5);
        Vector3 inherit=Vector3.ClampMagnitude(Velocity*.25f,actor.Type==CityInteractable.Kind.Person?3:12);
        actor.Release(drive+inherit+Vector3.up*(actor.HeavyCarry?1.6f:3));heldWorld=null;carryThrowAt=carryBlockedAt=0;
    }
    public void CarryPlacementResult(bool clear)
    {
        if(!heldWorld)return;
        if(clear){carryBlockedAt=0;return;}
        if(carryBlockedAt<=0)carryBlockedAt=Time.time;
        // Don't pull a massive held object through a roof/wall, or teleport a
        // civilian through it while traversing fast. Release at the last clear position.
        if(Time.time-carryBlockedAt>.35f)
        {
            if(!TrySafeCarrySetDown()){heldWorld.Release(Vector3.down*.5f);heldWorld=null;PosePower("carunlift",.40f);}
            carryThrowAt=carryBlockedAt=0;
        }
    }
    // Called only by EyeLaserPass, after all pose/root/foot corrections and camera effects.
    public void RenderEyeBeams()
    {
        if(!beamHero)beamHero=GetComponent<RecoveredFlightHero>();
        bool on=beam&&View&&beamHero&&beamHero.HasEyeEmitters;
        if(ray)ray.enabled=on;if(rayRight)rayRight.enabled=on;if(beamGlow)beamGlow.enabled=on;if(beamGlowRight)beamGlowRight.enabled=on;
        if(!on)return;
        beamHero.EyeOrigins(out Vector3 left,out Vector3 right);
        Vector3 origin=View.transform.position,forward=View.transform.forward;
#if PEAK_AUTOTEST
        if(TestSide){origin=beamAimPosition;forward=beamAimDirection;}
#endif
        var sight=new Ray(origin,forward);
        Vector3 aim=Physics.Raycast(sight,out RaycastHit cameraHit,350,Mask,QueryTriggerInteraction.Ignore)?cameraHit.point:sight.GetPoint(350);
        Vector3 leftEnd=EyeContact(left,aim,out RaycastHit leftHit),rightEnd=EyeContact(right,aim,out RaycastHit rightHit);
        // The actual city water is rendered without a raycast collider; intersect its y=-1.5 plane before the safety floor.
        bool leftWater=WaterContact(left,leftEnd,out var lw),rightWater=WaterContact(right,rightEnd,out var rw);
        if(leftWater){leftEnd=lw;leftHit=default;}if(rightWater){rightEnd=rw;rightHit=default;}
        Color core=PeakPowerLoadout.BeamCoreColor,glow=PeakPowerLoadout.BeamGlowColor;
        if(ray){ray.startColor=ray.endColor=core;ray.SetPosition(0,left);ray.SetPosition(1,leftEnd);}
        if(rayRight){rayRight.startColor=rayRight.endColor=core;rayRight.SetPosition(0,right);rayRight.SetPosition(1,rightEnd);}
        if(beamGlow){beamGlow.startColor=beamGlow.endColor=glow;beamGlow.SetPosition(0,left);beamGlow.SetPosition(1,leftEnd);}
        if(beamGlowRight){beamGlowRight.startColor=beamGlowRight.endColor=glow;beamGlowRight.SetPosition(0,right);beamGlowRight.SetPosition(1,rightEnd);}
        if(Time.time<nextHit||(!leftHit.collider&&!rightHit.collider&&!leftWater&&!rightWater))return;
        if(leftWater||rightWater){nextHit=Time.time+.11f;var p=leftWater?lw:rw;PeakPowerLoadout.OnBeamContact(null,p,Vector3.up);PeakFoley.EmitImpact(p,12);if(!leftHit.collider&&!rightHit.collider)return;}
        // Keep the old total damage cadence. Both rays stop independently, but
        // never double the hero's damage simply because both eyes hit a collider.
        RaycastHit damage=leftHit.collider&&(!rightHit.collider||leftHit.distance<=rightHit.distance)?leftHit:rightHit;
        nextHit=Time.time+.11f;
        if(!PeakPowerLoadout.OnBeamContact(damage.collider,damage.point,damage.normal))ApplyHit(damage.collider,18*Mathf.Clamp(BeamDamageMultiplier,.1f,5)*PeakProgression.LaserMultiplier*PeakPowerLoadout.BeamDamageScale,damage.point);
        PeakFoley.EmitPower(IceBeamActive?"ice impact":"laser impact",damage.point);
        if(beamImpact){
            if(leftHit.collider){beamImpact.transform.position=leftHit.point;beamImpact.Emit(3);}
            if(rightHit.collider){beamImpact.transform.position=rightHit.point;beamImpact.Emit(3);}
        }
    }
    bool WaterContact(Vector3 from,Vector3 end,out Vector3 point)
    {
        point=default;const float water=-1.5f;if(from.y<=water||end.y>water)return false;
        point=Vector3.Lerp(from,end,(from.y-water)/Mathf.Max(.001f,from.y-end.y));
        // Only classify the near loaded city: a closer actual solid surface would already end the ray above water.
        return city&&city.IsSolid(point)&&city.IsBackdropWater(point);
    }
    static Vector3 EyeContact(Vector3 from,Vector3 aim,out RaycastHit hit)
    {
        Vector3 delta=aim-from;float distance=delta.magnitude;
        if(distance>.001f&&Physics.Raycast(from,delta/distance,out hit,distance+.12f,Mask,QueryTriggerInteraction.Ignore))return hit.point;
        hit=default;return aim;
    }

    // Moves the camera along a step as far as there is room; tuck remembers how much of the step is still held back.
    readonly RaycastHit[] waterCameraHits=new RaycastHit[24];
    Vector3 Reach(Vector3 from,Vector3 step,float radius,ref float tuck)
    {
        float full=step.magnitude;if(full<.001f){tuck=0;return from;}
        float blocked;
        if(water&&water.InWater){
            float nearest=full;int count=Physics.SphereCastNonAlloc(from,radius,step/full,waterCameraHits,full,Mask&~(1<<4),QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++){var hit=waterCameraHits[i];if(hit.collider&&!water.IsSafety(hit.collider))nearest=Mathf.Min(nearest,hit.distance-.06f);}
            blocked=full-Mathf.Max(0,nearest);
        }else blocked=Physics.SphereCast(from,radius,step/full,out RaycastHit wall,full,Mask&~(1<<4),QueryTriggerInteraction.Ignore)?full-Mathf.Max(0,wall.distance-.06f):0;
        tuck=Mathf.Max(blocked,Mathf.Lerp(tuck,blocked,1-Mathf.Exp(-5*Time.deltaTime)));
        return from+step/full*Mathf.Max(0,full-tuck);
    }

    void TickCombatInput(float dt)
    {
        if(Holding)meleeHeld=false; // full hands cannot wind up a punch
        bool wantsBeam=beam&&!meleeHeld&&!impactPending&&Time.time>=AttackTime;
        if(BeamCooling&&!wantsBeam&&BeamEnergy>=.35f)BeamCooling=false;
        beam=wantsBeam&&!BeamCooling;
        BeamEnergy=Mathf.Clamp01(BeamEnergy+(beam?-.28f:.22f)*dt);
        if(BeamEnergy<=.001f){BeamCooling=true;beam=false;}
        if(Time.time>comboUntil)ComboCount=0;
        if(meleeHeld&&!meleeWasHeld){meleeStarted=Time.time;}
        if(meleeHeld&&Time.time-meleeStarted>.18f&&Time.time>=nextPunch&&PowerPose!="chargewindup")
            PosePower("chargewindup",ChargeSeconds+.8f);
        if(meleeWasHeld&&!meleeHeld){
            float hold=Time.time-meleeStarted;
            if(PowerPose=="chargewindup")PowerPose="";
            QueueMelee(hold>=ChargeSeconds);
        }
        meleeWasHeld=meleeHeld;
    }
    void QueueMelee(bool charged)
    {
        if(Time.time<nextPunch||impactPending||Holding)return;
        beam=false;
        ComboCount=charged?0:(ComboCount%3)+1;
        string clip=charged?"chargepunch":Flying?(ComboCount==1?"airpunch":ComboCount==2?"airpunch2":"airpunch3"):(ComboCount==1?"punch":ComboCount==2?"groundpunch2":"groundpunch3");
        if(!beamHero)beamHero=GetComponent<RecoveredFlightHero>();
        float duration=beamHero?beamHero.ClipDuration(clip,1):1;
        comboUntil=Time.time+duration+.55f;
        nextPunch=Time.time+Mathf.Max(PeakAnimationTiming.Hit(clip)+.12f,duration-.12f);
        AttackTime=Time.time+duration;
        PosePower(clip,duration);
        impactDamage=(charged?125f*Mathf.Clamp(ChargeDamageMultiplier,.1f,5)*PeakProgression.ChargeMultiplier:35f+15*ComboCount)*Mathf.Clamp(MeleeDamageMultiplier,.1f,5)*PeakProgression.MeleeMultiplier;
        pendingRange=charged?3.6f:2.4f;
        impactAt=Time.time+PeakAnimationTiming.Hit(clip);float approach=PeakAnimationTiming.Approach(clip);approachAt=approach>=0?Time.time+approach:0;impactPending=true;
    }
    void ResolveMelee()
    {
        LastMeleeHits=0;LastMeleeDamage=0;
        Vector3 center=transform.position+Vector3.up;
        Vector3 forward=Quaternion.Euler(Flying?pitch:0,yaw,0)*Vector3.forward;
        int count=Physics.OverlapSphereNonAlloc(center+forward*pendingRange*.5f,pendingRange,targets,Mask,QueryTriggerInteraction.Ignore);
        Collider nearest=null;float best=float.PositiveInfinity;
        for(int i=0;i<count;i++){
            Collider c=targets[i];targets[i]=null;
            if(!c||c.transform.IsChildOf(transform))continue;
            var enemy=c.GetComponentInParent<PatrolDrone>();var actor=c.GetComponentInParent<CityInteractable>();var section=c.GetComponentInParent<CityBreakableSection>();
            if(!enemy&&!actor&&!section)continue;
            Vector3 point=c.ClosestPoint(center);Vector3 delta=point-center;
            if(delta.magnitude>pendingRange||Vector3.Dot(delta,forward)<.12f*delta.magnitude)continue;
            if(delta.sqrMagnitude>.01f&&Physics.Linecast(center,point,out RaycastHit obstruction,Mask,QueryTriggerInteraction.Ignore)){
                var block=obstruction.collider;
                if(block!=c&&(!enemy||block.GetComponentInParent<PatrolDrone>()!=enemy)&&(!actor||block.GetComponentInParent<CityInteractable>()!=actor)&&(!section||block.GetComponentInParent<CityBreakableSection>()!=section))continue;
            }
            if(delta.sqrMagnitude<best){nearest=c;best=delta.sqrMagnitude;}
        }
        if(nearest){ApplyHit(nearest,impactDamage);LastMeleeHits=1;LastMeleeDamage=impactDamage;}
    }
    void ApplyHit(Collider target,float damage,Vector3? contact=null)
    {
        if (!target || target.transform.IsChildOf(transform)) return;
        HitFlash=Time.time+.13f;
        PeakFoley.EmitImpact(contact??target.ClosestPoint(transform.position+Vector3.up),damage,target.GetComponentInParent<CityInteractable>()?.Type==CityInteractable.Kind.Vehicle);
        var section=target.GetComponentInParent<CityBreakableSection>();
        if(section){if(section.Impact(damage,contact??target.ClosestPoint(transform.position+Vector3.up),View?View.transform.forward:transform.forward))CityGame.Instance?.Life?.ReportCrime(section.transform.position,damage*.75f);return;}
        var actor=target.GetComponentInParent<CityInteractable>();
        if(actor){actor.Impact(damage,View?View.transform.forward:transform.forward,contact??target.ClosestPoint(transform.position+Vector3.up));CityGame.Instance?.Life?.ScareNearby(target.transform.position,14);if(!actor.Reserved)CityGame.Instance?.Life?.ReportCrime(actor.transform.position,damage);}
        else {
            var enemy=target.GetComponentInParent<PatrolDrone>();
            if(enemy)enemy.React(damage,View?View.transform.forward:transform.forward);
            else target.gameObject.SendMessage("Hit",damage,SendMessageOptions.DontRequireReceiver);
        }
    }
    public bool ReleaseHeldAt(CityInteractable target,Vector3 point)
    {
        if(!heldWorld||target!=heldWorld)return false;
        heldWorld.SafeRelease(point);heldWorld=null;carryThrowAt=carryBlockedAt=0;PosePower("carunlift",beamHero?beamHero.ClipDuration("carunlift",1):1);return true;
    }
    void OnControllerColliderHit(ControllerColliderHit collision)
    {
        if(!Flying&&Time.time>=nextSoftContact&&movement.sqrMagnitude>.04f){
            var person=collision.collider.GetComponentInParent<CityInteractable>();
            if(person&&person.Type==CityInteractable.Kind.Person&&!person.Detached&&!person.IsHeld){
                nextSoftContact=Time.time+.6f;
                person.GetComponentInChildren<RecoveredPedestrian>()?.TryStartContact(velocity.sqrMagnitude>.1f?velocity:-collision.normal,false);
            }
        }
        if(!Flying||velocity.sqrMagnitude<225||Time.time<nextHit)return;
        var section=collision.collider.GetComponentInParent<CityBreakableSection>();
        if(section){nextHit=Time.time+.18f;float harm=Mathf.Min(150,velocity.magnitude*2.5f);if(section.Impact(harm,collision.point,velocity))CityGame.Instance?.Life?.ReportCrime(section.transform.position,harm);return;}
        var target=collision.collider.GetComponentInParent<CityInteractable>();
        if(!target){if(Mathf.Abs(collision.normal.y)<.45f){nextHit=Time.time+.5f;if(velocity.sqrMagnitude>4225)ReactToImpact(collision.normal,velocity.magnitude);else if(velocity.sqrMagnitude>1600)PosePower("wallhit",.6f);else ReactToImpact(collision.normal,velocity.magnitude);}return;}
        if(target.IsHeld)return;
        nextHit=Time.time+.18f;float impact=Mathf.Min(85,velocity.magnitude*2.5f);target.Impact(impact,velocity,collision.point);if(!target.Reserved)CityGame.Instance?.Life?.ReportCrime(target.transform.position,impact);
        CityGame.Instance?.Life?.ScareNearby(target.transform.position,18);
    }

 #if PEAK_AUTOTEST
    bool testSocialTap;Vector2 testSocialPoint;
    public void TestSocialPointer(Vector2 topLeft){testing=true;testSocialTap=true;testSocialPoint=topLeft;}
    bool testing,testTurbo,testGesture,testGestureHeld,testGestureWasHeld,testFlightLockTap,testBeamHeld,testStuntHeld,testStuntWasHeld,testStuntPicked; Vector2 testStick,testGesturePoint,testStuntPoint; Pad testGesturePad; [System.NonSerialized] public bool TestSide; [System.NonSerialized] public float TestAngle=115,TestRange=4.2f,TestAim=1;
    public void TestMelee(bool charged){nextPunch=0;QueueMelee(charged);if(impactPending){impactPending=false;LastMeleeImpactTime=Time.time;ResolveMelee();}}
    public void TestQueueMelee(bool charged){nextPunch=0;QueueMelee(charged);}
    public void TestCombatBeam(float dt,bool pressed){beam=pressed;TickCombatInput(dt);}
    public bool TestHold(CityInteractable actor)=>BeginCarry(actor);
    bool testCarryPulse;
    public void TestCarryPress(){testing=true;testCarryPulse=true;}
    public void TestPose(float y,float p,bool fly,Vector2 stick,bool fast){aerial.Reset();testStuntHeld=testStuntWasHeld=testStuntPicked=false;testing=true;testGesture=testGestureHeld=testGestureWasHeld=testFlightLockTap=testBeamHeld=false;stickExtended=locked=false;ResetFlightLockDwell();yaw=heading=y;pitch=p;glide=Vector2.zero;turnSide=0;Flying=fly;testStick=stick;testTurbo=fast;}
    // point in top-left-origin pixels, matching PadRect. Call with held:false to release.
    public void TestJoystickPointer(Vector2 point,bool held){testing=true;testGesture=true;testGesturePoint=point;testGestureHeld=held;}
    public void TestFlightLockTap(){testing=true;testGesture=true;testFlightLockTap=true;}
    public void TestStuntPointer(Vector2 point,bool held){testing=true;testStuntPoint=point;testStuntHeld=held;}
    public bool TestStuntPadPick(Vector2 point)=>Pick(point,false)==Pad.Stunt;
    public void TestHoldBeam(bool held){testing=true;testBeamHeld=held;}
    // GetPosition reads the actual world-space LineRenderer starts, not cached origin values.
    public bool TestBeamStarts(out Vector3 left,out Vector3 right,out Vector3 leftGlow,out Vector3 rightGlow)
    {
        left=right=leftGlow=rightGlow=Vector3.zero;
        if(!BeamLinesActive)return false;
        left=ray.GetPosition(0);right=rayRight.GetPosition(0);leftGlow=beamGlow.GetPosition(0);rightGlow=beamGlowRight.GetPosition(0);
        return ray.useWorldSpace&&rayRight.useWorldSpace&&beamGlow.useWorldSpace&&beamGlowRight.useWorldSpace;
    }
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
