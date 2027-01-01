using System;
using System.Collections.Generic;
using UnityEngine;

// Reproduces the R6 browser pose data on the original 65-bone mesh in Claude's New York scene.
// All flight rotations come from the reconstructed 0.72 clips, not a new hand-posed stick figure.
[DefaultExecutionOrder(100)]
public sealed class RecoveredFlightHero : MonoBehaviour
{
    const int BoneCount=65, PoseCount=66;
    const float Hip=.98f;
    const string ResourcesRoot="RecoveredFlight/";
    [Serializable] sealed class Model { public Bone[] rig; public Part[] parts; }
    [Serializable] sealed class Bone { public string name; public int parent; public float[] p,r; }
    [Serializable] sealed class Part { public string name; public float[] pos,norm,uv,weights; public int[] bones,tri,cuts; }
    [Serializable] sealed class Track { public string name; public int source,frames; public float duration; public float[] rotations; }
    [Serializable] sealed class TrackPack { public Track[] tracks; }

    readonly Dictionary<string,Track> clips=new Dictionary<string,Track>();
    readonly HashSet<string> loops=new HashSet<string>{"idle","walk","run","hover","flight","turn","hardturn","turbo","fall"};
    readonly Transform[] joints=new Transform[BoneCount];
    readonly bool[] upperBody=new bool[BoneCount];
    Transform head;
    readonly Quaternion[] displayed=new Quaternion[PoseCount],from=new Quaternion[PoseCount],to=new Quaternion[PoseCount],
        a=new Quaternion[PoseCount],b=new Quaternion[PoseCount],neutral=new Quaternion[PoseCount],additive=new Quaternion[PoseCount];
    readonly List<Mesh> ownedMeshes=new List<Mesh>();
    readonly List<Material> ownedMaterials=new List<Material>();
    readonly List<Vector3> capeVertices=new List<Vector3>();
    PeakPlayer player; CharacterController controller; Transform visual; SkinnedMeshRenderer capeSkin;
    Mesh capeMesh; Transform capeOutput;
    Vector3[] capeRest;
    string state="hover";
    float clock,blend=1,turn,lastYaw,capePhase,bank;
    Vector2 direction;
    float glide;
    public float Bank => bank;
    public Vector2 DirectionalBlend => direction;
    public int TrackCount => clips.Count;
    public float Glide => glide;
    bool wasFlying=true,moving,ready;
    float fallSpeed;

    public string CurrentState=>state;
    public int CurrentClip=>clips.TryGetValue(state,out var clip)?clip.source:0;
    public int RigBoneCount=>joints.Length;
    public bool Ready=>ready;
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
        if(data.rig.Length!=BoneCount||pack.tracks.Length<48)throw new InvalidOperationException("Incomplete original hero rig or tracks");
        foreach(var clip in pack.tracks)
        {
            if(clip.frames<2||clip.duration<=0||clip.rotations.Length!=clip.frames*PoseCount*4)throw new InvalidOperationException("Invalid flight track "+clip.name);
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
            upperBody[i]=n.Contains("spine")||n.Contains("neck")||n.Contains("head")||n.Contains("shoulder")||n.Contains("arm")||n.Contains("hand");
        }
        var standard=Shader.Find("Standard")??throw new InvalidOperationException("Standard shader missing");
        var capeShader=Shader.Find("Peak/RecoveredCape")??throw new InvalidOperationException("Recovered cape shader missing");
        var suit=Asset<Texture2D>("Suit_Alt");var eyes=Asset<Texture2D>("Eye");
        foreach(var part in data.parts)
        {
            int count=part.pos.Length/3;
            var verts=new Vector3[count];var normals=new Vector3[count];var uvs=new Vector2[count];var weights=new BoneWeight[count];
            for(int i=0;i<count;i++)
            {
                verts[i]=V(part.pos,i*3);normals[i]=V(part.norm,i*3);uvs[i]=new Vector2(part.uv[i*2],part.uv[i*2+1]);int k=i*4;
                float sum=part.weights[k]+part.weights[k+1]+part.weights[k+2]+part.weights[k+3];if(sum<.0001f)sum=1;
                weights[i]=new BoneWeight{boneIndex0=part.bones[k],boneIndex1=part.bones[k+1],boneIndex2=part.bones[k+2],boneIndex3=part.bones[k+3],
                    weight0=part.weights[k]/sum,weight1=part.weights[k+1]/sum,weight2=part.weights[k+2]/sum,weight3=part.weights[k+3]/sum};
            }
            var mesh=new Mesh{name="Recovered "+part.name,vertices=verts,normals=normals,uv=uvs,bindposes=bind,boneWeights=weights,subMeshCount=part.cuts.Length};
            ownedMeshes.Add(mesh);var mats=new Material[part.cuts.Length];int offset=0;
            for(int i=0;i<part.cuts.Length;i++)
            {
                mesh.SetTriangles(part.tri,offset,part.cuts[i],i,false);offset+=part.cuts[i];
                var m=mats[i]=new Material(part.name=="HeroCape"?capeShader:standard){name="Recovered "+part.name+i};
                ownedMaterials.Add(m);
                if(part.name=="Torso"){m.mainTexture=suit;m.color=Color.white;}
                else if(part.name=="Skin"){m.color=i==0?new Color(.73f,.45f,.33f):Color.white;if(i==1)m.mainTexture=eyes;}
                else if(part.name=="Hair")m.color=new Color(.12f,.08f,.06f);
                else if(part.name=="HeroCape"){m.color=new Color(.008f,.009f,.012f);m.SetColor("_LiningColor",new Color(.43f,.026f,.038f));}
                if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",.24f);
            }
            mesh.RecalculateBounds();mesh.RecalculateTangents();
            var child=new GameObject(part.name);child.transform.SetParent(visual,false);
            var skin=child.AddComponent<SkinnedMeshRenderer>();
            skin.bones=joints;skin.rootBone=joints[0];skin.sharedMesh=mesh;skin.sharedMaterials=mats;
            skin.localBounds=new Bounds(Vector3.zero,Vector3.one*5f);skin.updateWhenOffscreen=true;
            if(part.name=="HeroCape")
            {
                capeSkin=skin;capeRest=verts;skin.forceRenderingOff=true;
                capeMesh=new Mesh{name="Recovered cape animated"};capeMesh.MarkDynamic();ownedMeshes.Add(capeMesh);
                capeOutput=new GameObject("Recovered flowing cape").transform;capeOutput.SetParent(player.transform,false);
                capeOutput.gameObject.AddComponent<MeshFilter>().sharedMesh=capeMesh;
                capeOutput.gameObject.AddComponent<MeshRenderer>().sharedMaterials=mats;
            }
        }
        visual.SetParent(player.transform,false);
        if(capeSkin==null)throw new InvalidOperationException("Recovered original cape missing");
        ready=true;
        if (!player.GetComponent<FlightEffects>()) player.gameObject.AddComponent<FlightEffects>();
        ResetPose();
        Debug.Log("PeakHero: RECOVERED READY bones="+BoneCount+" tracks="+clips.Count+" original suit and eye textures, original cape mesh");
    }

    public void ResetPose()
    {
        if(!ready)return;
        GetComponent<FlightEffects>()?.ResetEffects();fallSpeed=0;
        state="hover";clock=turn=capePhase=bank=glide=0;direction=Vector2.zero;blend=1;moving=false;wasFlying=true;lastYaw=player.Yaw;
        Sample("hover",0,displayed);ApplyPose();UpdateCape(0);
    }

    // R6's interpolated quaternion sample, with a normalized shortest-path lerp.
    void Sample(string name,float time,Quaternion[] dest)
    {
        Track c=clips[name];
        float t=loops.Contains(name)?Mathf.Repeat(time/c.duration,1):Mathf.Clamp01(time/c.duration);
        float k=t*(c.frames-1);int i=(int)k,j=Mathf.Min(c.frames-1,i+1);float f=k-i;
        for(int bone=0;bone<PoseCount;bone++)
        {
            int index=(i*PoseCount+bone)*4,other=(j*PoseCount+bone)*4;
            dest[bone]=Quaternion.Lerp(Q(c.rotations,index),Q(c.rotations,other),f);
        }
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
        moving=speed>(moving?2.6f:4.2f);
        float signedDelta=Mathf.DeltaAngle(lastYaw,player.Yaw);
        float delta=Mathf.Abs(signedDelta);
        float smoothing=1-Mathf.Exp(-7*dt);
        bank=Mathf.Lerp(bank,player.Flying?Mathf.Clamp(-player.Stick.x*18-signedDelta/Mathf.Max(dt,.01f)*.09f,-25,25):0,smoothing);
        direction=Vector2.Lerp(direction,player.Flying?Vector2.ClampMagnitude(new Vector2(player.Stick.x,moving?Mathf.Clamp(player.Velocity.y/Mathf.Max(speed,1)*2,-1,1):player.Stick.y),1):Vector2.zero,smoothing);
        glide=Mathf.Lerp(glide,player.Flying&&moving?Mathf.Clamp01((speed-10)/35):0,smoothing);
        lastYaw=player.Yaw;turn=Mathf.Lerp(turn,Mathf.Clamp01(delta/Mathf.Max(.01f,dt*135)),1-Mathf.Exp(-7*dt));
        if(!player.Flying)
        {
            if(wasFlying){fallSpeed=Mathf.Max(0,-player.Velocity.y);return "fall";}
            if(!controller.isGrounded){fallSpeed=Mathf.Max(fallSpeed,-player.Velocity.y);return "fall";}
            if(state=="fall"){string landing=fallSpeed>20?"hardland":"land";fallSpeed=0;return landing;}
            if(player.AttackTime>Time.time&&!player.PowerPoseActive)return "punch";
            if((state=="land"||state=="hardland")&&clock<.7f)return state;
            return speed>3.8f?"run":speed>.45f?"walk":"idle";
        }
        if(!wasFlying)return "boost";
        if(state=="boost"&&clock<.65f)return "boost";
        if(player.Turbo&&moving)return "turbo";
        if(!moving)
        {
            if(state=="flight"||state=="turbo"||state=="takeoff")return state=="turbo"?"heavybrake":direction.y<-.3f?"backbrake":"brake";
            if((state=="backbrake"&&clock<.45f)||(state=="brake"&&clock<.25f)||(state=="heavybrake"&&clock<.65f))return state;
            return "hover";
        }
        if(state=="hover"||state=="idle"||state=="fall"||state=="land"||state=="hardland")return "takeoff";
        if(state=="takeoff"&&clock<.55f)return "takeoff";
        return "flight";
    }
    void LateUpdate()
    {
        if(!ready||Time.deltaTime<=0)return;
        float dt=Mathf.Min(Time.deltaTime,.08f);clock+=dt;
        string next=Select(dt);wasFlying=player.Flying;
        if(next!=state)
        {
            Array.Copy(displayed,from,PoseCount);state=next;clock=0;blend=0;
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
        blend=Mathf.Clamp01(blend+dt*5.6f);float w=blend*blend*(3-2*blend);
        for(int i=0;i<PoseCount;i++)displayed[i]=blend>=1?to[i]:Quaternion.Lerp(from[i],to[i],w);
        ApplyPose();UpdateCape(dt);
    }
    public void EyeOrigins(out Vector3 left,out Vector3 right)
    {
        var at=head?head.position+head.up*.115f+player.transform.forward*.08f:player.transform.position+Vector3.up*1.65f;
        left=at-player.transform.right*.065f;right=at+player.transform.right*.065f;
    }
    float Air(Quaternion root)
    {
        Vector3 up=root*Vector3.up;
        return Mathf.Clamp01((Mathf.Asin(Mathf.Clamp(up.z,-1,1))-.15f)/.95f);
    }
    void ApplyPose()
    {
        for(int i=0;i<BoneCount;i++)joints[i].localRotation=displayed[i];
        var root=displayed[BoneCount];float air=Air(root);
        if(player.Flying&&air>.05f)
            root=Quaternion.Euler(player.Pitch*.75f*air,0,bank*air)*root;
        visual.localRotation=root;Vector3 pivot=Vector3.up*Hip;visual.localPosition=pivot-root*pivot;
    }
    void UpdateCape(float dt)
    {
        // Same original cape geometry and trailing deformation as the R5/R6 browser, in player-local space.
        // Bake only the small cape (1,639 vertices); other skinned parts remain GPU-skinned.
        capeSkin.BakeMesh(capeMesh);capeMesh.GetVertices(capeVertices);
        if(capeVertices.Count!=capeRest.Length)return;
        var toPlayer=player.transform.worldToLocalMatrix*capeSkin.transform.localToWorldMatrix;
        Vector3 anchor=Vector3.zero;int count=0;
        for(int i=0;i<capeVertices.Count;i++)
        {
            var v=toPlayer.MultiplyPoint3x4(capeVertices[i]);capeVertices[i]=v;
            if(capeRest[i].y>1.53f){anchor+=v;count++;}
        }
        if(count==0)return;anchor/=count;
        capePhase+=dt*(player.Turbo?15:8);
        float air=Air(displayed[BoneCount]);
        for(int i=0;i<capeVertices.Count;i++)
        {
            var p=capeRest[i];float k=Mathf.Clamp01((1.55f-p.y)/1.05f),u=Mathf.Clamp01((k-.03f)/.2f);
            u=u*u*(3-2*u)*(.55f+.45f*air);
            var wave=new Vector3(Mathf.Sin(capePhase+k*7),Mathf.Sin(capePhase+k*8),Mathf.Sin(capePhase+k*6));
            var target=anchor+new Vector3(p.x*(.93f+.12f*k)+wave.x*.19f*k,-(1-air)*1.13f*k+wave.y*.18f*k,-(.48f+.95f*air)*k+wave.z*.22f*k);
            capeVertices[i]=Vector3.Lerp(capeVertices[i]+new Vector3(wave.x*.07f,wave.y*.08f,wave.y*.11f)*k,target,u);
        }
        capeMesh.SetVertices(capeVertices);capeMesh.RecalculateNormals();capeMesh.RecalculateBounds();
    }
    void OnDestroy()
    {
        if(visual)Destroy(visual.gameObject);if(capeOutput)Destroy(capeOutput.gameObject);
        foreach(var m in ownedMeshes)Destroy(m);foreach(var m in ownedMaterials)Destroy(m);
    }
}
