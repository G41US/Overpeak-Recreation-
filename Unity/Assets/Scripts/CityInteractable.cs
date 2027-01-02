using UnityEngine;
using System.Collections.Generic;
using OverPeak.World;

// Nearby traffic, people and props use pooled kinematic bodies until physically affected.
// A detached body is never teleported by the road follower and can be carried or thrown.
[DisallowMultipleComponent]
public sealed class CityInteractable : MonoBehaviour
{
    public enum Kind { Vehicle, Person, Prop }
    public Kind Type { get; private set; }
    public bool IsHeld { get; private set; }
    public bool Detached { get; private set; }
    public bool Reserved { get; set; }
    public bool IsDamaged => health <= 0;
    public bool VisualDestroyed {get; private set;}
    public float Speed => RagdollActive?ragdoll.Speed:body && !body.isKinematic ? body.linearVelocity.magnitude : 0;
    PeakPedestrianRagdoll ragdoll;
    public bool RagdollActive=>ragdoll!=null&&ragdoll.Active;
    public int RagdollJointCount=>RagdollActive?ragdoll.JointCount:0;
    public bool RagdollLimitsValid=>RagdollActive&&ragdoll.LimitsValid;
    public Vector3 RagdollHip=>RagdollActive?ragdoll.HipPosition:transform.position;
    public float RagdollPoseChange=>RagdollActive?ragdoll.PoseChange:0;
    public int RagdollSlotId=>RagdollActive?ragdoll.SlotId:0;
    public bool RagdollRecovered{get;private set;}
    public void CancelRagdollForHold(){if(RagdollActive)ragdoll.CancelForHold();}
    public float FearUntil { get; private set; }
    public bool Frozen=>Time.time<freezeUntil;
    float freezeUntil;
    public void Freeze(float seconds){if(!VisualDestroyed&&!IsHeld){freezeUntil=Mathf.Max(freezeUntil,Time.time+Mathf.Max(0,seconds));if(body&&!body.isKinematic){body.linearVelocity*=.12f;body.angularVelocity*=.12f;}}}
    void FixedUpdate()
    {
        if(RagdollActive)
        {
            if(IsHeld||Reserved){ragdoll.CancelForHold();SetCollision(!IsHeld);return;}
            if(ragdoll.Tick(Frozen))
            {
                RagdollRecovered=ragdoll.LastRecovered;
                SetCollision(true);recycleAt=Time.time+(RagdollRecovered?6:.05f);
            }
        }
        if(Frozen&&body&&!body.isKinematic){body.linearVelocity*=.82f;body.angularVelocity*=.82f;}
    }
    void LateUpdate(){if(RagdollActive)ragdoll.LatePose();}
    void OnDisable(){if(RagdollActive){ragdoll.Cancel(false);SetCollision(true);}}
    public string DisplayName { get; private set; }
    public bool CanRecycle => Detached && !IsHeld && !Reserved && !RagdollActive && Time.time >= recycleAt;
    Rigidbody body; Collider shape;readonly List<Collider> compoundShapes=new List<Collider>(); Animator animator; RecoveredPedestrian recovered;
    float health, maximum, recycleAt, lastImpact;
    VehiclePanelDamage vehicleDamage; public int DamageStage=>vehicleDamage?vehicleDamage.Stage:0;
    // Actor-oriented bounds in metres (not a rotated world AABB). Capture before
    // switching off colliders, including any articulated trailer compound shape.
    public Bounds CarryBounds {get;private set;}
    public float CarryMass=>body?body.mass:75;
    public bool HeavyCarry=>Type==Kind.Vehicle&&(CarryMass>3000||CarryBounds.size.z>6);
    public float LiftWindup=>Type==Kind.Person?.30f:HeavyCarry?.82f:Type==Kind.Vehicle?.52f:.34f;
    public float CarrySpeedScale=>Type==Kind.Person?.90f:HeavyCarry?.58f:Type==Kind.Vehicle?.74f:.94f;
    public float ThrowSpeed=>Type==Kind.Person?8:Mathf.Clamp(34*Mathf.Pow(1200/Mathf.Max(CarryMass,40),.20f),15,47);
    float holdStarted;
    bool carryPoseClear;
    PeakFloatingCarrier floatingCarry;
    static readonly Collider[] carryOverlapHits=new Collider[32];
    static readonly RaycastHit[] carrySweepHits=new RaycastHit[32];
    Vector3 holdOrigin;
    Quaternion holdRotation;
    const int CarrySceneryMask=Physics.DefaultRaycastLayers&~(1<<2)&~(1<<4);
    void IncludeCarryShape(Collider collider,ref Bounds b,ref bool any)
    {
        if(!collider)return;
        Vector3 center,ext;
        bool world=false;
        if(collider is BoxCollider box){center=box.center;ext=box.size*.5f;}
        else if(collider is CapsuleCollider capsule){center=capsule.center;ext=Vector3.one*capsule.radius;ext[capsule.direction]=Mathf.Max(capsule.radius,capsule.height*.5f);}
        else if(collider is SphereCollider sphere){center=sphere.center;ext=Vector3.one*sphere.radius;}
        else {center=collider.bounds.center;ext=collider.bounds.extents;world=true;}
        Quaternion inverse=Quaternion.Inverse(transform.rotation);
        for(int i=0;i<8;i++)
        {
            var point=center+Vector3.Scale(ext,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
            if(!world)point=collider.transform.TransformPoint(point);
            point=inverse*(point-transform.position);
            if(!any){b=new Bounds(point,Vector3.zero);any=true;}else b.Encapsulate(point);
        }
    }
    void CaptureCarryBounds()
    {
        var b=new Bounds(Vector3.up*.5f,Vector3.one);bool any=false;
        IncludeCarryShape(shape,ref b,ref any);foreach(var c in compoundShapes)IncludeCarryShape(c,ref b,ref any);
        b.size=Vector3.Max(Vector3.one*.10f,b.size);CarryBounds=b;
        if(Type==Kind.Vehicle)body.mass=Mathf.Clamp(1200*Mathf.Pow(Mathf.Max(b.size.z,1)/4.5f,1.8f),800,14000);
        else if(Type==Kind.Prop)body.mass=Mathf.Clamp(b.size.x*b.size.y*b.size.z*95,3,240);
        else body.mass=75;
    }
    public bool CarryPlacementClear(Vector3 root,Quaternion rotation)
    {
        Vector3 center=root+rotation*CarryBounds.center;
        Vector3 half=Vector3.Max(Vector3.one*.04f,CarryBounds.extents*.92f);
        if(!floatingCarry)return !Physics.CheckBox(center,half,rotation,CarrySceneryMask,QueryTriggerInteraction.Ignore);
        int count=Physics.OverlapBoxNonAlloc(center,half,carryOverlapHits,rotation,CarrySceneryMask,QueryTriggerInteraction.Ignore);
        // Saturation is conservatively blocked; the query did not prove the
        // entire result set is clear. No ordinary actor or real obstacle is skipped.
        if(count>=carryOverlapHits.Length)return false;
        for(int i=0;i<count;i++)
        {
            var obstruction=carryOverlapHits[i];
            if(!obstruction)continue;
            if(!floatingCarry.IgnoreCarryFloor(obstruction,root)||!floatingCarry.IgnoreCarryFloor(obstruction,center))return false;
        }
        return true;
    }
    public Vector3 CarryWorldCenter=>transform.position+transform.rotation*CarryBounds.center;
    public bool CarryReactionActive=>recovered&&recovered.HeroCarried;
    public int CarryReactionSource=>recovered?recovered.HeroCarrySource:0;
    public bool TryCarryBodyContact(int sign,out Vector3 point){point=Vector3.zero;return recovered&&recovered.TryHeroCarryContact(sign,out point);}
    public void SetCarryReaction(bool flying){if(IsHeld&&recovered)recovered.ApplyHeroCarryPose(flying);}

    Vector3 originalScale;Renderer[] originalRenderers;bool[] originalVisibility;
    public static CityInteractable Attach(GameObject go,Kind kind,Collider collider,string title,Animator anim=null)
    {
        var it=go.AddComponent<CityInteractable>();it.Type=kind;it.DisplayName=title;it.shape=collider;it.animator=anim;it.recovered=go.GetComponentInChildren<RecoveredPedestrian>();it.originalScale=go.transform.localScale;
        it.maximum=kind==Kind.Vehicle?160:kind==Kind.Prop?40:100;
        if(kind!=Kind.Person){it.originalRenderers=go.GetComponentsInChildren<Renderer>(true);it.originalVisibility=new bool[it.originalRenderers.Length];for(int i=0;i<it.originalRenderers.Length;i++)it.originalVisibility[i]=it.originalRenderers[i].enabled;}
        it.body=go.AddComponent<Rigidbody>();
        it.body.mass=kind==Kind.Vehicle?1200:kind==Kind.Person?75:18;
        it.body.collisionDetectionMode=CollisionDetectionMode.Discrete;
        if(collider)collider.gameObject.layer=4; // the camera looks past traffic and people; beams and hands still hit them
        it.ResetForPool();return it;
    }
    public void RegisterCompoundShape(Collider extra){if(!extra||compoundShapes.Contains(extra))return;compoundShapes.Add(extra);extra.gameObject.layer=4;extra.enabled=!IsHeld&&!VisualDestroyed;originalRenderers=GetComponentsInChildren<Renderer>(true);originalVisibility=new bool[originalRenderers.Length];for(int i=0;i<originalRenderers.Length;i++)originalVisibility[i]=originalRenderers[i].enabled;}
    void SetCollision(bool enabled){if(shape)shape.enabled=enabled;foreach(var c in compoundShapes)if(c)c.enabled=enabled;}
    public void ResetForPool()
    {
        if(RagdollActive)ragdoll.Cancel(false);RagdollRecovered=false;
        if(!body)return;
        if(vehicleDamage)vehicleDamage.Restore();
        if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
        body.collisionDetectionMode=CollisionDetectionMode.Discrete;
        body.interpolation=RigidbodyInterpolation.None; // moved by its transform; interpolation would pull it back every frame
        body.isKinematic=true;body.useGravity=false;IsHeld=false;Detached=false;Reserved=false;health=maximum;freezeUntil=0;FearUntil=0;recycleAt=0;lastImpact=0;
        transform.localScale=originalScale;SetCollision(true);if(animator)animator.enabled=true;if(recovered){recovered.SetHeroCarried(false);recovered.SetSuspended(false);recovered.SetMotion(0);}VisualDestroyed=false;if(originalRenderers!=null)for(int i=0;i<originalRenderers.Length;i++)if(originalRenderers[i])originalRenderers[i].enabled=originalVisibility[i];
    }
    public bool TryHold()
    {
        if(!isActiveAndEnabled||!body||IsHeld||(Type!=Kind.Person&&IsDamaged))return false;
        CancelRagdollForHold();RagdollRecovered=false;
        carryPoseClear=false;floatingCarry=GetComponent<PeakFloatingCarrier>();CaptureCarryBounds();holdOrigin=transform.position;holdRotation=transform.rotation;holdStarted=Time.time;
        if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
        body.collisionDetectionMode=CollisionDetectionMode.Discrete;
        body.interpolation=RigidbodyInterpolation.None;body.isKinematic=true;body.useGravity=false;
        Detached=IsHeld=true;SetCollision(false);if(animator)animator.enabled=false;if(recovered){recovered.SetSuspended(true);recovered.SetHeroCarried(true);}
        return true;
    }
    public bool Follow(Vector3 position,Quaternion rotation,float dt)
    {
        carryPoseClear=false;if(!IsHeld)return false;
        // Weight-dependent acquisition arc, followed by an exact hand attachment.
        // A permanently smoothed world target would trail metres behind in fast flight.
        float t=Mathf.Clamp01((Time.time-holdStarted)/LiftWindup),ease=t*t*(3-2*t);
        Vector3 next=Vector3.Lerp(holdOrigin,position,ease)+Vector3.up*Mathf.Sin(t*Mathf.PI)*(Type==Kind.Person?.11f:.30f);
        Quaternion facing=Quaternion.Slerp(holdRotation,rotation,ease);
        if(!CarryPlacementClear(next,facing))return false;
        if(t>=1){
            // Swept actual bounds prevent a fast carrier tunnelling a held
            // vehicle through narrow scenery even when both endpoints are clear.
            Vector3 from=CarryWorldCenter,delta=next+facing*CarryBounds.center-from;
            float distance=delta.magnitude;
            if(distance>.02f)
            {
                Vector3 half=Vector3.Max(Vector3.one*.035f,CarryBounds.extents*.85f);
                if(!floatingCarry)
                {
                    if(Physics.BoxCast(from,half,delta/distance,out _,transform.rotation,distance,CarrySceneryMask,QueryTriggerInteraction.Ignore))return false;
                }
                else
                {
                    int count=Physics.BoxCastNonAlloc(from,half,delta/distance,carrySweepHits,transform.rotation,distance,CarrySceneryMask,QueryTriggerInteraction.Ignore);
                    if(count>=carrySweepHits.Length)return false;
                    for(int i=0;i<count;i++)
                    {
                        var obstruction=carrySweepHits[i].collider;
                        if(!obstruction)continue;
                        // Both ends and midpoint must remain open water before
                        // the artificial slab is skipped for the boat only.
                        if(!floatingCarry.IgnoreCarryFloor(obstruction,from)||
                           !floatingCarry.IgnoreCarryFloor(obstruction,from+delta*.5f)||
                           !floatingCarry.IgnoreCarryFloor(obstruction,from+delta))return false;
                    }
                }
            }
        }
        transform.SetPositionAndRotation(next,facing);carryPoseClear=true;return true;
    }
    public bool CarryAttached=>IsHeld&&carryPoseClear&&Time.time>=holdStarted+LiftWindup;

    public void Release(Vector3 velocity)
    {
        if(!IsHeld)return;IsHeld=false;if(recovered)recovered.SetHeroCarried(false);SetCollision(true);
        Vector3 spin=Type==Kind.Person?Vector3.zero:Vector3.Cross(Vector3.up,velocity.normalized)*(HeavyCarry?.65f:2.4f);
        Detach(velocity,spin);
    }
    public void SafeRelease(Vector3 point)
    {
        if(!IsHeld)return;
        transform.SetPositionAndRotation(point,Quaternion.Euler(0,transform.eulerAngles.y,0));
        IsHeld=false;if(recovered)recovered.SetHeroCarried(false);SetCollision(true);
        if(Type==Kind.Person)
        {
            // A gentle set-down is not an impact: let the civilian return to a
            // living upright pose while the city recycles this detached actor normally.
            body.isKinematic=true;body.useGravity=false;body.interpolation=RigidbodyInterpolation.None;
            Detached=true;recycleAt=Time.time+7;if(animator)animator.enabled=true;
            if(recovered){recovered.SetSuspended(false);recovered.SetMotion(0);}
        }
        else Detach(Vector3.down*.5f,Vector3.zero);
    }
    void Detach(Vector3 velocity,Vector3 spin)
    {
        if(!body)return;
        Detached=true;RagdollRecovered=false;recycleAt=Time.time+(Type==Kind.Person?7:18);
        // A reserved rescue and a safe set-down must never be ragdolled. Only
        // real civilian impacts or a purposeful moving release use joint physics.
        if(Type==Kind.Person&&recovered&&!Reserved&&!IsHeld&&velocity.sqrMagnitude>1.25f)
        {
            if(ragdoll==null)ragdoll=new PeakPedestrianRagdoll(transform,recovered);
            if(ragdoll.TryStart(velocity,spin))
            {
                if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
                body.collisionDetectionMode=CollisionDetectionMode.Discrete;body.interpolation=RigidbodyInterpolation.None;
                body.isKinematic=true;body.useGravity=false;SetCollision(false);
                if(animator)animator.enabled=false;return;
            }
        }
        if(animator)animator.enabled=false;if(recovered)recovered.SetSuspended(true);
        body.isKinematic=false;body.useGravity=true;body.interpolation=RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
        body.linearVelocity=Vector3.ClampMagnitude(velocity,65);
        body.angularVelocity=Vector3.ClampMagnitude(spin,5);
    }
    public void Scare(float seconds)
    {
        if(Type==Kind.Person&&!Detached)FearUntil=Mathf.Max(FearUntil,Time.time+seconds);
    }
    public void Hit(float damage)=>Impact(damage,Vector3.up+transform.forward);
    public void Impact(float damage,Vector3 direction,Vector3? contact=null)
    {
        if(damage<=0||float.IsNaN(damage)||float.IsInfinity(damage)||!isActiveAndEnabled||IsHeld||(Type!=Kind.Person&&IsDamaged)||Time.time<lastImpact+.09f)return;
        lastImpact=Time.time;health=Mathf.Max(0,health-damage);
        if(Type==Kind.Person&&damage<12){if(recovered&&!RagdollActive)recovered.TryStartContact(direction,false);Scare(4);return;}
        var dir=direction.sqrMagnitude>.01f?direction.normalized:Vector3.up;
        float force=Type==Kind.Vehicle?Mathf.Clamp(damage*.20f,2,22):Mathf.Clamp(damage*.27f,3,20);
        var velocity=dir*force+Vector3.up*Mathf.Min(5,force*.22f);
        if(RagdollActive){ragdoll.AddImpulse(velocity);return;}
        if(Detached&&!body.isKinematic){body.AddForce(velocity,ForceMode.VelocityChange);recycleAt=Time.time+10;}
        else Detach(velocity,Vector3.Cross(dir,Vector3.up)*1.8f);
        if(Type==Kind.Vehicle)
        {
            Vector3 at=contact??(shape?shape.ClosestPoint(transform.position+Vector3.up*.7f-dir*4):transform.position+Vector3.up*.7f);
            if(IsDamaged){BreakVehicle(at,dir);return;}
            DamagePanel(at,dir);
        }
        if(Type==Kind.Prop&&IsDamaged)
        {
            if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
            body.collisionDetectionMode=CollisionDetectionMode.Discrete;body.isKinematic=true;body.useGravity=false;SetCollision(false);recycleAt=Time.time+8;
            VisualDestroyed=true;if(originalRenderers!=null)foreach(var r in originalRenderers)if(r)r.enabled=false;
            CityGame.Instance?.IncidentFx?.Shatter(transform.position+Vector3.up*.35f);return;
        }
        CityGame.Instance?.IncidentFx?.Burst(transform.position+Vector3.up*.4f,false);
    }
    void DamagePanel(Vector3 point,Vector3 direction)
    {
        if(health>maximum*.8f)return;
        if(!vehicleDamage)vehicleDamage=gameObject.AddComponent<VehiclePanelDamage>();
        vehicleDamage.Apply(point,direction,health/maximum);
    }
    void BreakVehicle(Vector3 point,Vector3 direction)
    {
        if(VisualDestroyed)return;
        VisualDestroyed=true;Detached=true;IsHeld=false;health=0;recycleAt=Time.time+8;
        if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
        body.collisionDetectionMode=CollisionDetectionMode.Discrete;body.isKinematic=true;body.useGravity=false;SetCollision(false);
        if(originalRenderers!=null)foreach(var r in originalRenderers)if(r)r.enabled=false;
        CityGame.Instance?.IncidentFx?.ShatterVehicle(point,direction);
    }
    void OnCollisionEnter(Collision collision)
    {
        if(!Detached||IsHeld||VisualDestroyed||collision.contactCount==0||collision.gameObject.layer==2||collision.relativeVelocity.sqrMagnitude<25||Time.time<lastImpact+.16f)return;
        lastImpact=Time.time;
        CityGame.Instance?.IncidentFx?.Burst(collision.GetContact(0).point,false);
        var other=collision.collider.GetComponentInParent<CityInteractable>();
        if(other&&other!=this&&!other.Detached)other.Impact(Mathf.Min(80,collision.relativeVelocity.magnitude*5),body.linearVelocity,collision.GetContact(0).point);
        var section=collision.collider.GetComponentInParent<CityBreakableSection>();
        if(section)section.Impact(Mathf.Min(160,collision.relativeVelocity.magnitude*3.5f),collision.GetContact(0).point,body.linearVelocity);
        if(Type==Kind.Vehicle&&collision.relativeVelocity.sqrMagnitude>225)
        {
            health=Mathf.Max(0,health-Mathf.Min(160,collision.relativeVelocity.magnitude*3));
            if(health<=0)BreakVehicle(collision.GetContact(0).point,body.linearVelocity);else DamagePanel(collision.GetContact(0).point,-collision.GetContact(0).normal);
        }
    }
}
