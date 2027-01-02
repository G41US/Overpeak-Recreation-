using System.Collections.Generic;
using UnityEngine;

// Non-graphic secondary physics for recovered civilians. Eleven world-sized rigid
// bodies drive the original skin through joint rotations, avoiding nested scaled
// avatar rigidbodies. Each slot is reused, and only four can simulate at once.
public sealed class PeakPedestrianRagdoll
{
    public const int Capacity=4, LimbCount=11;
    static readonly List<Slot> slots=new List<Slot>(Capacity);
    static readonly string[] JointNames={"Hips","Spine2","Head","LeftArm","LeftForeArm","RightArm","RightForeArm","LeftUpLeg","LeftLeg","RightUpLeg","RightLeg"};
    static readonly string[] TipNames={"Spine2","Neck","Head","LeftForeArm","LeftHand","RightForeArm","RightHand","LeftLeg","LeftFoot","RightLeg","RightFoot"};
    static readonly int[] Parents={-1,0,1,1,3,1,5,0,7,0,9};
    static readonly float[] Masses={16,19,4,3,2,3,2,9,5,9,5};
    static readonly float[] Radii={.15f,.15f,.105f,.07f,.06f,.07f,.06f,.087f,.065f,.087f,.065f};
    sealed class Slot
    {
        public GameObject root;
        public bool used;
        public readonly Rigidbody[] bodies=new Rigidbody[LimbCount];
        public readonly CapsuleCollider[] shapes=new CapsuleCollider[LimbCount];
        public readonly CharacterJoint[] joints=new CharacterJoint[LimbCount];
    }

    readonly Transform owner;
    readonly RecoveredPedestrian pedestrian;
    Transform[] bones;
    Transform hip;
    Vector3 hipRest;
    readonly Transform[] links=new Transform[LimbCount];
    readonly Quaternion[] rotations=new Quaternion[LimbCount],initialRotations=new Quaternion[LimbCount];
    Slot slot;
    float started,quiet;
    public bool Active=>slot!=null;
    public float Speed=>Active?slot.bodies[0].linearVelocity.magnitude:0;
    public static int ActiveSlots {get{int n=0;foreach(var s in slots)if(s.root&&s.used)n++;return n;}}
    public static int AllocatedSlots {get{int n=0;foreach(var s in slots)if(s.root)n++;return n;}}
    public int JointCount=>Active?LimbCount-1:0;
    public int SlotId=>Active?slot.root.GetInstanceID():0;
    public Vector3 HipPosition=>Active?slot.bodies[0].position:owner.position;
    public float PoseChange
    {
        get{float max=0;if(Active)for(int i=0;i<LimbCount;i++)max=Mathf.Max(max,Quaternion.Angle(slot.bodies[i].rotation,initialRotations[i]));return max;}
    }
    public bool LastRecovered{get;private set;}

    public PeakPedestrianRagdoll(Transform owner,RecoveredPedestrian pedestrian)
    {
        this.owner=owner;this.pedestrian=pedestrian;
    }

    static Slot Acquire()
    {
        for(int i=slots.Count-1;i>=0;i--)if(!slots[i].root)slots.RemoveAt(i);
        foreach(var s in slots)if(!s.used){s.used=true;return s;}
        if(slots.Count>=Capacity)return null;
        var slot=new Slot{root=new GameObject("Civilian physical joints (pooled)"),used=true};
        slot.root.SetActive(false);
        for(int i=0;i<LimbCount;i++)
        {
            var go=new GameObject("Joint "+JointNames[i]);go.layer=4;go.transform.SetParent(slot.root.transform,false);
            var body=slot.bodies[i]=go.AddComponent<Rigidbody>();
            body.isKinematic=true;body.useGravity=false;body.mass=Masses[i];
            body.interpolation=RigidbodyInterpolation.None;body.maxAngularVelocity=12;
            body.linearDamping=.2f;body.angularDamping=.85f;
            body.solverIterations=8;body.solverVelocityIterations=3;
            var capsule=slot.shapes[i]=go.AddComponent<CapsuleCollider>();capsule.direction=1;capsule.enabled=false;
            if(Parents[i]>=0)
            {
                var joint=slot.joints[i]=go.AddComponent<CharacterJoint>();
                joint.autoConfigureConnectedAnchor=false;joint.enableCollision=false;
                joint.enablePreprocessing=false;joint.enableProjection=true;
                joint.projectionDistance=.08f;joint.projectionAngle=35;
            }
        }
        slots.Add(slot);return slot;
    }
    static Transform Bone(Transform[] rig,string name)
    {
        foreach(var t in rig)if(t&&t.name==name)return t;
        return null;
    }

    public bool TryStart(Vector3 velocity,Vector3 spin)
    {
        if(Active){AddImpulse(velocity);return true;}
        // Prefer bounded articulated physics nearby; no invisible joint simulation.
        if(!owner||!pedestrian||!pedestrian.Ready||ActiveSlots>=Capacity)return false;
        var hero=CityGame.Instance?.Player;
        if(hero&&(hero.transform.position-owner.position).sqrMagnitude>70*70)return false;
        if(!pedestrian.BeginPhysicalRagdoll(out bones))return false;
        for(int i=0;i<LimbCount;i++)
        {
            links[i]=Bone(bones,JointNames[i]);
            if(!links[i]||!Bone(bones,TipNames[i])){pedestrian.SetSuspended(false);return false;}
        }
        hip=links[0];hipRest=hip.localPosition;
        var s=Acquire();
        if(s==null){pedestrian.SetSuspended(false);return false;}
        slot=s;LastRecovered=false;
        // Keep physics objects under the actor for ray picking but do not move
        // the actor root during simulation. All collider sizes are world metres.
        slot.root.transform.SetParent(owner,false);
        slot.root.transform.localPosition=Vector3.zero;
        slot.root.transform.localRotation=Quaternion.identity;
        var scale=owner.lossyScale;
        slot.root.transform.localScale=new Vector3(1/Mathf.Max(.001f,Mathf.Abs(scale.x)),1/Mathf.Max(.001f,Mathf.Abs(scale.y)),1/Mathf.Max(.001f,Mathf.Abs(scale.z)));
        for(int i=0;i<LimbCount;i++)
        {
            var bone=links[i];var tip=Bone(bones,TipNames[i]);
            var d=tip.position-bone.position;
            if(i==2)d=owner.up*.18f;
            float len=Mathf.Clamp(d.magnitude,.13f,i==0?.50f:.62f);
            var axis=d.sqrMagnitude>.0001f?d.normalized:owner.up;
            var body=slot.bodies[i];
            var q=Quaternion.FromToRotation(Vector3.up,axis);
            body.transform.SetPositionAndRotation(bone.position,q);initialRotations[i]=q;
            rotations[i]=Quaternion.Inverse(q)*bone.rotation;
            var col=slot.shapes[i];col.radius=Radii[i];col.height=Mathf.Max(col.radius*2,len+col.radius);
            col.center=Vector3.up*(i==2?.035f:len*.46f);
            var joint=slot.joints[i];
            if(joint)
            {
                joint.connectedBody=slot.bodies[Parents[i]];
                joint.anchor=Vector3.zero;
                joint.connectedAnchor=joint.connectedBody.transform.InverseTransformPoint(bone.position);
                // Flexion about a stable perpendicular axis; bounded twist and swing.
                joint.axis=Vector3.right;joint.swingAxis=Vector3.up;
                bool hinge=i==4||i==6||i==8||i==10;
                joint.lowTwistLimit=new SoftJointLimit{limit=hinge?-12:-40};
                joint.highTwistLimit=new SoftJointLimit{limit=hinge?100:40};
                joint.swing1Limit=new SoftJointLimit{limit=hinge?18:55};
                joint.swing2Limit=new SoftJointLimit{limit=hinge?15:45};
            }
        }
        slot.root.SetActive(true);
        for(int i=0;i<LimbCount;i++)slot.shapes[i].enabled=true;
        // Limbs must never fight one another. Other bodies and the street still collide.
        for(int i=0;i<LimbCount;i++)for(int j=i+1;j<LimbCount;j++)Physics.IgnoreCollision(slot.shapes[i],slot.shapes[j],true);
        if(hero)foreach(var own in hero.GetComponentsInChildren<Collider>())if(own&&own.enabled)
            for(int i=0;i<LimbCount;i++)Physics.IgnoreCollision(slot.shapes[i],own,true);
        Physics.SyncTransforms();
        Vector3 launch=Vector3.ClampMagnitude(velocity,12);
        for(int i=0;i<LimbCount;i++)
        {
            var b=slot.bodies[i];
            b.isKinematic=false;b.useGravity=true;b.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            b.linearVelocity=launch+Vector3.ClampMagnitude(Vector3.Cross(spin,b.position-slot.bodies[0].position),1.4f);
            b.angularVelocity=Vector3.ClampMagnitude(spin*(i==0||i==1?1:.65f),5);
        }
        started=Time.time;quiet=0;return true;
    }

    public void AddImpulse(Vector3 velocity)
    {
        if(!Active)return;
        var kick=Vector3.ClampMagnitude(velocity,5);
        for(int i=0;i<LimbCount;i++)slot.bodies[i].AddForce(kick*(i<2?1:.65f),ForceMode.VelocityChange);
        quiet=0;
    }

    public bool LimitsValid
    {
        get
        {
            if(!Active)return false;
            for(int i=1;i<LimbCount;i++)
            {
                var j=slot.joints[i];
                if(!j||j.connectedBody!=slot.bodies[Parents[i]]||j.enableCollision||
                   j.lowTwistLimit.limit>=0||j.highTwistLimit.limit<=0||j.highTwistLimit.limit>110||
                   j.swing1Limit.limit<=0||j.swing1Limit.limit>60||j.swing2Limit.limit<=0||j.swing2Limit.limit>60)return false;
            }
            for(int i=0;i<LimbCount;i++)if(slot.bodies[i].isKinematic||!slot.shapes[i].enabled)return false;
            return true;
        }
    }

    public void LatePose()
    {
        if(!Active||!hip)return;
        hip.position=slot.bodies[0].position;
        // Parents first, then articulated branches; retain source translations,
        // bind scales and the skin's native rig instead of tearing out the mesh.
        for(int i=0;i<LimbCount;i++)links[i].rotation=slot.bodies[i].rotation*rotations[i];
    }

    bool Ground(out Vector3 place)
    {
        place=default;
        if(!Active)return false;
        int scenery=Physics.DefaultRaycastLayers&~(1<<4);
        Vector3 p=slot.bodies[0].position;
        for(int i=0;i<9;i++)
        {
            Vector3 offset=i==0?Vector3.zero:Quaternion.Euler(0,(i-1)*45,0)*Vector3.forward*.62f;
            if(!Physics.Raycast(p+offset+Vector3.up*.45f,Vector3.down,out var hit,2.6f,scenery,QueryTriggerInteraction.Ignore)||hit.normal.y<.7f)continue;
            Vector3 candidate=hit.point+Vector3.up*.035f;
            if(!Physics.CheckCapsule(candidate+Vector3.up*.29f,candidate+Vector3.up*1.38f,.23f,scenery,QueryTriggerInteraction.Ignore))
            {place=candidate;return true;}
        }
        return false;
    }

    // Called at fixed timestep by the owning actor. Never recover in midair.
    public bool Tick(bool frozen)
    {
        if(!Active)return false;
        float max=0;
        for(int i=0;i<LimbCount;i++)
        {
            var b=slot.bodies[i];
            b.linearVelocity=Vector3.ClampMagnitude(b.linearVelocity,16)*(frozen?.82f:1);
            b.angularVelocity=Vector3.ClampMagnitude(b.angularVelocity,12)*(frozen?.82f:1);
            max=Mathf.Max(max,b.linearVelocity.magnitude);
        }
        if(frozen){quiet=0;return false;}
        float elapsed=Time.time-started;
        // Light settling damping only after real ground contact; never slow
        // an airborne throw just to enter an animation.
        if(elapsed>2.1f&&max<4.5f&&Ground(out _))
            for(int i=0;i<LimbCount;i++){slot.bodies[i].linearVelocity*=.94f;slot.bodies[i].angularVelocity*=.92f;}
        quiet=max<1.05f?quiet+Time.fixedDeltaTime:0;
        if(elapsed>1.3f&&(quiet>.42f||elapsed>4.6f&&max<3.5f)&&Ground(out var place))
        {
            Recover(place);LastRecovered=true;return true;
        }
        // Bound ownership for an actor lost outside loaded geometry. The owner
        // remains detached and normal recycling can retire it safely.
        if(elapsed>9f){Cancel(true);LastRecovered=false;return true;}
        return false;
    }

    void Recover(Vector3 place)
    {
        LatePose();
        var world=new Quaternion[bones.Length];
        Vector3 hipWorld=hip.position;
        for(int i=0;i<bones.Length;i++)world[i]=bones[i].rotation;
        ReturnSlot();
        owner.position=place;
        hip.position=hipWorld;
        for(int i=0;i<bones.Length;i++)bones[i].rotation=world[i];
        var pose=new Quaternion[bones.Length];
        for(int i=0;i<bones.Length;i++)pose[i]=bones[i].localRotation;
        pedestrian.BeginPhysicalRecovery(pose,hip.localPosition,hipRest);
        bones=null;hip=null;
    }

    // For a second pickup or a pool reset, stop all simulation before touching
    // any actor Rigidbody or animation state.
    public void Cancel(bool moveToLastHip)
    {
        if(!Active)return;
        Vector3 p=slot.bodies[0].position;
        Vector3 place;
        bool onGround=Ground(out place);
        ReturnSlot();
        if(moveToLastHip&&owner)owner.position=onGround?place:p-Vector3.up*.78f;
        if(hip)hip.localPosition=hipRest;
        if(pedestrian){pedestrian.ResetPhysicalPose();pedestrian.SetSuspended(false);}
        bones=null;hip=null;
    }
    public void CancelForHold()=>Cancel(true);

    void ReturnSlot()
    {
        if(!Active)return;
        for(int i=0;i<LimbCount;i++)
        {
            var b=slot.bodies[i];slot.shapes[i].enabled=false;
            b.linearVelocity=Vector3.zero;b.angularVelocity=Vector3.zero;
            b.collisionDetectionMode=CollisionDetectionMode.Discrete;b.isKinematic=true;b.useGravity=false;
        }
        slot.root.SetActive(false);slot.root.transform.SetParent(null,false);slot.used=false;slot=null;
    }
}
