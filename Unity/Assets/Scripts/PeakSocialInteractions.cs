using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

// Paired nonviolent interaction: original 0.72 Dap_A/B, HiFi_A/B and
// Hug_A/B upper-body samples, retargeted against the original avatar axes.
// Root movement, contact IK and input policy are original project code.
// No actor teleports: the player walks a short bounded alignment approach.
[DefaultExecutionOrder(205)]
public sealed class PeakSocialInteractions : MonoBehaviour
{
    public enum Gesture { None, Handshake, HighFive, Hug }
    [Serializable] sealed class Pack {public string name;public string[] bones;public Track[] tracks;}
    [Serializable] sealed class Track
    {
        public string name,packed;public int source,frames;public float duration;
        [NonSerialized] public Quaternion[] rotations;
    }
    static readonly Dictionary<string,Pack> packs=new Dictionary<string,Pack>();
    static readonly HashSet<string> unavailable=new HashSet<string>();
    readonly Collider[] hits=new Collider[48];
    PeakPlayer player;CharacterController body;RecoveredFlightHero hero;
    CityInteractable candidate,target;RecoveredPedestrian ped;
    Track heroTrack,pedTrack;Transform[] heroBones,pedBones;
    Transform heroRA,heroRF,heroRH,heroLA,heroLF,heroLH,pedRA,pedRF,pedRH,pedLA,pedLF,pedLH;
    float nextScan,nextAllowed,start,poseStart=-1,duration;
    Vector3 forward;
    public Gesture Current {get;private set;}
    public bool Active=>Current!=Gesture.None;
    public bool Available=>!Active&&candidate&&Eligible(candidate)&&CanStart();
    public CityInteractable Candidate=>Available?candidate:null;
    public CityInteractable Target=>target;
    public float FaceYaw=>Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
    public Vector3 ApproachVelocity {get;private set;}
    public float Phase=>poseStart<0?0:Mathf.Clamp01((Time.time-poseStart)/duration);
    public float ContactError {get;private set;}=float.PositiveInfinity;
    public float ContactWeight {get;private set;}
    public int HeroSource=>heroTrack?.source??0;
    public int CivilianSource=>pedTrack?.source??0;
    public int Completed{get;private set;}
    public static string Label(Gesture g)=>g==Gesture.Handshake?"Handshake":g==Gesture.HighFive?"High five":g==Gesture.Hug?"Hug":"";
    static string Key(Gesture g)=>g==Gesture.Handshake?"handshake":g==Gesture.HighFive?"highfive":"hug";
    void Awake(){player=GetComponent<PeakPlayer>();body=GetComponent<CharacterController>();}

    static Pack GetPack(string name)
    {
        if(string.IsNullOrEmpty(name)||unavailable.Contains(name))return null;
        if(packs.TryGetValue(name,out var existing))return existing;
        var asset=Resources.Load<TextAsset>("SocialPoses/"+name+"Social");
        if(!asset){unavailable.Add(name);return null;}
        try{
            var pack=JsonUtility.FromJson<Pack>(asset.text);
            if(pack==null||pack.name!=name||pack.bones==null||pack.bones.Length!=(name=="Hero"?43:13)||pack.tracks==null||pack.tracks.Length!=3)throw new InvalidDataException("social rig");
            int[] ids=name=="Hero"?new[]{1737,1749,1751}:new[]{1738,1750,1752};
            for(int n=0;n<3;n++){
                var t=pack.tracks[n];if(t.source!=ids[n]||t.frames<2||t.frames>80||t.duration<=0||t.duration>7)throw new InvalidDataException("social clip");
                t.rotations=new Quaternion[t.frames*pack.bones.Length];
                using(var ms=new MemoryStream(Convert.FromBase64String(t.packed)))
                using(var zip=new GZipStream(ms,CompressionMode.Decompress))
                using(var r=new BinaryReader(zip)){
                    for(int i=0;i<t.rotations.Length;i++){
                        var q=new Quaternion(r.ReadInt16()/32767f,r.ReadInt16()/32767f,r.ReadInt16()/32767f,r.ReadInt16()/32767f);
                        if(Mathf.Abs(Quaternion.Dot(q,q)-1)>.004f)throw new InvalidDataException("social quaternion");t.rotations[i]=q.normalized;
                    }
                    if(zip.ReadByte()!=-1)throw new InvalidDataException("extra social bytes");
                }
                t.packed=null;
            }
            packs.Add(name,pack);return pack;
        }catch(Exception ex){unavailable.Add(name);Debug.LogWarning("Peak social samples unavailable "+name+": "+ex.Message);return null;}
    }
    bool CanStart()
    {
        if(!hero)hero=GetComponent<RecoveredFlightHero>();
        return hero&&hero.Ready&&player&&body&&body.enabled&&body.isGrounded&&!player.Flying&&!player.Holding&&!player.GroundTakeoffPreparing&&
            !player.PowerPoseActive&&!player.BeamActive&&Time.time>=player.AttackTime&&player.Speed<1.1f&&Time.time>=nextAllowed;
    }
    bool Eligible(CityInteractable actor)
    {
        if(!actor||!actor.isActiveAndEnabled||actor.Type!=CityInteractable.Kind.Person||actor.Reserved||actor.Detached||actor.IsHeld||
            actor.IsDamaged||actor.Frozen||Time.time<actor.FearUntil)return false;
        Vector3 d=actor.transform.position-transform.position;
        if(Mathf.Abs(d.y)>.38f)return false;float gap=Vector3.ProjectOnPlane(d,Vector3.up).magnitude;
        if(gap<.59f||gap>1.55f)return false;
        var rig=actor.GetComponentInChildren<RecoveredPedestrian>();if(!rig||!rig.Ready||!rig.UsingOriginalGait||!rig.SocialPoseAvailable)return false;
        return !Physics.Linecast(transform.position+Vector3.up*1.10f,actor.transform.position+Vector3.up*1.10f,
            Physics.DefaultRaycastLayers&~(1<<2)&~(1<<4),QueryTriggerInteraction.Ignore);
    }
    // Bounded low-rate probe; no extra target search while flying or busy.
    public void Scan()
    {
        if(!CanStart()||Active){candidate=null;return;}
        if(Time.time<nextScan&&candidate&&Eligible(candidate))return;
        if(Time.time<nextScan)return;
        nextScan=Time.time+.15f;candidate=null;float best=float.MaxValue;
        int count=Physics.OverlapSphereNonAlloc(transform.position+Vector3.up*.8f,1.7f,hits,1<<4,QueryTriggerInteraction.Ignore);
        for(int i=0;i<count;i++){
            var actor=hits[i]?hits[i].GetComponentInParent<CityInteractable>():null;
            if(!Eligible(actor))continue;float d=(actor.transform.position-transform.position).sqrMagnitude;
            if(d<best){best=d;candidate=actor;}
        }
    }
    static Transform[] BindHero(Transform root,Pack pack)
    {
        var result=new Transform[pack.bones.Length];var all=root.GetComponentsInChildren<Transform>(true);
        for(int i=0;i<result.Length;i++)foreach(var t in all){
            if(!t||t==root)continue;string n=t.name;int split=n.LastIndexOf(':');
            if((split<0?n:n.Substring(split+1))==pack.bones[i]){result[i]=t;break;}
        }
        foreach(var t in result)if(!t)return null;return result;
    }
    static Transform Get(Pack pack,Transform[] bones,string name)
    {int n=Array.IndexOf(pack.bones,name);return n<0?null:bones[n];}
    bool TryStart(Gesture gesture)
    {
        if(gesture==Gesture.None||!Available)return false;
        var other=candidate;var recovered=other.GetComponentInChildren<RecoveredPedestrian>();
        var a=GetPack("Hero");var b=GetPack(recovered.SocialVariant);
        if(a==null||b==null)return false;
        var ha=Array.Find(a.tracks,t=>t.name==Key(gesture));var nb=Array.Find(b.tracks,t=>t.name==Key(gesture));
        var h=BindHero(hero.transform,a);if(ha==null||nb==null||h==null)return false;
        if(!recovered.BeginSocialPose())return false;
        var p=new Transform[b.bones.Length];
        for(int i=0;i<p.Length;i++)if(!(p[i]=recovered.SocialBone(b.bones[i]))){recovered.EndSocialPose();return false;}
        target=other;ped=recovered;target.Reserved=true;candidate=null;
        heroTrack=ha;pedTrack=nb;heroBones=h;pedBones=p;
        heroRA=Get(a,h,"RightArm");heroRF=Get(a,h,"RightForeArm");heroRH=Get(a,h,"RightHand");
        heroLA=Get(a,h,"LeftArm");heroLF=Get(a,h,"LeftForeArm");heroLH=Get(a,h,"LeftHand");
        pedRA=Get(b,p,"RightArm");pedRF=Get(b,p,"RightForeArm");pedRH=Get(b,p,"RightHand");
        pedLA=Get(b,p,"LeftArm");pedLF=Get(b,p,"LeftForeArm");pedLH=Get(b,p,"LeftHand");
        Current=gesture;start=Time.time;poseStart=-1;duration=Mathf.Max(ha.duration,nb.duration);
        ContactError=float.PositiveInfinity;ContactWeight=0;
        return true;
    }
    public void Tick(float dt,Gesture request,bool interrupt)
    {
        ApproachVelocity=Vector3.zero;
        if(interrupt){Cancel();return;}
        if(!Active&&request!=Gesture.None)TryStart(request);
        if(!Active)return;
        if(!target||!ped||!target.isActiveAndEnabled||target.Detached||target.IsHeld||target.IsDamaged||target.Frozen||Time.time<target.FearUntil||
            !ped.SocialPoseActive||player.Flying||player.Holding||!body.isGrounded||!body.enabled){Cancel();return;}
        var difference=target.transform.position-transform.position;
        if(Mathf.Abs(difference.y)>.45f){Cancel();return;}
        var horizontal=Vector3.ProjectOnPlane(difference,Vector3.up);
        float gap=horizontal.magnitude;if(gap<.48f||gap>1.8f){Cancel();return;}
        forward=horizontal/gap;
        if(Physics.Linecast(transform.position+Vector3.up*1.1f,target.transform.position+Vector3.up*1.1f,
            Physics.DefaultRaycastLayers&~(1<<2)&~(1<<4),QueryTriggerInteraction.Ignore)){Cancel();return;}
        target.transform.rotation=Quaternion.RotateTowards(target.transform.rotation,Quaternion.LookRotation(-forward,Vector3.up),dt*540);
        // Respect physical capsules. Close gently for a hug; no lane or NPC teleport.
        float wanted=Current==Gesture.Hug?.73f:Current==Gesture.HighFive?.88f:1.02f;
        if(poseStart<0){
            ApproachVelocity=forward*Mathf.Clamp((gap-wanted)*4,-1.1f,1.1f);
            if(Mathf.Abs(gap-wanted)<.075f&&Vector3.Dot(transform.forward,forward)>.94f&&Vector3.Dot(target.transform.forward,-forward)>.94f){
                poseStart=Time.time;ApproachVelocity=Vector3.zero;
            }else if(Time.time-start>2.1f){Cancel();return;}
        }else{
            if(Mathf.Abs(gap-wanted)>.27f){Cancel();return;}
            ApproachVelocity=forward*Mathf.Clamp((gap-wanted)*3,-.3f,.3f);
            if(Time.time-poseStart>=duration){Finish(true);return;}
        }
    }
    static void Apply(Track track,Transform[] bones,float phase,float weight)
    {
        float frame=Mathf.Clamp01(phase)*(track.frames-1);int i=(int)frame,j=Mathf.Min(i+1,track.frames-1);
        for(int k=0;k<bones.Length;k++){
            var q=Quaternion.Slerp(track.rotations[i*bones.Length+k],track.rotations[j*bones.Length+k],frame-i);
            bones[k].localRotation=Quaternion.Slerp(bones[k].localRotation,q,weight);
        }
    }
    static float Ease(float v)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(v));
    static float Window(float t,float begin,float end,float ramp)=>Ease((t-begin)/ramp)*Ease((end-t)/ramp);
    // Geometric two-bone solve from the currently sampled shoulder and elbow.
    // The source's elbow bend is retained as a pole; fallback poles keep arms
    // from flipping when their projected elbow direction degenerates.
    static float Reach(Transform upper,Transform elbow,Transform hand,Vector3 goal,Vector3 fallback,float weight)
    {
        Vector3 a=upper.position,b=elbow.position,c=hand.position;
        float l=Vector3.Distance(a,b),m=Vector3.Distance(b,c);
        if(l<.005f||m<.005f)return 1;
        Vector3 axis=goal-a;float distance=axis.magnitude;
        if(distance<.001f)return 1;axis/=distance;
        float reach=Mathf.Clamp(distance,Mathf.Abs(l-m)+.005f,l+m-.006f);
        Vector3 pole=Vector3.ProjectOnPlane(b-a,axis);
        if(pole.sqrMagnitude<.0004f)pole=Vector3.ProjectOnPlane(fallback,axis);
        if(pole.sqrMagnitude<.0004f)pole=Vector3.Cross(axis,Vector3.up);
        if(pole.sqrMagnitude<.0004f)pole=Vector3.Cross(axis,Vector3.right);
        pole.Normalize();
        float along=(l*l+reach*reach-m*m)/(2*reach);
        Vector3 joint=a+axis*along+pole*Mathf.Sqrt(Mathf.Max(0,l*l-along*along));
        var wish=a+axis*reach;
        upper.rotation=Quaternion.Slerp(upper.rotation,Quaternion.FromToRotation(b-a,joint-a)*upper.rotation,weight);
        elbow.rotation=Quaternion.Slerp(elbow.rotation,Quaternion.FromToRotation(hand.position-elbow.position,wish-elbow.position)*elbow.rotation,weight);
        return Vector3.Distance(hand.position,goal);
    }
    void LateUpdate()
    {
        if(!Active||poseStart<0||Time.deltaTime<=0)return;
        if(!target||!ped||!heroRH||!pedRH){Cancel();return;}
        float t=Phase,weight=Window(t,0,1,.12f);
        Apply(heroTrack,heroBones,t,weight);Apply(pedTrack,pedBones,t,weight);
        float contact=Current==Gesture.HighFive?Window(t,.27f,.59f,.10f):Current==Gesture.Hug?Window(t,.18f,.84f,.14f):Window(t,.18f,.76f,.12f);
        ContactWeight=contact;ContactError=float.PositiveInfinity;
        if(contact<.01f)return;
        var right=Vector3.Cross(Vector3.up,forward);
        if(Current==Gesture.Hug)
        {
            // Each hand wraps toward the opposite actor's same-world-side
            // shoulder/upper back. Separate targets avoid arm intersections.
            var hr=pedLA.position-forward*.11f-Vector3.up*.12f+right*.07f;
            var hl=pedRA.position-forward*.11f-Vector3.up*.12f-right*.07f;
            var nr=heroLA.position+forward*.10f-Vector3.up*.12f-right*.07f;
            var nl=heroRA.position+forward*.10f-Vector3.up*.12f+right*.07f;
            ContactError=Mathf.Max(Mathf.Max(Reach(heroRA,heroRF,heroRH,hr,right,contact),Reach(heroLA,heroLF,heroLH,hl,-right,contact)),
                Mathf.Max(Reach(pedRA,pedRF,pedRH,nr,-right,contact),Reach(pedLA,pedLF,pedLH,nl,right,contact)));
        }else{
            Vector3 midpoint=(heroRA.position+pedRA.position)*.5f;
            float height=Current==Gesture.HighFive?Mathf.Min(heroRA.position.y,pedRA.position.y)+.22f:Mathf.Min(heroRA.position.y,pedRA.position.y)-.26f;
            if(Current==Gesture.Handshake)height+=Mathf.Sin(t*21)*.025f;
            midpoint.y=height;
            // Hand pivots are wrists. Leave a small palm-sized separation.
            var hgoal=midpoint-forward*.035f;var pgoal=midpoint+forward*.035f;
            var h=Reach(heroRA,heroRF,heroRH,hgoal,right-Vector3.up*.2f,contact);
            var n=Reach(pedRA,pedRF,pedRH,pgoal,-right-Vector3.up*.2f,contact);
            ContactError=Mathf.Max(h,n);
        }
    }
    void Finish(bool completed)
    {
        bool cheer=completed&&target&&ped&&!target.Detached&&!target.IsHeld&&!target.Frozen&&Time.time>=target.FearUntil;
        if(target)target.Reserved=false;
        if(ped){ped.EndSocialPose();if(cheer)ped.TryPlayAction("cheer2");}
        if(completed)Completed++;
        target=null;ped=null;heroTrack=pedTrack=null;heroBones=pedBones=null;candidate=null;Current=Gesture.None;
        poseStart=-1;ApproachVelocity=Vector3.zero;ContactWeight=0;ContactError=float.PositiveInfinity;nextAllowed=Time.time+.6f;nextScan=0;
    }
    public void Cancel(){if(Active)Finish(false);}
    void OnDisable()=>Cancel();
    void OnDestroy()=>Cancel();
}
