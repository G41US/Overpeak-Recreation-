using System;
using System.Collections.Generic;
using UnityEngine;

// The recovered 65-bone hero and his clips. The clips hold no body height, so on the ground his feet are planted here.
[DefaultExecutionOrder(100)]
public sealed class RecoveredFlightHero : MonoBehaviour
{
    const int BoneCount=65, PoseCount=66;
    const float Hip=.98f;
    const string ResourcesRoot="RecoveredFlight/";
    [Serializable] sealed class Model { public Bone[] rig; public Part[] parts; }
    [Serializable] sealed class Bone { public string name; public int parent; public float[] p,r; }
    [Serializable] sealed class Part { public string name; public float[] pos,norm,uv,weights; public int[] bones,tri,cuts; }
    [Serializable] sealed class Track { public string name; public int source,frames; public float duration; public float[] rotations; [NonSerialized] public int gaitFrames; [NonSerialized] public float gaitPeriod; }
    [Serializable] sealed class TrackPack { public Track[] tracks; }

    readonly Dictionary<string,Track> clips=new Dictionary<string,Track>();
    readonly HashSet<string> loops=new HashSet<string>{"idle","walk","run","hover","flight","turn","hardturn","turbo"};
    readonly Transform[] joints=new Transform[BoneCount];
    readonly bool[] upperBody=new bool[BoneCount];
    Transform head;
    Transform carryLeftArm,carryLeftFore,carryLeftHand,carryRightArm,carryRightFore,carryRightHand;
    public float CarryGripError {get;private set;}
    public bool HasCarryHands=>carryLeftArm&&carryLeftFore&&carryLeftHand&&carryRightArm&&carryRightFore&&carryRightHand;
    sealed class Pupil
    {
        public readonly int[] index=new int[3];
        public readonly Vector3[] rest=new Vector3[3];
        public readonly BoneWeight[] skin=new BoneWeight[3];
        public Vector3 barycentric;
    }
    readonly Pupil[] pupils=new Pupil[2];
    Matrix4x4[] pupilBind;
    SkinnedMeshRenderer eyeSkin;
    public bool HasEyeEmitters=>eyeSkin&&pupils[0]!=null&&pupils[1]!=null;
    readonly Quaternion[] displayed=new Quaternion[PoseCount],from=new Quaternion[PoseCount],to=new Quaternion[PoseCount],
        a=new Quaternion[PoseCount],b=new Quaternion[PoseCount],neutral=new Quaternion[PoseCount],additive=new Quaternion[PoseCount];
    readonly List<Mesh> ownedMeshes=new List<Mesh>();
    readonly List<Material> ownedMaterials=new List<Material>();
    readonly Matrix4x4[] capeBones=new Matrix4x4[BoneCount];
    readonly Leg[] legs=new Leg[2];
    PeakPlayer player; CharacterController controller; Transform visual;
    HeroCape cape; Mesh capeMesh; Transform capeOutput;
    string state="hover";
    float clock,blend=1,blendRate=5.6f,turn,lastYaw,airTime,fallSpeed,standing,firm,floor=float.NegativeInfinity,bank,glide;
    Vector3 lastPlace; Vector2 direction;
    bool wasFlying=true,moving,running,ready;
    int stanceSide=-1;Vector3 stanceAnchor;float stanceYaw,gaitPace;
    public int GaitSupportSide=>stanceSide;
    public float GaitFootCorrection {get;private set;}
    public float GaitUncorrectedDrift {get;private set;}
    public float GaitPlantedDrift {get;private set;}
    public float GaitAerialClearance {get;private set;}
    public float GaitPlaybackRate {get;private set;}=1;
    public float GaitRootLean {get;private set;}
    sealed class Leg { public int hip,knee,ankle,toe; public Quaternion ankleRest,toeRest; public Vector3 heel,ball,tip,toeBall; }
    public float Bank => bank;
#if PEAK_AUTOTEST
    public float TestAppliedAerialRoll {get;private set;}
#endif
    public Vector2 DirectionalBlend => direction;
    public float AnimationTime=>clock;
    public float AnimationDuration=>clips.TryGetValue(state,out var c)?(c.gaitPeriod>0?c.gaitPeriod:c.duration):0;
    public float AnimationPhase=>AnimationDuration>0?(loops.Contains(state)?Mathf.Repeat(clock/AnimationDuration,1):Mathf.Clamp01(clock/AnimationDuration)):0;
    public float ClipDuration(string name,float fallback=1)=>clips.TryGetValue(name,out var clip)?clip.duration:fallback;
    public int TrackCount => clips.Count;
    public float Glide => glide;
    public float CapeWakeStrength => cape==null?0:cape.WakeStrength;
#if PEAK_AUTOTEST
    public bool TestBoundedMovingCape()=>cape!=null&&cape.TestBoundedMovingCloth();
#endif

    public string CurrentState=>state;
    public int CurrentClip=>clips.TryGetValue(state,out var clip)?clip.source:0;
    public int RigBoneCount=>joints.Length;
    public bool Ready=>ready;
    public float SoleGap=>Mathf.Min(Lowest(legs[0]),Lowest(legs[1]))-floor; // 0 when he stands on the ground
    static Vector3 V(float[] x,int i)=>new Vector3(x[i],x[i+1],x[i+2]);
    static Quaternion Q(float[] x,int i)=>new Quaternion(x[i],x[i+1],x[i+2],x[i+3]).normalized;
    static T Asset<T>(string path) where T:UnityEngine.Object =>
        Resources.Load<T>(ResourcesRoot+path)??throw new InvalidOperationException("Missing recovered hero asset: "+path+". Run Tools/restore_recovered_hero.py.");

    public static RecoveredFlightHero Attach(PeakPlayer player)
    {
        var h=player.gameObject.AddComponent<RecoveredFlightHero>();
        h.Initialize(player);
        return h;
    }

    void Initialize(PeakPlayer p)
    {
        player=p;controller=p.GetComponent<CharacterController>();
        var data=JsonUtility.FromJson<Model>(Asset<TextAsset>("Hero").text);
        var pack=JsonUtility.FromJson<TrackPack>(Asset<TextAsset>("Tracks").text);
        if(data.rig.Length!=BoneCount||pack.tracks.Length<63)throw new InvalidOperationException("Incomplete original hero rig or tracks");
        foreach(var clip in pack.tracks)
        {
            if(clip.frames<2||clip.duration<=0||clip.rotations.Length!=clip.frames*PoseCount*4)throw new InvalidOperationException("Invalid flight track "+clip.name);
            if(PeakGroundGait.IsGait(clip.name))ConfigureGaitLoop(clip);
            clips.Add(clip.name,clip);
        }
        var root=new GameObject("Recovered OverPeak 0.72 hero");
        visual=root.transform; // Build in identity space so bind matrices match original stored mesh coordinates.
        var bind=new Matrix4x4[BoneCount];
        for(int i=0;i<BoneCount;i++)
        {
            var bone=data.rig[i];var t=joints[i]=new GameObject(bone.name).transform;
            t.SetParent(bone.parent<0?visual:joints[bone.parent],false);
            t.localPosition=V(bone.p,0);t.localRotation=Q(bone.r,0);
            bind[i]=t.worldToLocalMatrix*visual.localToWorldMatrix;
            string n=bone.name.ToLowerInvariant();if(n.EndsWith(":head"))head=t;
            if(n.EndsWith("leftarm"))carryLeftArm=t;else if(n.EndsWith("rightarm"))carryRightArm=t;
            else if(n.EndsWith("leftforearm"))carryLeftFore=t;else if(n.EndsWith("rightforearm"))carryRightFore=t;
            else if(n.EndsWith("lefthand"))carryLeftHand=t;else if(n.EndsWith("righthand"))carryRightHand=t;
            upperBody[i]=n.Contains("spine")||n.Contains("neck")||n.Contains("head")||n.Contains("shoulder")||n.Contains("arm")||n.Contains("hand");
        }
        var suit=Asset<Texture2D>("Suit_Alt");var eyes=Asset<Texture2D>("Eye");int parts=data.parts.Length;
        var names=new string[parts];var allVerts=new Vector3[parts][];var allNormals=new Vector3[parts][];var allUvs=new Vector2[parts][];var allTris=new int[parts][];
        for(int n=0;n<parts;n++)
        {
            var part=data.parts[n];int count=part.pos.Length/3;names[n]=part.name;allTris[n]=part.tri;
            var verts=allVerts[n]=new Vector3[count];var normals=allNormals[n]=new Vector3[count];var uvs=allUvs[n]=new Vector2[count];
            for(int i=0;i<count;i++){verts[i]=V(part.pos,i*3);normals[i]=V(part.norm,i*3);uvs[i]=new Vector2(part.uv[i*2],part.uv[i*2+1]);}
        }
        HeroLook.Prepare(names,allVerts,allNormals,allUvs,allTris,out var colors);
        for(int n=0;n<parts;n++)
        {
            var part=data.parts[n];var weights=new BoneWeight[allVerts[n].Length];
            for(int i=0;i<weights.Length;i++)
            {
                int k=i*4;float sum=part.weights[k]+part.weights[k+1]+part.weights[k+2]+part.weights[k+3];if(sum<.0001f)sum=1;
                weights[i]=new BoneWeight{boneIndex0=part.bones[k],boneIndex1=part.bones[k+1],boneIndex2=part.bones[k+2],boneIndex3=part.bones[k+3],
                    weight0=part.weights[k]/sum,weight1=part.weights[k+1]/sum,weight2=part.weights[k+2]/sum,weight3=part.weights[k+3]/sum};
            }
            bool isCape=part.name=="HeroCape";
            var mesh=new Mesh{name="Recovered "+part.name,vertices=allVerts[n],normals=allNormals[n],uv=allUvs[n],colors=colors[n],subMeshCount=part.cuts.Length};
            ownedMeshes.Add(mesh);var mats=new Material[part.cuts.Length];int offset=0;
            for(int i=0;i<part.cuts.Length;i++)
            {
                mesh.SetTriangles(part.tri,offset,part.cuts[i],i,false);offset+=part.cuts[i];
                ownedMaterials.Add(mats[i]=HeroLook.Make(part.name,i,suit,eyes));
            }
            mesh.RecalculateBounds();mesh.RecalculateTangents();
            if(part.name=="Torso")Soles(allVerts[n],weights,bind);
            if(isCape)
            {
                cape=new HeroCape(allVerts[n],part.tri,weights,bind);capeMesh=mesh;mesh.MarkDynamic();mesh.bounds=new Bounds(Vector3.up,Vector3.one*6);
                capeOutput=new GameObject("Recovered flowing cape").transform;capeOutput.SetParent(player.transform,false);
                capeOutput.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                capeOutput.gameObject.AddComponent<MeshRenderer>().sharedMaterials=mats;continue;
            }
            mesh.bindposes=bind;mesh.boneWeights=weights;
            var child=new GameObject(part.name);child.transform.SetParent(visual,false);
            var skin=child.AddComponent<SkinnedMeshRenderer>();
            skin.bones=joints;skin.rootBone=joints[0];skin.sharedMesh=mesh;skin.sharedMaterials=mats;skin.quality=SkinQuality.Bone4;
            skin.localBounds=new Bounds(Vector3.zero,Vector3.one*5f);skin.updateWhenOffscreen=true;
            if(part.name=="Skin"&&part.cuts.Length>1)
            {
                eyeSkin=skin;pupilBind=bind;
                FindPupils(allVerts[n],allUvs[n],weights,part.tri,part.cuts[0],part.cuts[1]);
            }
        }
        visual.SetParent(player.transform,false);
        if(cape==null||legs[1]==null)throw new InvalidOperationException("Recovered original cape missing");
        if(!HasEyeEmitters)throw new InvalidOperationException("Recovered eye pupil geometry missing");
        ready=true;
        if (!player.GetComponent<FlightEffects>()) player.gameObject.AddComponent<FlightEffects>();
        ResetPose();
        Debug.Log("PeakHero: RECOVERED READY bones="+BoneCount+" tracks="+clips.Count+" original suit and eye textures, original cape mesh");
    }

    public void ResetPose()
    {
        if(!ready)return;
        GetComponent<FlightEffects>()?.ResetEffects();
        state="hover";clock=turn=airTime=fallSpeed=standing=firm=bank=glide=0;direction=Vector2.zero;blend=1;moving=running=false;wasFlying=true;lastYaw=player.Yaw;gaitPace=0;ResetStance();
        Sample("hover",0,displayed);ApplyPose(0);CapeBones();cape.Reset(capeBones);ShowCape();
    }

    void ConfigureGaitLoop(Track c)
    {
        // Sprint 1729 has a duplicated terminal sample in the source. Trim only
        // identical held poses, then interpolate continuously back to frame zero.
        int end=c.frames-1;
        while(end>1){bool held=true;for(int bone=0;bone<PoseCount;bone++)if(Mathf.Abs(Quaternion.Dot(Q(c.rotations,(end*PoseCount+bone)*4),Q(c.rotations,((end-1)*PoseCount+bone)*4)))<.999999f){held=false;break;}if(!held)break;end--;}
        c.gaitFrames=end+1;c.gaitPeriod=c.duration*c.gaitFrames/(c.frames-1);
    }
    void Sample(string name,float time,Quaternion[] dest)
    {
        Track c=clips[name];float k;int i,j,last=c.frames-1;
        if(c.gaitFrames>0){k=Mathf.Repeat(time/c.gaitPeriod,1)*c.gaitFrames;i=Mathf.Min((int)k,c.gaitFrames-1);j=(i+1)%c.gaitFrames;}
        else
        {
            float t=loops.Contains(name)?Mathf.Repeat(time/c.duration,1):Mathf.Clamp01(time/c.duration);
            if(name=="fall"&&time>c.duration)t=.75f+.25f*Mathf.Cos((time-c.duration)*1.6f); // a long fall sways instead of jumping back to its start
            k=t*last;i=(int)k;j=Mathf.Min(last,i+1);
        }
        float f=k-i;
        for(int bone=0;bone<PoseCount;bone++)dest[bone]=Quaternion.Slerp(Q(c.rotations,(i*PoseCount+bone)*4),Q(c.rotations,(j*PoseCount+bone)*4),f);
    }
    void Target(Quaternion[] dest)
    {
        if(state!="flight"){Sample(state,clock,dest);ApplyAdditives(dest);return;}
        // Same original PeakController yaw thresholds (0, .7, 1) and phase synchronization as R6.
        float d=clips["flight"].duration,phase=Mathf.Repeat(clock/d,1);
        string left=turn<=.7f?"flight":"turn",right=turn<=.7f?"turn":"hardturn";
        float w=turn<=.7f?turn/.7f:(turn-.7f)/.3f;
        Sample(left,phase*clips[left].duration,a);Sample(right,phase*clips[right].duration,b);
        for(int i=0;i<PoseCount;i++)dest[i]=Quaternion.Lerp(a[i],b[i],w);
        ApplyAdditives(dest);
    }
    // Recovered cardinal additive poses, applied as deltas relative to the
    // corresponding neutral clip. Runtime original layer weights are unavailable.
    void AddDirection(Quaternion[] dest,string prefix,float x,float y,float weight)
    {
        float sum=Mathf.Abs(x)+Mathf.Abs(y);
        if(sum<.001f||weight<=0)return;
        Sample(prefix+"_center",clips[prefix+"_center"].duration,neutral);
        string h=prefix+(x<0?"_left":"_right"),v=prefix+(y<0?"_down":"_up");
        Sample(h,clips[h].duration,a);
        if(Mathf.Abs(y)>.001f)Sample(v,clips[v].duration,b);else Array.Copy(a,b,PoseCount);
        float w=Mathf.Abs(y)/sum;
        float amount=Mathf.Clamp01(sum)*weight;
        // Leave root trajectory to the flight controller. Apply only skeletal pose deltas.
        for(int i=1;i<BoneCount;i++)
        {
            Quaternion delta=Quaternion.Inverse(neutral[i])*Quaternion.Slerp(a[i],b[i],w);
            dest[i]=dest[i]*Quaternion.Slerp(Quaternion.identity,delta,amount);
        }
    }
    void ApplyAdditives(Quaternion[] dest)
    {
        if(!player.Flying)return;
        string prefix=state=="turbo"?"turbo":state=="flight"?"flight":"hover";
        if(state=="flight"||state=="turbo"||state=="hover")
            AddDirection(dest,prefix,direction.x,direction.y,.65f);
        if(state=="hover")AddDirection(dest,"hoverlean",bank/25f,0,.35f);
        if(state=="flight"||state=="turbo")
        {
            AddDirection(dest,"lean",bank/25f,0,.4f);
            Sample("glide",0,neutral);Sample("glide",Mathf.Repeat(clock,clips["glide"].duration),additive);
            for(int i=1;i<BoneCount;i++)dest[i]=dest[i]*Quaternion.Slerp(Quaternion.identity,Quaternion.Inverse(neutral[i])*additive[i],glide*.38f);
        }
    }
    string Select(float dt)
    {
        float speed=player.Flying?player.Speed:new Vector2(player.Velocity.x,player.Velocity.z).magnitude;
        moving=player.Flying&&player.FlightEngaged&&speed>(moving?2.6f:4.2f);
        float signedDelta=Mathf.DeltaAngle(lastYaw,player.Yaw);
        float delta=Mathf.Abs(signedDelta);
        float smoothing=1-Mathf.Exp(-7*dt);
        // The stick is the camera's; he turns to follow it, so he leans by what is still sideways to him.
        Vector3 push=Quaternion.Euler(0,player.LookYaw-player.Yaw,0)*new Vector3(player.Stick.x,0,player.Stick.y);
        bank=Mathf.Lerp(bank,player.Flying?Mathf.Clamp(-push.x*18-signedDelta/Mathf.Max(dt,.01f)*.09f,-25,25):0,smoothing);
        direction=Vector2.Lerp(direction,player.Flying?Vector2.ClampMagnitude(new Vector2(push.x,moving?Mathf.Clamp(player.Velocity.y/Mathf.Max(speed,1)*2,-1,1):push.z),1):Vector2.zero,smoothing);
        glide=Mathf.Lerp(glide,player.Flying&&player.FlightEngaged&&moving?Mathf.Clamp01((speed-10)/35):0,smoothing);
        lastYaw=player.Yaw;turn=Mathf.Lerp(turn,Mathf.Clamp01(delta/Mathf.Max(.01f,dt*135)),1-Mathf.Exp(-7*dt));
        if(player.Swimming){airTime=0;return speed>1.4f?"flight":"hover";}
        if(!player.Flying)
        {
            if(player.ReactionState=="pushback")return "pushback";
            airTime=controller.isGrounded?0:airTime+dt;
            if(!controller.isGrounded)fallSpeed=Mathf.Max(0,-player.Velocity.y);
            if(airTime>.16f||(wasFlying&&!controller.isGrounded)||(state=="fall"&&!controller.isGrounded))return "fall"; // a kerb is not a fall
            if(state=="fall"&&fallSpeed>4){
                if(fallSpeed>22&&speed>5)return "slideland";
                if(fallSpeed>30&&speed>2)return "crashland";
                return fallSpeed>10?"land":"hardland";
            }
            if(player.AttackTime>Time.time&&!player.PowerPoseActive)return "punch";
            if((state=="slideland"||state=="crashland")&&clock<Mathf.Min(clips[state].duration,1.1f))return state;
            if((state=="land"||state=="hardland")&&clock<(speed>.6f?(state=="land"?.45f:.25f):clips[state].duration-.25f))return state;
            if(state=="sprintstop"&&clock<.55f&&player.Stick.sqrMagnitude<.04f)return state;
            if(state=="run"&&player.Stick.sqrMagnitude<.04f)return "sprintstop";
            if(state=="turninplace"&&clock<.5f&&speed<1)return state;
            if(speed<.8f&&delta/Mathf.Max(.001f,dt)>120)return "turninplace";
            running=speed>(running?3.0f:3.5f);
            return running?"run":speed>.45f?"walk":"idle";
        }
        airTime=0;
        if(player.GroundTakeoffPreparing)return "boost";
        if(!wasFlying)return "boost";
        if(state=="boost"&&clock<Mathf.Max(.95f,PeakAnimationTiming.GroundLaunch))return "boost";
        if(player.ReactionState=="hitfly"||player.ReactionState=="pushback"||player.ReactionState=="losecontrol")return player.ReactionState;
        if(player.UTurnActive)return player.UTurnSign<0?"uturnleft":"uturnright";
        // The original brake clips supply the visual weight of the dedicated
        // air-brake, even when the pilot leaves the existing cruise latch on.
        if(player.AerialBraking){
            if(speed<2.6f)return "hover";
            if(state=="turbo"||state=="heavybrake"||speed>45)return "heavybrake";
            return "brake";
        }
        if(player.FlightEngaged&&!player.FlightLaunchReady)return "takeoff";
        if(player.Turbo&&moving)return "turbo";
        if(!moving)
        {
            if(state=="flight"||state=="turbo"||state=="takeoff")return state=="turbo"?"heavybrake":direction.y<-.3f?"backbrake":"brake";
            if((state=="backbrake"&&clock<.45f)||(state=="brake"&&clock<.25f)||(state=="heavybrake"&&clock<.65f))return state;
            return "hover";
        }
        if(state=="hover"||state=="idle"||state=="fall"||state.EndsWith("land"))return "takeoff";
        if(state=="takeoff"&&clock<.55f)return "takeoff";
        return "flight";
    }
    void LateUpdate()
    {
        if(!ready||Time.deltaTime<=0)return;
        float dt=Mathf.Min(Time.deltaTime,.08f);
        float pace=new Vector2(player.Velocity.x,player.Velocity.z).magnitude; // steps match the ground he covers
        GaitPlaybackRate=PeakGroundGait.Cadence(state,pace);
        float oldClock=clock;clock+=dt*(state=="land"?1.2f:GaitPlaybackRate);
        if(state=="sprintstop"&&oldClock<PeakAnimationTiming.FootSlide&&clock>=PeakAnimationTiming.FootSlide)
            player.EmitAnimationEvent("FootSlide");
        string next=Select(dt);wasFlying=player.Flying;
        if(next!=state)
        {
            Array.Copy(displayed,from,PoseCount);
            bool gaitSwitch=PeakGroundGait.IsGait(state)&&PeakGroundGait.IsGait(next);
            int support=stanceSide>=0?stanceSide:(Lowest(legs[0])<=Lowest(legs[1])?0:1);
            blendRate=next.EndsWith("land")?10:state.EndsWith("land")?3.2f:gaitSwitch?8.5f:5.6f;
            clock=PeakGroundGait.IsGait(next)?PeakGroundGait.ContactStart(next,gaitSwitch?support:0):0;
            state=next;blend=0;if(!gaitSwitch)ResetStance();if(next.EndsWith("land"))player.EmitAnimationEvent("Land");
        }
        Target(to);
        if(player.PowerPoseActive && clips.ContainsKey(player.PowerPose))
        {
            string action=player.PowerPose;float elapsed=Mathf.Max(0,Time.time-player.PowerPoseStarted),duration=Mathf.Max(.1f,player.PowerPoseDuration);
            bool laser=action=="laserstart";
            if(laser&&elapsed>=clips[action].duration){elapsed=Mathf.Repeat(elapsed-clips[action].duration,clips["laserloop"].duration);action="laserloop";}
            else if(!laser)elapsed=Mathf.Clamp01(elapsed/duration)*clips[action].duration;
            Sample(action,elapsed,a);float wAction=Mathf.Clamp01((Time.time-player.PowerPoseStarted)*12);
            if(!laser&&!player.Holding&&action!="chargewindup")wAction*=Mathf.Clamp01((player.PowerPoseStarted+duration-Time.time)*8);
            for(int i=1;i<BoneCount;i++)if(upperBody[i])to[i]=Quaternion.Slerp(to[i],a[i],wAction);
        }
        else if(player.Flying&&player.AttackTime>Time.time)
        {
            float remaining=player.AttackTime-Time.time;
            float weight=Mathf.Clamp01(Mathf.Min((.75f-remaining)*12,remaining*8));
            Sample("punch",Mathf.Max(0,.75f-remaining),a);
            // Preserve the flight root/legs, overlay the recovered punch on the upper body.
            for(int i=1;i<55;i++)to[i]=Quaternion.Lerp(to[i],a[i],weight);
        }
        blend=Mathf.Clamp01(blend+dt*blendRate);float w=blend*blend*(3-2*blend);
        for(int i=0;i<PoseCount;i++)displayed[i]=blend>=1?to[i]:Quaternion.Slerp(from[i],to[i],w);
        ApplyPose(dt);
        UpdateCarry(dt);
        MoveCape(dt);
    }
    void UpdateCarry(float dt)
    {
        CarryGripError=0;
        var actor=player.HeldWorld;if(!actor)return;CarryGripError=float.PositiveInfinity;if(!HasCarryHands)return;
        Vector3 shoulders=(carryLeftArm.position+carryRightArm.position)*.5f;
        if(!PeakCarryRig.Place(player,visual,shoulders,actor,dt))
        {
            player.CarryPlacementResult(false);return;
        }
        player.CarryPlacementResult(true);actor.SetCarryReaction(player.Flying);
        var left=PeakCarryRig.Contact(actor,-1);var right=PeakCarryRig.Contact(actor,1);
        PeakCarryRig.SolveArm(carryLeftArm,carryLeftFore,carryLeftHand,left,-visual.right-visual.up*.45f);
        PeakCarryRig.SolveArm(carryRightArm,carryRightFore,carryRightHand,right,visual.right-visual.up*.45f);
        CarryGripError=Mathf.Max(Vector3.Distance(carryLeftHand.position,left),Vector3.Distance(carryRightHand.position,right));
    }
    // The original Eye texture has its pupil precisely at UV (.5,.5).
    // Locate that point on each actual eye-material triangle; select front surface if
    // UVs overlap. Use the same bind matrices and linear bone weights as the rendered mesh.
    void FindPupils(Vector3[] vertices,Vector2[] uv,BoneWeight[] weights,int[] triangles,int start,int count)
    {
        float[] front={float.NegativeInfinity,float.NegativeInfinity};
        for(int k=start;k<start+count;k+=3)
        {
            int i=triangles[k],j=triangles[k+1],l=triangles[k+2];
            int side=vertices[i].x<0?0:1;
            if((vertices[j].x<0?0:1)!=side||(vertices[l].x<0?0:1)!=side)continue;
            Vector2 a=uv[i],b=uv[j],c=uv[l],p=Vector2.one*.5f;
            float det=(b.y-c.y)*(a.x-c.x)+(c.x-b.x)*(a.y-c.y);
            if(Mathf.Abs(det)<1e-9f)continue;
            float x=((b.y-c.y)*(p.x-c.x)+(c.x-b.x)*(p.y-c.y))/det;
            float y=((c.y-a.y)*(p.x-c.x)+(a.x-c.x)*(p.y-c.y))/det;
            float z=1-x-y;
            if(Mathf.Min(x,Mathf.Min(y,z))<-.00001f)continue;
            float depth=vertices[i].z*x+vertices[j].z*y+vertices[l].z*z;
            if(depth<=front[side])continue;
            front[side]=depth;
            var pupil=pupils[side]=new Pupil{barycentric=new Vector3(x,y,z)};
            pupil.index[0]=i;pupil.index[1]=j;pupil.index[2]=l;
            for(int v=0;v<3;v++){pupil.rest[v]=vertices[pupil.index[v]];pupil.skin[v]=weights[pupil.index[v]];}
        }
    }
    Vector3 SkinPoint(Vector3 v,int bone,float weight)
        =>weight>0?joints[bone].TransformPoint(pupilBind[bone].MultiplyPoint3x4(v))*weight:Vector3.zero;
    Vector3 SkinVertex(Vector3 v,BoneWeight b)
        =>SkinPoint(v,b.boneIndex0,b.weight0)+SkinPoint(v,b.boneIndex1,b.weight1)+SkinPoint(v,b.boneIndex2,b.weight2)+SkinPoint(v,b.boneIndex3,b.weight3);
    Vector3 PupilWorld(Pupil pupil)
        =>SkinVertex(pupil.rest[0],pupil.skin[0])*pupil.barycentric.x+
          SkinVertex(pupil.rest[1],pupil.skin[1])*pupil.barycentric.y+
          SkinVertex(pupil.rest[2],pupil.skin[2])*pupil.barycentric.z;
    public void EyeOrigins(out Vector3 left,out Vector3 right)
    {
        if(HasEyeEmitters){left=PupilWorld(pupils[0]);right=PupilWorld(pupils[1]);}
        else {left=right=Vector3.zero;}
    }
#if PEAK_AUTOTEST
    // Independent check against Unity's baked skin geometry, not the manual skin formula.
    public bool TestRenderedEyeOrigins(out Vector3 left,out Vector3 right)
    {
        left=right=Vector3.zero;if(!HasEyeEmitters)return false;
        var baked=new Mesh();
        try {
            eyeSkin.BakeMesh(baked);var v=baked.vertices;
            Vector3 Sample(Pupil p)=>eyeSkin.transform.TransformPoint(v[p.index[0]]*p.barycentric.x+v[p.index[1]]*p.barycentric.y+v[p.index[2]]*p.barycentric.z);
            left=Sample(pupils[0]);right=Sample(pupils[1]);return true;
        }finally{Destroy(baked);}
    }
#endif
    float Air(Quaternion root)
    {
        Vector3 up=root*Vector3.up;
        return Mathf.Clamp01((Mathf.Asin(Mathf.Clamp(up.z,-1,1))-.15f)/.95f);
    }
    void ApplyPose(float dt)
    {
        for(int i=0;i<BoneCount;i++)joints[i].localRotation=displayed[i];
        var root=displayed[BoneCount];float air=Air(root);
        float pace=new Vector2(player.Velocity.x,player.Velocity.z).magnitude;
        gaitPace=player.Flying?0:Mathf.Lerp(gaitPace,pace,1-Mathf.Exp(-12*dt));
        if(!player.Flying&&(PeakGroundGait.IsGait(state)||state=="idle"&&blend<1))
            root=PeakGroundGait.ModerateLean(root,gaitPace);
        GaitRootLean=PeakGroundGait.ForwardLean(root);
        if(player.Flying&&air>.05f)
            root=Quaternion.Euler(player.Pitch*.75f*air,0,bank*air)*root;
        // A barrel roll is a full visual revolution about the actual flight
        // vector; leave the CharacterController upright and collision-safe.
#if PEAK_AUTOTEST
        TestAppliedAerialRoll=0;
#endif
        if(player.Flying&&Mathf.Abs(player.AerialRoll)>.01f){
            var axis=player.transform.InverseTransformDirection(player.Velocity);
            if(axis.sqrMagnitude<.01f)axis=Vector3.forward;
            var before=root;
            root=Quaternion.AngleAxis(player.AerialRoll,axis.normalized)*root;
#if PEAK_AUTOTEST
            TestAppliedAerialRoll=Quaternion.Angle(before,root);
#endif
        }
        visual.localRotation=root;Vector3 pivot=Vector3.up*Hip;visual.localPosition=pivot-root*pivot;

        // The original boost track has no root-height translation. Plant its
        // contact until the source event actually launches the controller.
        bool down=player.GroundTakeoffPreparing||(!player.Flying&&state!="fall");float ease=1-Mathf.Exp(-(state.EndsWith("land")?40:14)*dt);
        standing=Mathf.Lerp(standing,down?1:0,ease);firm=Mathf.Lerp(firm,down&&(state=="idle"||state.EndsWith("land"))?1:0,ease);
        if(player.Swimming){standing=firm=0;floor=float.NegativeInfinity;ResetStance();return;}
        floor=Physics.Raycast(player.transform.position+Vector3.up*.7f,Vector3.down,out var hit,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)?hit.point.y:float.NegativeInfinity;
        if(float.IsNegativeInfinity(floor)){ResetStance();return;}
        if(firm>.01f)foreach(var leg in legs)Flatten(leg);
        float left=Lowest(legs[0]),right=Lowest(legs[1]),low=Mathf.Min(left,right);
        bool gait=down&&controller.isGrounded&&PeakGroundGait.IsGait(state);
        // Source clip lacks root translation. Permit short aerial crossover when
        // both original soles lift instead of pulling the pelvis down every frame.
        GaitAerialClearance=gait&&state=="run"?PeakGroundGait.AerialClearance(low-player.transform.position.y)*blend:0;
        float shift=floor+GaitAerialClearance-low;
        visual.position+=Vector3.up*(shift>0?shift:shift*standing);
        if(firm>.01f){Reach(legs[0],(left-low)*firm);Reach(legs[1],(right-low)*firm);}
        if(gait&&GaitAerialClearance<.035f&&player.Speed>.7f)GroundStance(left,right);
        else ClearStance();
    }

    void ClearStance(){stanceSide=-1;GaitFootCorrection=GaitUncorrectedDrift=GaitPlantedDrift=0;}
    void ResetStance(){ClearStance();GaitAerialClearance=0;GaitPlaybackRate=1;}
    void GroundStance(float left,float right)
    {
        int side=stanceSide;
        if(side<0)side=left<=right?0:1;
        else if(side==0&&right<left-.045f)side=1;
        else if(side==1&&left<right-.045f)side=0;
        Leg leg=legs[side];Transform ankle=joints[leg.ankle];
        Vector3 ball=ankle.TransformPoint(leg.ball);
        // Reacquire on a touchdown/turn, never drag a planted foot through a
        // direction change or let the visual rig wander from its collider.
        Vector3 error=stanceAnchor-ball;error.y=0;
        if(stanceSide!=side||Mathf.Abs(Mathf.DeltaAngle(stanceYaw,player.Yaw))>28||error.sqrMagnitude>.38f*.38f){
            stanceSide=side;stanceAnchor=ball;stanceYaw=player.Yaw;GaitFootCorrection=GaitUncorrectedDrift=GaitPlantedDrift=0;return;
        }
        Vector3 correction=Vector3.ClampMagnitude(error,.22f)*Mathf.Lerp(.55f,.96f,blend);
        GaitUncorrectedDrift=error.magnitude;GaitFootCorrection=correction.magnitude;
        ReachTarget(leg,ankle.position+correction);
        Vector3 residual=stanceAnchor-ankle.TransformPoint(leg.ball);residual.y=0;GaitPlantedDrift=residual.magnitude;
        // Leg IK keeps ankle orientation but may reach its physical limit.
        // Correct any small sole penetration vertically, preserving the rig.
        float sole=Mathf.Min(Lowest(legs[0]),Lowest(legs[1]));if(sole<floor)visual.position+=Vector3.up*(floor-sole);
    }

#if PEAK_AUTOTEST
    public Vector2 TestGaitArmSwing()
    {
        return new Vector2(player.transform.InverseTransformPoint(joints[10].position).z,player.transform.InverseTransformPoint(joints[34].position).z);
    }
#endif

    // Where the soles touch the ground, in the space of the ankle and toe joints.
    void Soles(Vector3[] verts,BoneWeight[] weights,Matrix4x4[] bind)
    {
        for(int side=0;side<2;side++)
        {
            int hip=side==0?55:60;var l=legs[side]=new Leg{hip=hip,knee=hip+1,ankle=hip+2,toe=hip+3};
            Vector3 heel=Vector3.forward*9,tip=Vector3.back*9,ball=Vector3.zero;float near=9,toeZ=bind[l.toe].inverse.m23;
            for(int i=0;i<verts.Length;i++)
            {
                var w=weights[i];int bone=w.boneIndex0;float most=w.weight0;
                if(w.weight1>most){most=w.weight1;bone=w.boneIndex1;}if(w.weight2>most){most=w.weight2;bone=w.boneIndex2;}if(w.weight3>most)bone=w.boneIndex3;
                var v=verts[i];if(v.y>.03f||(bone!=l.ankle&&bone!=l.toe))continue;
                if(v.z<heel.z)heel=v;if(v.z>tip.z&&bone==l.toe)tip=v;if(Mathf.Abs(v.z-toeZ)<near){near=Mathf.Abs(v.z-toeZ);ball=v;}
            }
            l.heel=bind[l.ankle].MultiplyPoint3x4(heel);l.ball=bind[l.ankle].MultiplyPoint3x4(ball);l.tip=bind[l.toe].MultiplyPoint3x4(tip);l.toeBall=bind[l.toe].MultiplyPoint3x4(ball);
            l.ankleRest=Quaternion.Inverse(joints[l.ankle].rotation);l.toeRest=Quaternion.Inverse(joints[l.toe].rotation);
        }
    }
    float Lowest(Leg l)=>Mathf.Min(Mathf.Min(joints[l.ankle].TransformPoint(l.heel).y,joints[l.ankle].TransformPoint(l.ball).y),Mathf.Min(joints[l.toe].TransformPoint(l.tip).y,joints[l.toe].TransformPoint(l.toeBall).y));
    void Flatten(Leg l)
    {
        // The foot behind him may stand on its toes; the one in front lies flat.
        float behind=player.transform.InverseTransformPoint(joints[0].position).z-player.transform.InverseTransformPoint(joints[l.ankle].position).z;
        Level(joints[l.ankle],l.ankleRest,Mathf.Clamp(behind*130,0,50));Level(joints[l.toe],l.toeRest,0);
    }
    void Level(Transform joint,Quaternion rest,float allowed)
    {
        Vector3 sole=joint.rotation*rest*Vector3.up;float angle=Vector3.Angle(sole,Vector3.up);if(angle<=allowed+.01f)return;
        joint.rotation=Quaternion.AngleAxis((angle-allowed)*firm,Vector3.Cross(sole,Vector3.up).normalized)*joint.rotation;
    }
    // Bends hip and knee so the higher foot comes down to the ground too.
    void Reach(Leg l,float drop)
    {
        if(drop<.005f)return;drop=Mathf.Min(drop,.45f);ReachTarget(l,joints[l.ankle].position+Vector3.down*drop);
    }
    void ReachTarget(Leg l,Vector3 target)
    {
        Transform h=joints[l.hip],k=joints[l.knee],a=joints[l.ankle];Quaternion foot=a.rotation;
        Vector3 upper=h.position-k.position,lower=a.position-k.position;float u=upper.magnitude,d=lower.magnitude;
        float want=Mathf.Min(Vector3.Distance(target,h.position),(u+d)*.995f),bend=Mathf.Acos(Mathf.Clamp((u*u+d*d-want*want)/(2*u*d),-1,1))*Mathf.Rad2Deg;
        Vector3 axis=Vector3.Cross(upper,lower);if(axis.sqrMagnitude<1e-8f)return;
        k.rotation=Quaternion.AngleAxis(bend-Vector3.Angle(upper,lower),axis.normalized)*k.rotation;
        h.rotation=Quaternion.FromToRotation(a.position-h.position,target-h.position)*h.rotation;a.rotation=foot;
    }

    void CapeBones()
    {
        var origin=player.transform.position;
        for(int i=0;i<BoneCount;i++){var m=joints[i].localToWorldMatrix;m.m03-=origin.x;m.m13-=origin.y;m.m23-=origin.z;capeBones[i]=m;}
        lastPlace=origin;capeOutput.SetPositionAndRotation(origin,Quaternion.identity);
    }
    void MoveCape(float dt)
    {
        Vector3 moved=player.transform.position-lastPlace;CapeBones();
        if(moved.sqrMagnitude>15*15)cape.Reset(capeBones);else cape.Step(dt,capeBones,moved,player.Velocity,floor-player.transform.position.y);
        ShowCape();
    }
    void ShowCape(){capeMesh.SetVertices(cape.Positions);capeMesh.SetNormals(cape.Normals);}
    void OnDestroy()
    {
        if(visual)Destroy(visual.gameObject);if(capeOutput)Destroy(capeOutput.gameObject);
        HeroLook.Release();foreach(var m in ownedMeshes)Destroy(m);foreach(var m in ownedMaterials)Destroy(m);
    }
}
