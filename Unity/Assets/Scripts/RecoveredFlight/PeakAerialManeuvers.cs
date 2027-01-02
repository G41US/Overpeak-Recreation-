using UnityEngine;

// Explicit right-side swipe pad: no reinterpretation of joystick or camera drags.
// The state changes only with an engaged, launched flight. It owns neither the
// joystick/latch nor camera yaw, and a barrel roll rotates the visual rig only.
public sealed class PeakAerialManeuvers
{
    public enum Move { None, RollLeft, RollRight, Climb, Dive, Brake }
    public const float SwipeUnits=24f, BrakeHold=.18f, MinimumSpeed=8f;
    const float RollDuration=.92f, ClimbDuration=1.30f, DiveDuration=1.18f;
    Move pending;
    Vector2 origin;
    bool held,owned,consumed,keyBrake;
    float heldTime,clock,cooldown;
    public Move Current {get;private set;}
    public bool Active=>Current!=Move.None;
    public bool Braking=>Current==Move.Brake;
    public bool InputHeld=>held||keyBrake;
    public bool NeedsClearance=>pending!=Move.None||Current==Move.RollLeft||Current==Move.RollRight||Current==Move.Dive;
    public float RollDegrees
    {
        get{
            if(Current!=Move.RollLeft&&Current!=Move.RollRight)return 0;
            float t=Mathf.Clamp01(clock/RollDuration);
            return (Current==Move.RollLeft?1:-1)*360f*Mathf.SmoothStep(0,1,t);
        }
    }
    float Duration=>Current==Move.Climb?ClimbDuration:Current==Move.Dive?DiveDuration:RollDuration;
    public string Label
    {
        get{
            switch(Current){
                case Move.RollLeft: case Move.RollRight:return "ROLL";
                case Move.Climb:return "CLIMB";case Move.Dive:return "DIVE";case Move.Brake:return "BRAKE";
                default:return "AIR TRICK";
            }
        }
    }
    public void BeginInputFrame(){held=false;keyBrake=false;pending=Move.None;}
    // Top-left origin screen points, just like PeakPlayer.PadRect.
    public static Move Classify(Vector2 delta,float units)
    {
        if(delta.sqrMagnitude<SwipeUnits*SwipeUnits*units*units)return Move.None;
        return Mathf.Abs(delta.x)>Mathf.Abs(delta.y)
            ?(delta.x<0?Move.RollLeft:Move.RollRight)
            :(delta.y<0?Move.Climb:Move.Dive);
    }
    public void Pointer(Vector2 point,bool begin,float units)
    {
        if(begin){origin=point;owned=true;consumed=false;heldTime=0;}
        if(!owned)return;
        held=true;
        if(consumed)return;
        var request=Classify(point-origin,Mathf.Max(.5f,units));
        if(request!=Move.None){pending=request;consumed=true;}
    }
    public void Keyboard(Move direction,bool brake)
    {
        if(direction!=Move.None)pending=direction;
        keyBrake=brake;
    }
    void Finish(float rest=.18f){Current=Move.None;clock=0;cooldown=rest;}
    public void Cancel()
    {
        // If a collision/release cancels a maneuver, the existing finger
        // cannot restart it until it releases and starts a fresh gesture.
        if(held)consumed=true;
        pending=Move.None;Finish(.25f);
    }
    public void Reset()
    {
        Current=pending=Move.None;held=owned=consumed=keyBrake=false;heldTime=clock=cooldown=0;
    }
    public void Tick(float dt,bool available,bool safeRoll,bool safeDive,bool safeClimb,float speed)
    {
        if(held)heldTime+=Mathf.Max(0,dt);else{owned=consumed=false;heldTime=0;}
        cooldown=Mathf.Max(0,cooldown-dt);
        if(!available){if(Active||held||pending!=Move.None)Cancel();return;}
        if((Current==Move.RollLeft||Current==Move.RollRight)&&!safeRoll||Current==Move.Dive&&!safeDive||Current==Move.Climb&&!safeClimb){Cancel();return;}
        if(Current==Move.Brake&&(!held&&!keyBrake||consumed))Finish(0);
        if(Current==Move.None&&pending!=Move.None&&cooldown<=0&&speed>=MinimumSpeed)
        {
            bool safe=pending==Move.Dive?safeDive:pending==Move.Climb?safeClimb:safeRoll;
            if(safe){Current=pending;clock=0;}
        }
        if(Current==Move.None&&cooldown<=0&&(keyBrake||held&&!consumed&&heldTime>=BrakeHold))
        {Current=Move.Brake;clock=0;}
        if(!Active||Braking)return;
        clock+=Mathf.Max(0,dt);
        if(clock>=Duration)Finish();
    }
    public Vector3 ShapeTarget(Vector3 desired,Vector3 levelForward,float altitude)
    {
        if(Current==Move.None||Braking)return desired;
        float max=desired.magnitude;
        if(max<.01f)return desired;
        Vector3 forward=Vector3.ProjectOnPlane(desired,Vector3.up);
        if(forward.sqrMagnitude<.01f)forward=Vector3.ProjectOnPlane(levelForward,Vector3.up);
        if(forward.sqrMagnitude<.01f)forward=Vector3.forward;
        forward.Normalize();
        float t=Mathf.Clamp01(clock/Duration);
        float weight=Mathf.Sin(t*Mathf.PI);weight*=weight;
        if(Current==Move.RollLeft||Current==Move.RollRight)
        {
            // A small two-sided barrel path complements the visual 360: no
            // teleport/heading override, its offsets cancel across the trick.
            var side=Vector3.Cross(Vector3.up,forward);
            float sign=Current==Move.RollLeft?-1:1;
            var up=Vector3.Cross(forward,side);
            float phase=t*2*Mathf.PI;
            return (desired.normalized+side*(sign*.22f*Mathf.Sin(phase)*weight)+
                up*(.14f*Mathf.Cos(phase)*weight)).normalized*max;
        }
        float angle=Current==Move.Dive?-68f:52f;
        var arc=forward*Mathf.Cos(angle*Mathf.Deg2Rad)+Vector3.up*Mathf.Sin(angle*Mathf.Deg2Rad);
        // Keep all normal direction/magnitude controls live at entry and exit.
        var result=Vector3.Slerp(desired.normalized,arc,weight)*max;
        if(!PeakFlightAltitude.CanClimb(altitude)&&result.y>0)result.y=0;
        return result;
    }
    // Monotonic, frame-rate-independent hold brake; preserves existing latch
    // and never teleports or overrides the controller collision checks.
    public static Vector3 BrakeVelocity(Vector3 v,float dt)
    {
        var next=v*Mathf.Exp(-4.7f*Mathf.Max(0,dt));
        return next.sqrMagnitude<.01f?Vector3.zero:next;
    }
#if PEAK_AUTOTEST
    public static bool PolicySelfTest()
    {
        if(Classify(new Vector2(5,4),1)!=Move.None||Classify(new Vector2(-30,2),1)!=Move.RollLeft||
            Classify(new Vector2(2,-60),2)!=Move.Climb||Classify(new Vector2(3,35),1)!=Move.Dive)return false;
        var a=new PeakAerialManeuvers();
        a.BeginInputFrame();a.Pointer(Vector2.zero,true,1);a.Tick(.05f,true,true,true,true,32);
        if(a.Active)return false;
        a.BeginInputFrame();a.Pointer(Vector2.right*30,false,1);a.Tick(.05f,true,true,true,true,32);
        if(a.Current!=Move.RollRight)return false;
        a.BeginInputFrame();a.Tick(.4f,true,true,true,true,32);
        if(Mathf.Abs(a.RollDegrees)<140||Mathf.Abs(a.RollDegrees)>220)return false;
        a.Cancel();if(a.Active||a.RollDegrees!=0)return false;
        a.Reset();a.BeginInputFrame();a.Pointer(Vector2.zero,true,1);a.Tick(.2f,true,true,true,true,32);
        if(!a.Braking)return false;
        var v=BrakeVelocity(Vector3.forward*105,.1f);
        if(v.magnitude<=0||v.magnitude>=105||BrakeVelocity(v,.1f).magnitude>=v.magnitude)return false;
        a.BeginInputFrame();a.Tick(.1f,true,true,true,true,v.magnitude);
        return !a.Active;
    }
#endif
}
