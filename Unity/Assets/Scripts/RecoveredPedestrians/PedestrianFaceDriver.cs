using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using UnityEngine;

// Exact sparse blendshape deltas from the original 0.72 civilian LOD0 meshes.
// LOD1 has no source facial shapes and is deliberately left untouched.
public static class RecoveredPedestrianFaces
{
    [Serializable] sealed class Pack{public string name,sourceFile;public int source,vertices;public Channel[] channels;}
    [Serializable] sealed class Channel{public string name,packed;public int count;public float weight;}
    static readonly string[] required={"AA_VI_04_DD","AA_VI_10_aa","AU_01_InnerBrowRaiser","AU_02_OuterBrowRaiser","AU_09_NoseWrinkler","AU_45_Blink","AU_61_EyesTurnLeft","AU_62_EyesTurnRight","AU_63_EyesUp","AU_64_EyesDown","HB_07_MouthSmile"};
    public const int ShapeCount=11;
    public static int Index(Mesh mesh,int role)
    {
        int i=mesh.GetBlendShapeIndex(required[role]);
        return i<0&&role==9?mesh.GetBlendShapeIndex("AU_63_EyesDown"):i;
    }
    public static bool Install(Mesh mesh,string variant)
    {
        var json=Resources.Load<TextAsset>("PedestrianFaces/"+variant+"Face");if(!json)return false;
        try{
            var p=JsonUtility.FromJson<Pack>(json.text);
            if(p==null||p.name!=variant||p.vertices!=mesh.vertexCount||p.source<=0||p.channels?.Length!=ShapeCount)throw new InvalidDataException("face mesh mismatch");
            var v=new Vector3[p.vertices];var n=new Vector3[p.vertices];var t=new Vector3[p.vertices];var seen=new bool[p.vertices];
            foreach(var frame in p.channels){
                if(frame.weight!=100||frame.count<1||frame.count>p.vertices||string.IsNullOrEmpty(frame.name))throw new InvalidDataException("face frame");
                Array.Clear(v,0,v.Length);Array.Clear(n,0,n.Length);Array.Clear(t,0,t.Length);Array.Clear(seen,0,seen.Length);
                using(var input=new MemoryStream(Convert.FromBase64String(frame.packed)))
                using(var zip=new GZipStream(input,CompressionMode.Decompress))
                using(var r=new BinaryReader(zip)){
                    Vector3 Read()=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    bool Finite(Vector3 q)=>!float.IsNaN(q.sqrMagnitude)&&!float.IsInfinity(q.sqrMagnitude);
                    for(int j=0;j<frame.count;j++){
                        uint id=r.ReadUInt32();if(id>=p.vertices||seen[(int)id])throw new InvalidDataException("face index");
                        int i=(int)id;seen[i]=true;v[i]=Read();n[i]=Read();t[i]=Read();
                        if(!Finite(v[i])||!Finite(n[i])||!Finite(t[i])||v[i].sqrMagnitude>.16f)throw new InvalidDataException("face delta");
                    }
                    if(zip.ReadByte()!=-1)throw new InvalidDataException("face payload size");
                }
                mesh.AddBlendShapeFrame(frame.name,frame.weight,v,n,t);
            }
            if(mesh.blendShapeCount!=ShapeCount)throw new InvalidDataException("face channel count");
            for(int i=0;i<ShapeCount;i++)if(Index(mesh,i)<0)throw new InvalidDataException("face channel name");
            return true;
        }catch(Exception ex){mesh.ClearBlendShapes();Debug.LogWarning("Peak face fallback "+variant+": "+ex.Message);return false;}
    }
#if PEAK_AUTOTEST
    public static bool Verify(Mesh mesh)
    {
        if(!mesh||mesh.blendShapeCount!=ShapeCount)return false;
        var dv=new Vector3[mesh.vertexCount];var dn=new Vector3[mesh.vertexCount];var dt=new Vector3[mesh.vertexCount];
        for(int i=0;i<ShapeCount;i++){
            int k=Index(mesh,i);if(k<0||mesh.GetBlendShapeFrameCount(k)!=1||Mathf.Abs(mesh.GetBlendShapeFrameWeight(k,0)-100)>.01f)return false;
            mesh.GetBlendShapeFrameVertices(k,0,dv,dn,dt);float largest=0;for(int j=0;j<dv.Length;j++)largest=Mathf.Max(largest,dv[j].sqrMagnitude);
            if(largest<1e-10f)return false;
        }
        return true;
    }
#endif
}

// Face poses are nearby-only and render on original mesh blendshape channels.
// A fixed population lease and 14Hz morph updates bound skinning work. Head
// looks are non-accumulating because RecoveredPedestrian resets the base pose
// at full framerate for visible LOD0 rigs before this pass.
[DefaultExecutionOrder(165)]
public sealed class PedestrianFaceDriver : MonoBehaviour
{
    public enum Mood { Neutral, Happy, Afraid, Displeased }
    public const int LeaseLimit=8;
    static readonly List<PedestrianFaceDriver> leases=new List<PedestrianFaceDriver>();
    readonly int[] index=new int[RecoveredPedestrianFaces.ShapeCount];
    readonly float[] weights=new float[RecoveredPedestrianFaces.ShapeCount],desired=new float[RecoveredPedestrianFaces.ShapeCount];
    RecoveredPedestrian owner;SkinnedMeshRenderer skin;Transform head;CityInteractable actor;PeakPlayer hero;
    float nextTick,nextBlink,blinkStart=-10,yaw,pitch,lastUpdate;
    bool valid,live;
    public Mood CurrentMood{get;private set;}
    public bool FaceLive=>live;
    public bool HasOriginalShapes=>valid;
    public static int ActiveCount=>leases.Count;
    public float ActualSmile=>Actual(10);
    public float ActualFear=>Mathf.Max(Actual(2),Actual(3));
    public float ActualBlink=>Actual(5);
    public float ActualEyeTurn=>Mathf.Max(Mathf.Max(Actual(6),Actual(7)),Mathf.Max(Actual(8),Actual(9)));
    public float Actual(int role)=>valid&&skin?skin.GetBlendShapeWeight(index[role]):0;
    public void Begin(RecoveredPedestrian ped,SkinnedMeshRenderer renderer,Transform headBone)
    {
        owner=ped;skin=renderer;head=headBone;
        valid=skin&&skin.sharedMesh&&skin.sharedMesh.blendShapeCount==RecoveredPedestrianFaces.ShapeCount;
        if(valid)for(int i=0;i<index.Length;i++){index[i]=RecoveredPedestrianFaces.Index(skin.sharedMesh,i);valid&=index[i]>=0;}
        nextBlink=Time.time+1.5f+Mathf.Repeat(GetInstanceID()*1.37f,2.3f);
    }
    void Acquire()
    {
        if(live)return;
        // Seven ordinary leases leave one for the user's explicitly selected
        // civilian, even on a dense sidewalk. One hero can have one partner.
        int limit=owner.SocialPoseActive?LeaseLimit:LeaseLimit-1;
        if(leases.Count>=limit)return;
        leases.Add(this);live=true;lastUpdate=Time.time;nextTick=0;
    }
    void ResetFace()
    {
        if(live){leases.Remove(this);live=false;}
        yaw=pitch=0;CurrentMood=Mood.Neutral;nextTick=0;blinkStart=-10;
        if(valid&&skin)for(int i=0;i<index.Length;i++)if(weights[i]>.001f||skin.GetBlendShapeWeight(index[i])>.001f){weights[i]=0;skin.SetBlendShapeWeight(index[i],0);}
    }
    void OnDisable()=>ResetFace();
    void OnDestroy()=>ResetFace();
    void LateUpdate()
    {
        if(!valid||!owner||!skin||!head||Time.deltaTime<=0)return;
        if(!actor)actor=GetComponentInParent<CityInteractable>();
        if(!hero)hero=CityGame.Instance?CityGame.Instance.Player:null;
        if(!actor||!hero||!owner.FacePoseAvailable||actor.Detached||actor.IsHeld||actor.Frozen||actor.IsDamaged||
            (actor.Reserved&&!owner.SocialPoseActive)||!skin.gameObject.activeInHierarchy||!skin.enabled||
            (hero.transform.position-transform.position).sqrMagnitude>12*12){if(live)ResetFace();return;}
        Acquire();if(!live)return;
        Vector3 difference=hero.transform.position+Vector3.up*1.60f-head.position;
        var flat=Vector3.ProjectOnPlane(difference,Vector3.up);float rawYaw=Vector3.SignedAngle(actor.transform.forward,flat,Vector3.up);
        bool sees=flat.sqrMagnitude>.03f&&Mathf.Abs(rawYaw)<75;
        float wantYaw=sees?Mathf.Clamp(rawYaw,-42,42):0;
        float wantPitch=sees?Mathf.Clamp(Mathf.Atan2(difference.y,Mathf.Max(.1f,flat.magnitude))*Mathf.Rad2Deg,-24,24):0;
        yaw=Mathf.Lerp(yaw,wantYaw,1-Mathf.Exp(-Time.deltaTime*9));pitch=Mathf.Lerp(pitch,wantPitch,1-Mathf.Exp(-Time.deltaTime*9));
        // Social pair supplies its own authored head pose; fear/cheers and
        // carry/ragdoll must not be overridden by a look-at.
        bool headLook=!owner.SocialPoseActive&&string.IsNullOrEmpty(owner.CurrentAction)&&Time.time>=actor.FearUntil&&skin.isVisible;
        if(headLook)head.rotation=Quaternion.AngleAxis(yaw*.42f,Vector3.up)*Quaternion.AngleAxis(-pitch*.36f,actor.transform.right)*head.rotation;
        if(Time.time<nextTick)return;
        float dt=Mathf.Clamp(Time.time-lastUpdate,.04f,.24f);lastUpdate=Time.time;nextTick=Time.time+.07f;
        Array.Clear(desired,0,desired.Length);
        string action=owner.CurrentAction;
        CurrentMood=Time.time<actor.FearUntil?Mood.Afraid:owner.SocialPoseActive||action.StartsWith("cheer",StringComparison.Ordinal)?Mood.Happy:
            action.StartsWith("boo",StringComparison.Ordinal)?Mood.Displeased:Mood.Neutral;
        if(CurrentMood==Mood.Happy){desired[10]=owner.SocialPoseActive?57:90;desired[3]=15;desired[1]=action.StartsWith("cheer",StringComparison.Ordinal)?18+12*Mathf.Sin(Time.time*7):4;}
        else if(CurrentMood==Mood.Afraid){desired[2]=85;desired[3]=64;desired[1]=42+10*Mathf.Sin(Time.time*8);}
        else if(CurrentMood==Mood.Displeased){desired[4]=47;desired[0]=15;}
        if(Time.time>=nextBlink){blinkStart=Time.time;nextBlink=Time.time+2.8f+Mathf.Repeat(GetInstanceID()*.31f+Time.time*.6f,2.1f);}
        float b=(Time.time-blinkStart)/.21f;desired[5]=b>=0&&b<1?Mathf.Sin(b*Mathf.PI)*100:0;
        // Eye movement shares the source mesh's two horizontal and two
        // vertical channels; reduce amount by the head's share of the gaze.
        float eyeYaw=yaw*(headLook?.58f:1),eyePitch=pitch*(headLook?.64f:1);
        desired[6]=Mathf.Clamp01(-eyeYaw/36)*78;desired[7]=Mathf.Clamp01(eyeYaw/36)*78;
        desired[8]=Mathf.Clamp01(eyePitch/25)*73;desired[9]=Mathf.Clamp01(-eyePitch/25)*73;
        for(int i=0;i<weights.Length;i++){
            float value=i==5?desired[i]:Mathf.MoveTowards(weights[i],desired[i],dt*310);
            if(Mathf.Abs(value-weights[i])<.05f)continue;weights[i]=value;skin.SetBlendShapeWeight(index[i],value);
        }
    }
#if PEAK_AUTOTEST
    public Vector3 TestFacePoint=>head.position+Vector3.up*.12f;
    public bool TestOriginalGeometry()=>valid&&RecoveredPedestrianFaces.Verify(skin.sharedMesh);
    public float TestSmileDeformation()
    {
        if(!valid||ActualSmile<30)return 0;var on=new Mesh();var off=new Mesh();float old=ActualSmile;
        try{
            skin.BakeMesh(on);skin.SetBlendShapeWeight(index[10],0);skin.BakeMesh(off);
            var a=on.vertices;var b=off.vertices;float max=0;
            for(int i=0;i<a.Length&&i<b.Length;i++)max=Mathf.Max(max,Vector3.Distance(a[i],b[i]));
            return max;
        }finally{skin.SetBlendShapeWeight(index[10],old);Destroy(on);Destroy(off);}
    }
    public bool TestNeutral()=>!live&&Array.TrueForAll(index,i=>Mathf.Abs(skin.GetBlendShapeWeight(i))<.01f);
#endif
}
