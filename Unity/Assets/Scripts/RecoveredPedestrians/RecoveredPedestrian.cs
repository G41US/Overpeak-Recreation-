using System;
using System.Collections.Generic;
using UnityEngine;

// Original 0.72 pedestrian meshes, skin weights, binds and textures.
// Original BasePed gait sampled through matching avatar axes for ten models; procedural fallback for unvalidated rig.
public sealed class RecoveredPedestrian : MonoBehaviour
{
    [Serializable] sealed class Index { public string[] names; }
    [Serializable] sealed class Model { public string name; public Lod[] lods; }
    [Serializable] sealed class Lod { public Bone[] rig; public float[] bind,pos,norm,uv,weights; public int[] bones,tri; }
    [Serializable] sealed class MotionPack { public Motion[] tracks; }
    [Serializable] sealed class Motion { public string name;public int source,frames;public float duration;public float[] rotations; }
    [Serializable] sealed class Bone { public string name; public int parent; public float[] p,q,s; }
    sealed class Asset { public Model data;public MotionPack motion,actions,carry;public Mesh[] meshes;public Material material;public float height;public Vector3 baseOffset; }
    sealed class Rig { public Transform[] joints; public Dictionary<string,int> names;public Quaternion[] rest;public SkinnedMeshRenderer skin; }
    static readonly Dictionary<string,Asset> cached=new Dictionary<string,Asset>();
    static Index index;
    float phase,speed,fright,motionPhase,motionWeight;bool suspended;Motion idle,walk,run;
    readonly Dictionary<string,Motion> actions=new Dictionary<string,Motion>();
    Motion action;float actionTime,actionBlend,actionWeight,nextAmbient,photoFlashUntil;
    bool ambientAction,passenger,carryUpper;static int ambientCount;
    bool socialPose;
    public bool SocialPoseAvailable=>Ready&&!suspended&&!passenger&&!socialPose;
    public bool SocialPoseActive=>socialPose&&!suspended&&isActiveAndEnabled;
    public bool FacePoseAvailable=>Ready&&!suspended&&!passenger&&isActiveAndEnabled;
    public string SocialVariant=>name.StartsWith("Recovered ",StringComparison.Ordinal)?name.Substring(10):"";
    public bool BeginSocialPose(){if(!SocialPoseAvailable)return false;StopAction();SetLOD(0);socialPose=true;SetMotion(0);forcePose=true;return true;}
    public Transform SocialBone(string name)=>socialPose&&rigs!=null&&rigs[0].names.TryGetValue(name,out int i)?rigs[0].joints[i]:null;
    public void EndSocialPose(){socialPose=false;forcePose=true;nextAmbient=Time.time+5;}
    Motion heroCarryClip;bool heroCarried;float heroCarryStarted;
    readonly Quaternion[] heroCarryFrom=new Quaternion[25];
    public bool HeroCarried=>heroCarried;
    public int HeroCarrySource=>heroCarried&&heroCarryClip!=null?heroCarryClip.source:0;
    GameObject heldProp;MeshFilter propFilter;MeshRenderer propRenderer;MaterialPropertyBlock propColor;
    string propName="";int photoEvents;
    public string CurrentAction=>action?.name??"";
    public int CurrentActionSource=>action?.source??0;
    public int ActionCount=>actions.Count;
    public int PhotoEvents=>photoEvents;
    public bool PhotoFlashActive=>Time.time<photoFlashUntil;
    public bool HasHeldProp=>heldProp&&heldProp.activeSelf;
    public bool PassengerPose=>passenger;
    public float MovementScale=>action==null?1:carryUpper?.8f:0;
    const float Photo1=4.208333492f,Photo2=5.958333492f;
    static readonly string[] AmbientChoices={"photo","cheer1","cheer2","cheer3","boo1","boo2","boo3","carry","hold","hold"};
    Rig[] rigs;
    int visible;
    public bool Ready=>rigs!=null&&rigs.Length>0;
    public bool UsingOriginalGait=>idle!=null&&walk!=null&&run!=null;
    public static int VariantCount { get { EnsureIndex();return index?.names?.Length??0; } }
    static void EnsureIndex(){if(index!=null)return;var t=Resources.Load<TextAsset>("RecoveredPedestrians/index");if(t)index=JsonUtility.FromJson<Index>(t.text);}
    static Vector3 V(float[] a,int n)=>new Vector3(a[n],a[n+1],a[n+2]);
    static Asset Get(string name)
    {
        if(cached.TryGetValue(name,out Asset a))return a;
        var json=Resources.Load<TextAsset>("RecoveredPedestrians/"+name);
        var tex=Resources.Load<Texture2D>("RecoveredPedestrians/"+name);
        if(!json||!tex)throw new InvalidOperationException("Missing pedestrian "+name);
        var data=JsonUtility.FromJson<Model>(json.text);
        if(data.lods==null||data.lods.Length==0)throw new InvalidOperationException("Missing rig "+name);
        a=new Asset{data=data,meshes=new Mesh[data.lods.Length],material=new Material(Shader.Find("Standard")){name="Recovered pedestrian "+name,mainTexture=tex,color=Color.white}};
        var motionAsset=Resources.Load<TextAsset>("RecoveredPedestrians/"+name+"Motion");
        if(motionAsset)try{
            var pack=JsonUtility.FromJson<MotionPack>(motionAsset.text);
            if(pack.tracks.Length==3){bool valid=true;foreach(var track in pack.tracks)valid&=track.frames>1&&track.duration>0&&track.rotations.Length==track.frames*25*4;if(valid)a.motion=pack;}
        }catch(Exception ex){Debug.LogWarning("Recovered gait fallback: "+ex.Message);}
        var actionsAsset=Resources.Load<TextAsset>("RecoveredPedestrians/"+name+"Actions");
        if(actionsAsset)try{
            var pack=JsonUtility.FromJson<MotionPack>(actionsAsset.text);
            bool valid=pack.tracks!=null&&pack.tracks.Length==25;
            if(valid)foreach(var track in pack.tracks)valid&=!string.IsNullOrEmpty(track.name)&&track.frames>1&&track.duration>0&&track.rotations?.Length==track.frames*25*4;
            if(valid)a.actions=pack;
        }catch(Exception ex){Debug.LogWarning("NPC action fallback: "+ex.Message);}
        var carryAsset=Resources.Load<TextAsset>("RecoveredPedestrians/"+name+"Carry");
        if(carryAsset)try{
            var pack=JsonUtility.FromJson<MotionPack>(carryAsset.text);
            if(pack.tracks!=null&&pack.tracks.Length==1&&pack.tracks[0].source==1768&&pack.tracks[0].frames>1&&pack.tracks[0].duration>0&&pack.tracks[0].rotations?.Length==pack.tracks[0].frames*25*4)a.carry=pack;
        }catch(Exception ex){Debug.LogWarning("NPC carry fallback: "+ex.Message);}
        a.material.SetFloat("_Glossiness",.15f);
        for(int l=0;l<data.lods.Length;l++)
        {
            var d=data.lods[l];int n=d.pos.Length/3;
            if(d.rig.Length!=25||d.bind.Length!=400)throw new InvalidOperationException("Invalid rig "+name);
            var p=new Vector3[n];var no=new Vector3[n];var uv=new Vector2[n];var w=new BoneWeight[n];var bind=new Matrix4x4[25];
            for(int i=0;i<n;i++){
                p[i]=V(d.pos,i*3);no[i]=V(d.norm,i*3);uv[i]=new Vector2(d.uv[i*2],d.uv[i*2+1]);int k=i*4;
                w[i]=new BoneWeight{boneIndex0=d.bones[k],boneIndex1=d.bones[k+1],boneIndex2=d.bones[k+2],boneIndex3=d.bones[k+3],weight0=d.weights[k],weight1=d.weights[k+1],weight2=d.weights[k+2],weight3=d.weights[k+3]};
            }
            for(int i=0;i<25;i++)for(int row=0;row<4;row++)for(int col=0;col<4;col++)bind[i][row,col]=d.bind[i*16+row*4+col];
            var m=new Mesh{name=name+" LOD"+l,vertices=p,normals=no,uv=uv,boneWeights=w,bindposes=bind,triangles=d.tri};m.RecalculateBounds();m.RecalculateTangents();
            if(l==0)RecoveredPedestrianFaces.Install(m,name);
            a.meshes[l]=m;
            if(l==0){var b=m.bounds;a.height=b.size.y;a.baseOffset=-new Vector3(b.center.x,b.min.y,b.center.z);}
        }
        cached.Add(name,a);return a;
    }
    public static RecoveredPedestrian TryCreate(int variant,Transform owner,float height)
    {
        EnsureIndex();if(index==null||index.names==null||index.names.Length==0)return null;
        // The thug skin is reserved for encounter NPCs; traffic pedestrians use the 11 civilian variants.
        string name=index.names[Mathf.Abs(variant)%index.names.Length];if(name=="Thug_01")name=index.names[0];
        return TryCreateNamed(name,owner,height);
    }
    public static RecoveredPedestrian TryCreateNamed(string name,Transform owner,float height)
    {
        GameObject go=null;
        try{
            var a=Get(name);go=new GameObject("Recovered "+name);go.transform.SetParent(owner,false);
            var actor=go.AddComponent<RecoveredPedestrian>();actor.Build(a,height);return actor;
        }catch(Exception ex){if(go)Destroy(go);Debug.LogWarning("Recovered pedestrian unavailable: "+ex.Message);return null;}
    }
    void Build(Asset a,float height)
    {
        float scale=height/Mathf.Max(a.height,.1f);
        transform.localScale=Vector3.one*scale;transform.localPosition=a.baseOffset*scale;rigs=new Rig[a.data.lods.Length];
        for(int l=0;l<rigs.Length;l++)
        {
            var d=a.data.lods[l];var r=rigs[l]=new Rig{joints=new Transform[d.rig.Length],rest=new Quaternion[d.rig.Length],names=new Dictionary<string,int>()};
            var container=new GameObject("LOD"+l).transform;container.SetParent(transform,false);
            for(int i=0;i<d.rig.Length;i++){
                var b=d.rig[i];var t=r.joints[i]=new GameObject(b.name).transform;t.SetParent(b.parent<0?container:r.joints[b.parent],false);
                t.localPosition=V(b.p,0);t.localRotation=r.rest[i]=new Quaternion(b.q[0],b.q[1],b.q[2],b.q[3]).normalized;t.localScale=V(b.s,0);r.names[b.name]=i;
            }
            var skin=r.skin=container.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh=a.meshes[l];skin.sharedMaterial=a.material;skin.bones=r.joints;skin.rootBone=r.joints[0];skin.localBounds=new Bounds(Vector3.up,Vector3.one*3);skin.updateWhenOffscreen=false;
            container.gameObject.SetActive(l==0);
        }
        if(rigs[0].names.TryGetValue("Head",out int headIndex)&&rigs[0].skin.sharedMesh.blendShapeCount==RecoveredPedestrianFaces.ShapeCount){
            var face=gameObject.AddComponent<PedestrianFaceDriver>();face.Begin(this,rigs[0].skin,rigs[0].joints[headIndex]);
        }
        phase=UnityEngine.Random.value*6.28f;motionPhase=phase/6.28f;
        if(a.motion!=null)foreach(var track in a.motion.tracks){if(track.name=="idle")idle=track;else if(track.name=="walk")walk=track;else if(track.name=="run")run=track;}
        if(a.actions!=null)foreach(var track in a.actions.tracks)actions[track.name]=track;
        if(a.carry!=null)heroCarryClip=a.carry.tracks[0];
        nextAmbient=Time.time+UnityEngine.Random.Range(3f,10f);
        if(actions.Count!=0)Debug.Log("PeakPed: 25 sampled original BasePed action clips "+a.data.name);
        if(idle!=null&&walk!=null&&run!=null)Debug.Log("PeakPed: sampled original gait source 1782/1834/1829 "+a.data.name);
        Debug.Log("PeakPed: original skinned model "+a.data.name+" bones=25 lods="+rigs.Length);
    }
    Quaternion[] physicalFrom;
    Vector3 physicalHipFrom,physicalHipRest;
    float physicalBlend;
    float pendingPoseTime;bool forcePose=true,wasVisible;
    // Dedicated LOD0 for physics: preserve the currently visible rig's exact
    // rotations, then suspend the procedural animator before joints take over.
    public bool BeginPhysicalRagdoll(out Transform[] joints)
    {
        joints=null;if(!Ready||passenger)return false;
        EndPhysicalRecovery();StopAction();
        if(visible!=0)
        {
            var previous=rigs[visible];
            var next=rigs[0];
            foreach(var pair in next.names)if(previous.names.TryGetValue(pair.Key,out int i))
                next.joints[pair.Value].localRotation=previous.joints[i].localRotation;
            previous.skin.gameObject.SetActive(false);visible=0;next.skin.gameObject.SetActive(true);
        }
        suspended=true;pendingPoseTime=0;rigs[0].skin.updateWhenOffscreen=true;joints=rigs[0].joints;return true;
    }
    public void ResetPhysicalPose()
    {
        EndPhysicalRecovery();if(!Ready)return;
        var rig=rigs[0];rig.skin.updateWhenOffscreen=false;for(int i=0;i<rig.joints.Length;i++)rig.joints[i].localRotation=rig.rest[i];
        forcePose=true;
    }
    public void BeginPhysicalRecovery(Quaternion[] pose,Vector3 hipFrom,Vector3 hipRest)
    {
        if(!Ready||pose==null||pose.Length!=rigs[0].joints.Length)return;
        suspended=false;rigs[0].skin.updateWhenOffscreen=false;SetMotion(0);StopAction();forcePose=true;pendingPoseTime=0;
        physicalFrom=pose;physicalHipFrom=hipFrom;physicalHipRest=hipRest;physicalBlend=0;
        // The existing validated original NPC stand track (#1843) is used
        // where present; the unsampled rig blends to its idle instead.
        if(BeginAction("stand",false,false))actionBlend=1;
    }
    void EndPhysicalRecovery()
    {
        if(physicalFrom!=null&&Ready&&rigs[0].names.TryGetValue("Hips",out int i))rigs[0].joints[i].localPosition=physicalHipRest;
        physicalFrom=null;physicalBlend=0;
    }
    void BlendPhysicalRecovery(Rig rig,float dt)
    {
        if(physicalFrom==null)return;
        physicalBlend+=dt/.75f;
        float t=Mathf.SmoothStep(0,1,Mathf.Clamp01(physicalBlend));
        for(int i=0;i<rig.joints.Length;i++)rig.joints[i].localRotation=Quaternion.Slerp(physicalFrom[i],rig.joints[i].localRotation,t);
        if(rig.names.TryGetValue("Hips",out int h))rig.joints[h].localPosition=Vector3.Lerp(physicalHipFrom,physicalHipRest,t);
        if(physicalBlend>=1)EndPhysicalRecovery();
    }
    public void SetSuspended(bool value){EndPhysicalRecovery();suspended=value;pendingPoseTime=0;if(value){socialPose=false;StopAction();}else {if(Ready)rigs[0].skin.updateWhenOffscreen=false;forcePose=true;}}
    void OnDisable(){heroCarried=false;socialPose=false;EndPhysicalRecovery();StopAction();nextAmbient=Time.time+UnityEngine.Random.Range(3f,8f);}
    // Held civilian is posed by the carrier after the hero's own animation,
    // while ordinary ambient updates and the independent ragdoll are suspended.
    public void SetHeroCarried(bool value)
    {
        heroCarried=value;if(!Ready)return;
        if(!value){forcePose=true;return;}
        if(visible!=0){rigs[visible].skin.gameObject.SetActive(false);visible=0;rigs[0].skin.gameObject.SetActive(true);}
        heroCarryStarted=Time.time;
        var r=rigs[0];for(int i=0;i<25;i++)heroCarryFrom[i]=r.joints[i].localRotation;
    }
    public bool TryHeroCarryContact(int sign,out Vector3 point)
    {
        point=Vector3.zero;if(!Ready||!heroCarried)return false;
        var r=rigs[0];
        if(sign>0)
        {
            if(!r.names.TryGetValue("Spine2",out int rib)&&!r.names.TryGetValue("Spine1",out rib))return false;
            point=r.joints[rib].position-transform.forward*.10f;return true;
        }
        if(!r.names.TryGetValue("LeftUpLeg",out int left)||!r.names.TryGetValue("RightUpLeg",out int right)||
           !r.names.TryGetValue("LeftLeg",out int leftKnee)||!r.names.TryGetValue("RightLeg",out int rightKnee))return false;
        point=Vector3.Lerp((r.joints[left].position+r.joints[right].position)*.5f,(r.joints[leftKnee].position+r.joints[rightKnee].position)*.5f,.4f)-transform.forward*.09f;
        return true;
    }
    public void ApplyHeroCarryPose(bool flying)
    {
        if(!Ready||!heroCarried)return;
        var r=rigs[0];float elapsed=Time.time-heroCarryStarted,w=Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/.26f));
        if(heroCarryClip!=null)
        {
            float time=Mathf.Repeat(elapsed/Mathf.Max(.1f,heroCarryClip.duration),1);
            for(int i=0;i<25;i++)r.joints[i].localRotation=Quaternion.Slerp(heroCarryFrom[i],SampleClamped(heroCarryClip,i,time),w);
        }
        else
        {
            // The one anatomically unvalidated original rig uses this bounded
            // curled brace rather than applying incompatible avatar axes.
            for(int i=0;i<25;i++)r.joints[i].localRotation=r.rest[i];
            Bend(r,"LeftArm",Vector3.forward,55);Bend(r,"RightArm",Vector3.forward,-55);
            Bend(r,"LeftForeArm",Vector3.right,-50);Bend(r,"RightForeArm",Vector3.right,-50);
            Bend(r,"LeftUpLeg",Vector3.right,-22);Bend(r,"RightUpLeg",Vector3.right,-22);
            Bend(r,"LeftLeg",Vector3.right,40);Bend(r,"RightLeg",Vector3.right,40);
            for(int i=0;i<25;i++)r.joints[i].localRotation=Quaternion.Slerp(heroCarryFrom[i],r.joints[i].localRotation,w);
        }
    }
    void OnDestroy(){StopAction();}
    // NPC life driver: the lane follower multiplies movement by the result; reserved/flight-held actors cannot socialize.
    public float UpdateAmbient(Vector3 heroPosition,bool blocked,bool frightened,float dt)
    {
        if(suspended||blocked){StopAction();return 1;}
        if(passenger)return 0;
        if(frightened){if(ambientAction)StopAction();return MovementScale;}
        if(action!=null)return MovementScale;
        if(actions.Count==0||Time.time<nextAmbient||(transform.position-heroPosition).sqrMagnitude>30*30)return 1;
        nextAmbient=Time.time+UnityEngine.Random.Range(8f,18f);
        if(ambientCount>=4||UnityEngine.Random.value>.7f)return 1;
        string choice=AmbientChoices[UnityEngine.Random.Range(0,AmbientChoices.Length)];
        if(BeginAction(choice,true,false)){if(choice=="hold")SetProp(UnityEngine.Random.value<.5f?"Apple":"CoffeeCup");}
        return MovementScale;
    }
    public bool TryPlayAction(string name)=>BeginAction(name,false,false);
    public bool TryHoldProp(string name)
    {
        if(RecoveredPedestrianProps.Get(name)==null||!BeginAction(name=="Briefcase"?"carry":"hold",false,false))return false;
        SetProp(name);return true;
    }
    public bool TryStartContact(Vector3 impactDirection,bool hard)
    {
        if(suspended||passenger||(action!=null&&action.name.StartsWith("bump_",StringComparison.Ordinal)&&(!hard||action.name.StartsWith("bump_h_",StringComparison.Ordinal))))return false;
        var d=transform.InverseTransformDirection(impactDirection);
        string side=Mathf.Abs(d.x)>Mathf.Abs(d.z)?(d.x>0?"left":"right"):(d.z>0?"back":"front");
        return BeginAction("bump_"+(hard?"h_":"s_")+side,false,false);
    }
    public bool SetPassengerPose(string pose)
    {
        if(string.IsNullOrEmpty(pose)){StopAction();return true;}
        if(pose!="jetski"&&pose!="speedboat"&&pose!="sportboat")return false;
        return BeginAction(pose,false,true);
    }
    public void StopAction()
    {
        if(ambientAction){ambientCount=Mathf.Max(0,ambientCount-1);ambientAction=false;}
        action=null;passenger=carryUpper=false;actionTime=0;actionWeight=0;actionBlend=0;photoFlashUntil=0;
        SetProp("");
    }
    bool BeginAction(string name,bool ambient,bool seat)
    {
        if(suspended||!actions.TryGetValue(name,out var track))return false;
        StopAction();action=track;passenger=seat;ambientAction=ambient;if(ambient)ambientCount++;
        carryUpper=name=="carry"||name=="hold";actionTime=0;actionWeight=0;actionBlend=0;forcePose=true;
        if(name=="photo"){SetProp("Phone");photoEvents=0;}
        else if(name=="carry")SetProp("Briefcase");
        else if(name=="hold")SetProp("CoffeeCup");
        return true;
    }
    void SetProp(string name)
    {
        propName=name;
        if(string.IsNullOrEmpty(name)){if(heldProp)heldProp.SetActive(false);return;}
        var data=RecoveredPedestrianProps.Get(name);if(data==null)return;
        if(!heldProp){heldProp=new GameObject("NPC held prop");propFilter=heldProp.AddComponent<MeshFilter>();propRenderer=heldProp.AddComponent<MeshRenderer>();propColor=new MaterialPropertyBlock();}
        propFilter.sharedMesh=data.mesh;propRenderer.sharedMaterial=data.material;if(propColor!=null){propColor.Clear();propRenderer.SetPropertyBlock(propColor);}AttachProp();
    }
    void AttachProp()
    {
        if(!heldProp||rigs==null)return;var data=RecoveredPedestrianProps.Get(propName);
        var rig=rigs[visible];
        if(data==null||!rig.names.TryGetValue("RightHand",out int hand)){heldProp.SetActive(false);return;}
        heldProp.transform.SetParent(rig.joints[hand],false);heldProp.transform.localPosition=data.position;heldProp.transform.localRotation=data.rotation;heldProp.transform.localScale=data.scale;
        heldProp.SetActive(visible==0);
    }
    void UpdateActionClock(float dt)
    {
        if(action==null)return;
        actionBlend=Mathf.MoveTowards(actionBlend,1,dt*6);
        if(passenger){actionTime=0;return;}
        float previous=actionTime;actionTime+=dt;
        if(action.name=="photo")
        {
            if(previous<Photo1&&actionTime>=Photo1){photoEvents++;photoFlashUntil=Time.time+.18f;}
            if(previous<Photo2&&actionTime>=Photo2){photoEvents++;photoFlashUntil=Time.time+.18f;}
            if(propRenderer&&propRenderer.gameObject.activeSelf){propColor.SetColor("_EmissionColor",PhotoFlashActive?Color.white*2:Color.black);propRenderer.SetPropertyBlock(propColor);}
        }
        float duration=carryUpper?UnityEngine.Mathf.Max(4f,action.duration):action.duration;
        if(actionTime>=duration){if(action.name=="fall"&&actions.TryGetValue("stand",out var stand)){action=stand;actionTime=0;return;}StopAction();nextAmbient=Time.time+UnityEngine.Random.Range(6f,14f);}
    }
    void ApplyAction(Rig r)
    {
        if(action==null)return;
        float t=passenger||carryUpper?0:Mathf.Clamp01(actionTime/Mathf.Max(.01f,action.duration));
        actionWeight=passenger?1:actionBlend*Mathf.Clamp01((Mathf.Max(carryUpper?4f:0,action.duration)-actionTime)*6);
        for(int i=0;i<r.joints.Length;i++){
            if(carryUpper)
            {
                string n=r.joints[i].name;if(!(n.StartsWith("Spine")||n=="Neck"||n=="Head"||n.Contains("Shoulder")||n.Contains("Arm")||n.Contains("Hand")))continue;
            }
            r.joints[i].localRotation=Quaternion.Slerp(r.joints[i].localRotation,SampleClamped(action,i,t),actionWeight);
        }
    }
    public void SetMotion(float metresPerSecond,bool frightened=false){speed=Mathf.Max(0,metresPerSecond);fright=frightened?1:0;}
    public void SetLOD(float distance)
    {
        if(suspended||socialPose||physicalFrom!=null||rigs==null||rigs.Length<2)return;int next=distance>32?1:distance<27?0:visible;
        if(next==visible)return;rigs[visible].skin.gameObject.SetActive(false);visible=next;rigs[visible].skin.gameObject.SetActive(true);forcePose=true;AttachProp();
    }
    void Bend(Rig r,string name,Vector3 axis,float angle)
    {
        if(!r.names.TryGetValue(name,out int i))return;var b=r.joints[i];b.localRotation=Quaternion.AngleAxis(angle,b.parent.InverseTransformDirection(transform.TransformDirection(axis)))*b.localRotation;
    }
    Quaternion Sample(Motion m,int bone,float t)
    {
        float f=Mathf.Repeat(t,1)*(m.frames-1);int i=(int)f,j=Mathf.Min(i+1,m.frames-1);
        int a=(i*25+bone)*4,b=(j*25+bone)*4;var q=m.rotations;
        return Quaternion.Slerp(new Quaternion(q[a],q[a+1],q[a+2],q[a+3]).normalized,new Quaternion(q[b],q[b+1],q[b+2],q[b+3]).normalized,f-i);
    }
    Quaternion SampleClamped(Motion m,int bone,float t)
    {
        float f=Mathf.Clamp01(t)*(m.frames-1);int i=(int)f,j=Mathf.Min(i+1,m.frames-1);
        int a=(i*25+bone)*4,b=(j*25+bone)*4;var q=m.rotations;
        return Quaternion.Slerp(new Quaternion(q[a],q[a+1],q[a+2],q[a+3]).normalized,new Quaternion(q[b],q[b+1],q[b+2],q[b+3]).normalized,f-i);
    }
    bool OriginalPose(Rig r,float dt)
    {
        if(idle==null||walk==null||run==null)return false;
        float moving=Mathf.Clamp01(speed/.85f),running=Mathf.InverseLerp(2f,4f,speed);
        motionWeight=Mathf.MoveTowards(motionWeight,moving,dt*5);
        float period=Mathf.Lerp(idle.duration,Mathf.Lerp(walk.duration,run.duration,running),motionWeight);
        motionPhase=Mathf.Repeat(motionPhase+dt/Mathf.Max(.1f,period)*Mathf.Lerp(1,Mathf.Clamp(speed/1.4f,.65f,1.4f),motionWeight),1);
        // Avoid sampling clips whose blend weight is effectively zero.
        for(int i=0;i<r.joints.Length;i++)
        {
            if(motionWeight<=.001f){r.joints[i].localRotation=Sample(idle,i,motionPhase);continue;}
            var gait=running<=.001f?Sample(walk,i,motionPhase):running>=.999f?Sample(run,i,motionPhase):
                Quaternion.Slerp(Sample(walk,i,motionPhase),Sample(run,i,motionPhase),running);
            r.joints[i].localRotation=motionWeight>=.999f?gait:Quaternion.Slerp(Sample(idle,i,motionPhase),gait,motionWeight);
        }
        return true;
    }
    void LateUpdate()
    {
        if(!Ready||suspended||Time.deltaTime<=0)return;
        var r=rigs[visible];bool seen=r.skin.isVisible;
        // Full-rate near-camera skinning. Distant silhouettes 15 Hz, offscreen poses 8 Hz.
        // Accumulated scaled time preserves gait phase; newly visible/LOD-swapped rig poses immediately.
        pendingPoseTime+=Time.deltaTime;
        float interval=!seen?.125f:visible>0?1f/15f:0;
        if(!socialPose&&!forcePose&&!(seen&&!wasVisible)&&pendingPoseTime<interval){wasVisible=seen;return;}
        float dt=Mathf.Min(pendingPoseTime,.25f);pendingPoseTime=0;forcePose=false;wasVisible=seen;
        UpdateActionClock(dt);if(OriginalPose(r,dt)){ApplyAction(r);BlendPhysicalRecovery(r,dt);return;}for(int i=0;i<r.joints.Length;i++)r.joints[i].localRotation=r.rest[i];
        float amount=Mathf.Clamp01(speed/.9f),run=Mathf.InverseLerp(2,5,speed);
        phase+=dt*Mathf.Lerp(7,12,run)*amount;float swing=Mathf.Sin(phase),stride=Mathf.Lerp(25,50,run)*amount;
        Bend(r,"LeftArm",Vector3.forward,70);Bend(r,"RightArm",Vector3.forward,-70);
        Bend(r,"LeftArm",Vector3.right,-swing*stride*.7f);Bend(r,"RightArm",Vector3.right,swing*stride*.7f);
        Bend(r,"LeftForeArm",Vector3.right,-Mathf.Lerp(8,60,run)*amount);Bend(r,"RightForeArm",Vector3.right,-Mathf.Lerp(8,60,run)*amount);
        Bend(r,"LeftUpLeg",Vector3.right,swing*stride);Bend(r,"RightUpLeg",Vector3.right,-swing*stride);
        Bend(r,"LeftLeg",Vector3.right,Mathf.Max(0,-swing)*stride*.9f);Bend(r,"RightLeg",Vector3.right,Mathf.Max(0,swing)*stride*.9f);
        Bend(r,"Spine",Vector3.right,Mathf.Lerp(0,15,run)+fright*5);Bend(r,"Head",Vector3.up,Mathf.Sin(phase*.5f)*3*(1-amount));ApplyAction(r);BlendPhysicalRecovery(r,dt);
    }
}
