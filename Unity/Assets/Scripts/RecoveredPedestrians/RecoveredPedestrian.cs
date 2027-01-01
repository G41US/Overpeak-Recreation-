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
    sealed class Asset { public Model data;public MotionPack motion;public Mesh[] meshes;public Material material;public float height;public Vector3 baseOffset; }
    sealed class Rig { public Transform[] joints; public Dictionary<string,int> names;public Quaternion[] rest;public SkinnedMeshRenderer skin; }
    static readonly Dictionary<string,Asset> cached=new Dictionary<string,Asset>();
    static Index index;
    float phase,speed,fright,motionPhase,motionWeight;bool suspended;Motion idle,walk,run;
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
        phase=UnityEngine.Random.value*6.28f;motionPhase=phase/6.28f;
        if(a.motion!=null)foreach(var track in a.motion.tracks){if(track.name=="idle")idle=track;else if(track.name=="walk")walk=track;else if(track.name=="run")run=track;}
        if(idle!=null&&walk!=null&&run!=null)Debug.Log("PeakPed: sampled original gait source 1782/1834/1829 "+a.data.name);
        Debug.Log("PeakPed: original skinned model "+a.data.name+" bones=25 lods="+rigs.Length);
    }
    float pendingPoseTime;bool forcePose=true,wasVisible;
    public void SetSuspended(bool value){suspended=value;pendingPoseTime=0;if(!value)forcePose=true;}
    public void SetMotion(float metresPerSecond,bool frightened=false){speed=Mathf.Max(0,metresPerSecond);fright=frightened?1:0;}
    public void SetLOD(float distance)
    {
        if(suspended||rigs==null||rigs.Length<2)return;int next=distance>32?1:distance<27?0:visible;
        if(next==visible)return;rigs[visible].skin.gameObject.SetActive(false);visible=next;rigs[visible].skin.gameObject.SetActive(true);forcePose=true;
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
        if(!forcePose&&!(seen&&!wasVisible)&&pendingPoseTime<interval){wasVisible=seen;return;}
        float dt=Mathf.Min(pendingPoseTime,.25f);pendingPoseTime=0;forcePose=false;wasVisible=seen;
        if(OriginalPose(r,dt))return;for(int i=0;i<r.joints.Length;i++)r.joints[i].localRotation=r.rest[i];
        float amount=Mathf.Clamp01(speed/.9f),run=Mathf.InverseLerp(2,5,speed);
        phase+=dt*Mathf.Lerp(7,12,run)*amount;float swing=Mathf.Sin(phase),stride=Mathf.Lerp(25,50,run)*amount;
        Bend(r,"LeftArm",Vector3.forward,70);Bend(r,"RightArm",Vector3.forward,-70);
        Bend(r,"LeftArm",Vector3.right,-swing*stride*.7f);Bend(r,"RightArm",Vector3.right,swing*stride*.7f);
        Bend(r,"LeftForeArm",Vector3.right,-Mathf.Lerp(8,60,run)*amount);Bend(r,"RightForeArm",Vector3.right,-Mathf.Lerp(8,60,run)*amount);
        Bend(r,"LeftUpLeg",Vector3.right,swing*stride);Bend(r,"RightUpLeg",Vector3.right,-swing*stride);
        Bend(r,"LeftLeg",Vector3.right,Mathf.Max(0,-swing)*stride*.9f);Bend(r,"RightLeg",Vector3.right,Mathf.Max(0,swing)*stride*.9f);
        Bend(r,"Spine",Vector3.right,Mathf.Lerp(0,15,run)+fright*5);Bend(r,"Head",Vector3.up,Mathf.Sin(phase*.5f)*3*(1-amount));
    }
}
