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
    public float Speed => body && !body.isKinematic ? body.linearVelocity.magnitude : 0;
    public float FearUntil { get; private set; }
    public bool Frozen=>Time.time<freezeUntil;
    float freezeUntil;
    public void Freeze(float seconds){if(!VisualDestroyed&&!IsHeld){freezeUntil=Mathf.Max(freezeUntil,Time.time+Mathf.Max(0,seconds));if(body&&!body.isKinematic){body.linearVelocity*=.12f;body.angularVelocity*=.12f;}}}
    void FixedUpdate(){if(Frozen&&body&&!body.isKinematic){body.linearVelocity*=.82f;body.angularVelocity*=.82f;}}
    public string DisplayName { get; private set; }
    public bool CanRecycle => Detached && !IsHeld && !Reserved && Time.time >= recycleAt;
    Rigidbody body; Collider shape;readonly List<Collider> compoundShapes=new List<Collider>(); Animator animator; RecoveredPedestrian recovered;
    float health, maximum, recycleAt, lastImpact;
    VehiclePanelDamage vehicleDamage; public int DamageStage=>vehicleDamage?vehicleDamage.Stage:0;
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
        if(!body)return;
        if(vehicleDamage)vehicleDamage.Restore();
        if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
        body.collisionDetectionMode=CollisionDetectionMode.Discrete;
        body.interpolation=RigidbodyInterpolation.None; // moved by its transform; interpolation would pull it back every frame
        body.isKinematic=true;body.useGravity=false;IsHeld=false;Detached=false;Reserved=false;health=maximum;freezeUntil=0;FearUntil=0;recycleAt=0;lastImpact=0;
        transform.localScale=originalScale;SetCollision(true);if(animator)animator.enabled=true;if(recovered){recovered.SetSuspended(false);recovered.SetMotion(0);}VisualDestroyed=false;if(originalRenderers!=null)for(int i=0;i<originalRenderers.Length;i++)if(originalRenderers[i])originalRenderers[i].enabled=originalVisibility[i];
    }
    public bool TryHold()
    {
        if(!isActiveAndEnabled||!body||IsHeld||(Type!=Kind.Person&&IsDamaged))return false;
        if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
        body.collisionDetectionMode=CollisionDetectionMode.Discrete;
        body.interpolation=RigidbodyInterpolation.None;body.isKinematic=true;body.useGravity=false;
        Detached=IsHeld=true;SetCollision(false);if(animator)animator.enabled=false;if(recovered)recovered.SetSuspended(true);
        return true;
    }
    public void Follow(Vector3 position,Quaternion rotation,float dt)
    {
        if(!IsHeld)return;
        // Kinematic while held so the physics solver cannot jitter the hero or tunnels.
        transform.SetPositionAndRotation(Vector3.Lerp(transform.position,position,1-Mathf.Exp(-15*dt)),
            Quaternion.Slerp(transform.rotation,rotation,1-Mathf.Exp(-9*dt)));
    }
    public void Release(Vector3 velocity)
    {
        if(!IsHeld)return;IsHeld=false;SetCollision(true);Detach(velocity,Vector3.zero);
    }
    public void SafeRelease(Vector3 point)
    {
        if(!IsHeld)return;
        transform.SetPositionAndRotation(point,Quaternion.Euler(0,transform.eulerAngles.y,0));
        IsHeld=false;SetCollision(true);Detach(Vector3.down*.5f,Vector3.zero);
    }
    void Detach(Vector3 velocity,Vector3 spin)
    {
        if(!body)return;
        Detached=true;recycleAt=Time.time+(Type==Kind.Person?7:18);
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
        if(Type==Kind.Person&&damage<12){if(recovered)recovered.TryStartContact(direction,false);Scare(4);return;}
        var dir=direction.sqrMagnitude>.01f?direction.normalized:Vector3.up;
        float force=Type==Kind.Vehicle?Mathf.Clamp(damage*.20f,2,22):Mathf.Clamp(damage*.27f,3,20);
        var velocity=dir*force+Vector3.up*Mathf.Min(5,force*.22f);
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
