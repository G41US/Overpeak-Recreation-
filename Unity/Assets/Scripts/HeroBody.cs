using UnityEngine;

// The hero the player sees: a humanoid that walks with its own animation clips and is posed by code in the air.
[DefaultExecutionOrder(100)]
public sealed class HeroBody : MonoBehaviour
{
    const float Hip=.98f;
    // Directions of upper arm, forearm, thigh and shin (left, right) in body space: x right, y to the head, z out of the chest.
    sealed class Pose
    {
        public readonly Vector3[] d;
        public Pose(Vector3 armL,Vector3 armR,Vector3 foreL,Vector3 foreR,Vector3 thighL,Vector3 thighR,Vector3 shinL,Vector3 shinR){d=new[]{armL,armR,foreL,foreR,thighL,thighR,shinL,shinR};}
    }
    static readonly Pose Hover=new Pose(new Vector3(-.34f,-1,.02f),new Vector3(.34f,-1,.02f),new Vector3(-.16f,-1,.24f),new Vector3(.16f,-1,.24f),new Vector3(-.07f,-1,.06f),new Vector3(.09f,-1,.42f),new Vector3(-.03f,-1,-.12f),new Vector3(.04f,-1,-.5f));
    static readonly Pose Cruise=new Pose(new Vector3(-.3f,-1,-.16f),new Vector3(.3f,-1,-.16f),new Vector3(-.16f,-1,-.02f),new Vector3(.16f,-1,-.02f),new Vector3(-.05f,-1,-.03f),new Vector3(.05f,-1,.03f),new Vector3(-.02f,-1,-.1f),new Vector3(.02f,-1,-.16f));
    static readonly Pose Turbo=new Pose(new Vector3(-.26f,-1,-.2f),new Vector3(.2f,1,.22f),new Vector3(-.12f,-1,-.06f),new Vector3(.02f,1,.1f),new Vector3(-.03f,-1,-.06f),new Vector3(.05f,-1,.22f),new Vector3(-.01f,-1,-.06f),new Vector3(.03f,-1,-.42f));
    static readonly Pose Brake=new Pose(new Vector3(-.95f,-.45f,.25f),new Vector3(.95f,-.45f,.25f),new Vector3(-.6f,-.35f,.8f),new Vector3(.6f,-.35f,.8f),new Vector3(-.16f,-1,.5f),new Vector3(.12f,-1,.2f),new Vector3(-.06f,-1,-.6f),new Vector3(.06f,-1,-.4f));
    static readonly Pose Launch=new Pose(new Vector3(-.3f,-1,-.3f),new Vector3(.12f,1,.1f),new Vector3(-.15f,-1,-.1f),new Vector3(.02f,1,.02f),new Vector3(-.03f,-1,-.02f),new Vector3(.05f,-1,.35f),new Vector3(-.01f,-1,-.05f),new Vector3(.03f,-1,-.5f));

    PeakPlayer player; CharacterController controller; Transform body,head; Animator animator; FlowingCape cape;
    readonly Transform[] bones=new Transform[8],tips=new Transform[8];
    readonly Vector3[] limbs=(Vector3[])Hover.d.Clone();
    Vector3 restPosition,direction=Vector3.forward,lastVelocity; Quaternion restRotation;
    float air,cruise,turbo,brake,launch,roll,lastYaw,stride; bool wasFlying=true;

    public static HeroBody Attach(PeakPlayer player)
    {
        var prefab=Resources.Load<GameObject>("RealWorld/Hero0");
        if(!prefab)throw new System.InvalidOperationException("The hero model is missing from this build");
        var hero=new GameObject("Hero body").AddComponent<HeroBody>();
        hero.transform.SetParent(player.transform,false);hero.Build(player,prefab);return hero;
    }
    public static GameObject Person(GameObject prefab,Transform owner,float height)
    {
        var model=Instantiate(prefab,owner,false);model.transform.localPosition=Vector3.zero;model.transform.localRotation=Quaternion.identity;
        foreach(var c in model.GetComponentsInChildren<Collider>(true))c.enabled=false;
        bool any=false;var b=new Bounds();
        foreach(var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var m=r.sharedMesh.bounds;
            for(int i=0;i<8;i++)
            {
                var v=owner.InverseTransformPoint(r.transform.TransformPoint(m.center+Vector3.Scale(m.extents,new Vector3((i&1)*2-1,(i>>1&1)*2-1,(i>>2&1)*2-1))));
                if(any)b.Encapsulate(v);else{b=new Bounds(v,Vector3.zero);any=true;}
            }
        }
        if(!any||b.size.y<.01f)throw new System.InvalidOperationException(prefab.name+" has no body to show");
        float k=height/b.size.y;model.transform.localScale*=k;model.transform.localPosition=-new Vector3(b.center.x,b.min.y,b.center.z)*k;
        return model;
    }

    void Build(PeakPlayer p,GameObject prefab)
    {
        player=p;controller=p.GetComponent<CharacterController>();
        body=Person(prefab,transform,1.9f).transform;restPosition=body.localPosition;restRotation=body.localRotation;
        animator=body.GetComponentInChildren<Animator>();animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        Transform B(HumanBodyBones id)=>animator.GetBoneTransform(id)??throw new System.InvalidOperationException("Hero rig has no "+id);
        var ids=new[]{HumanBodyBones.LeftUpperArm,HumanBodyBones.RightUpperArm,HumanBodyBones.LeftLowerArm,HumanBodyBones.RightLowerArm,HumanBodyBones.LeftUpperLeg,HumanBodyBones.RightUpperLeg,HumanBodyBones.LeftLowerLeg,HumanBodyBones.RightLowerLeg};
        for(int i=0;i<8;i++)bones[i]=B(ids[i]);
        for(int i=0;i<2;i++){tips[i]=bones[i+2];tips[i+4]=bones[i+6];}
        tips[2]=B(HumanBodyBones.LeftHand);tips[3]=B(HumanBodyBones.RightHand);tips[6]=B(HumanBodyBones.LeftFoot);tips[7]=B(HumanBodyBones.RightFoot);
        head=B(HumanBodyBones.Head);
        HeroSuit.Dress(body,animator,player.transform);
        var chest=animator.GetBoneTransform(HumanBodyBones.UpperChest)??animator.GetBoneTransform(HumanBodyBones.Chest)??B(HumanBodyBones.Spine);
        cape=new GameObject("Cape").AddComponent<FlowingCape>();cape.transform.SetParent(transform,false);
        cape.Initialize(chest,bones[0],bones[1],transform,Mathf.Clamp(Vector3.Distance(bones[0].position,bones[1].position),.32f,.57f),HeroSuit.Cape());
        lastYaw=player.Yaw;
    }

    void LateUpdate()
    {
        float dt=Time.deltaTime;if(dt<=0||!body)return;
        Vector3 v=player.Velocity;float speed=player.Speed;bool flying=player.Flying,attacking=Time.time<player.AttackTime;
        float Ease(float from,float to,float rate)=>Mathf.Lerp(from,to,1-Mathf.Exp(-rate*dt));
        if(flying&&!wasFlying)launch=1;wasFlying=flying;
        if(flying&&Vector3.Dot(lastVelocity,lastVelocity)>400&&speed<Mathf.Sqrt(lastVelocity.sqrMagnitude)*.9f&&player.Stick.sqrMagnitude<.01f&&!player.Turbo)brake=1;
        lastVelocity=v;
        launch=Mathf.MoveTowards(launch,0,dt*1.5f);brake=Mathf.MoveTowards(brake,0,dt*1.7f);
        air=Ease(air,flying||!controller.isGrounded&&v.y<-9?1:0,8);
        cruise=Ease(cruise,flying?Mathf.InverseLerp(5,24,speed):0,5);
        turbo=Ease(turbo,flying&&player.Turbo&&speed>20?1:0,6);
        if(speed>3)direction=Vector3.Slerp(direction,v/speed,1-Mathf.Exp(-7*dt)).normalized;
        float turn=Mathf.DeltaAngle(lastYaw,player.Yaw)/dt;lastYaw=player.Yaw;
        roll=Ease(roll,Mathf.Clamp(-turn*.32f-player.Stick.x*22,-55,55)*cruise,4);

        // Ground: the clips walk and run, the body turns to where it is going.
        var heading=Quaternion.Euler(0,player.Yaw,0);
        var flat=new Vector3(v.x,0,v.z);
        var ground=flat.sqrMagnitude>1?Quaternion.LookRotation(flat):heading;
        stride=Ease(stride,flying?0:flat.magnitude,10);
        animator.SetFloat("Speed",stride<.3f?0:stride<3?.7f*stride/3:Mathf.Lerp(.7f,1.5f,(stride-3)/4));
        animator.speed=stride>7?Mathf.Min(1.9f,stride/7):1;
        animator.SetBool("Attacking",attacking&&!flying);animator.SetBool("Hovering",flying);animator.SetBool("Grounded",!flying);

        // Air: upright in a hover, along the flight path at speed, chest down.
        var side=Vector3.Cross(Vector3.up,direction);side=side.sqrMagnitude>.02f?side.normalized:heading*Vector3.right;
        var hover=heading*Quaternion.Euler(Mathf.Clamp(speed,0,12)*1.2f-brake*24,0,-player.Stick.x*6);
        var along=Quaternion.LookRotation(Vector3.Cross(side,direction),direction)*Quaternion.AngleAxis(roll,Vector3.up);
        var pose=Quaternion.Slerp(hover,along,cruise*.93f*(1-brake*.6f));
        var want=Quaternion.Slerp(ground,pose,air);
        transform.rotation=Quaternion.Slerp(transform.rotation,want,1-Mathf.Exp(-14*dt));
        float bob=air*(1-cruise)*Mathf.Sin(Time.time*1.9f)*.07f;
        transform.position=player.transform.position+Vector3.up*(Hip+bob)-transform.rotation*Vector3.up*Hip;
        body.localPosition=restPosition;body.localRotation=restRotation;

        if(air>.02f)
        {
            float sway=Mathf.Sin(Time.time*1.5f)*.05f;
            for(int i=0;i<8;i++)
            {
                var d=Vector3.Lerp(Hover.d[i],Cruise.d[i],cruise);
                d=Vector3.Lerp(d,Turbo.d[i],turbo);d=Vector3.Lerp(d,Brake.d[i],brake*.8f);d=Vector3.Lerp(d,Launch.d[i],launch);
                // A punch in flight drives the right arm forward.
                if(attacking&&(i==1||i==3))d=Vector3.Lerp(d,cruise>.5f?new Vector3(.05f,1,.15f):new Vector3(.05f,.05f,1),.95f);
                d.x+=sway*(i<4?1:.5f)*(1-cruise);
                limbs[i]=Vector3.Lerp(limbs[i],d.normalized,1-Mathf.Exp(-9*dt));
                Aim(bones[i],tips[i],transform.rotation*limbs[i],air);
            }
            // Eyes stay on the flight path although the body lies flat.
            head.rotation=Quaternion.AngleAxis(-62*cruise*air,transform.right)*head.rotation;
        }
        cape.Step(v,flying,cruise,dt);
    }
    static void Aim(Transform bone,Transform tip,Vector3 want,float amount)
    {
        bone.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(tip.position-bone.position,want),amount)*bone.rotation;
    }
}
