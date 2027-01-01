using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;

// Native Unity humanoid retargeting using the user-supplied 0.72 Avatar description and real motion tracks.
// State mapping follows PeakController; timing and additive blending still require runtime verification.
[DefaultExecutionOrder(100)]
public sealed class HeroMotion : MonoBehaviour {
 [Serializable] class Clip { public int frames; public float rate; public float[] values; }
 [Serializable] class Bone { public string name,parent; public float[] p,r,s; }
 [Serializable] class Map { public string human,bone; public bool modified; public float[] minimum,maximum,center; public float length; }
 [Serializable] class OriginalAvatar { public Bone[] skeleton; public Map[] human; public float armStretch,legStretch,upperArmTwist,lowerArmTwist,upperLegTwist,lowerLegTwist,feetSpacing; }
 readonly Dictionary<int,Clip> clips=new Dictionary<int,Clip>();
 HumanPoseHandler handler;HumanPose pose;Avatar avatar;RecoveredPlayer player;CharacterController controller;
 Vector3 restPosition;Quaternion restRotation,displayRoot=Quaternion.identity;int current=1907;float clock,lastYaw,turn,brake,land;bool wasFlying=true,wasGrounded,wasTurbo,moving;
 static Vector3 V(float[] x)=>new Vector3(x[0],x[1],x[2]);
 static Quaternion Q(float[] a)=>new Quaternion(a[0],a[1],a[2],a[3]).normalized;
 void Start(){
  player=GetComponentInParent<RecoveredPlayer>();if(!player)return;controller=player.GetComponent<CharacterController>();restPosition=transform.localPosition;restRotation=transform.localRotation;lastYaw=player.transform.eulerAngles.y;
  var bones=GetComponentsInChildren<Transform>(true);var byName=bones.GroupBy(t=>t.name).ToDictionary(g=>g.Key,g=>g.First());var original=bones.Select(t=>t.localRotation).ToArray();
  try{
   var file=Resources.Load<TextAsset>("OriginalAvatarTpose");if(!file)throw new Exception("Missing recovered Avatar description");var a=JsonUtility.FromJson<OriginalAvatar>(file.text);
   // Preserve recovered mesh proportions; use original Avatar local T-stance rotations and human map.
   foreach(var b in a.skeleton)if(b.name.StartsWith("mixamorig:")&&byName.TryGetValue(b.name,out var tr))tr.localRotation=Q(b.r);
   var human=a.human.Where(x=>byName.ContainsKey(x.bone)).Select(x=>new HumanBone{humanName=x.human,boneName=x.bone,limit=new HumanLimit{useDefaultValues=!x.modified,min=V(x.minimum),max=V(x.maximum),center=V(x.center),axisLength=x.length}}).ToArray();
   var skeleton=bones.Where(t=>t==transform||t.name.StartsWith("mixamorig:")).Select(t=>new SkeletonBone{name=t.name,position=t.localPosition,rotation=t.localRotation,scale=t.localScale}).ToArray();
   avatar=AvatarBuilder.BuildHumanAvatar(gameObject,new HumanDescription{human=human,skeleton=skeleton,upperArmTwist=a.upperArmTwist,lowerArmTwist=a.lowerArmTwist,upperLegTwist=a.upperLegTwist,lowerLegTwist=a.lowerLegTwist,armStretch=a.armStretch,legStretch=a.legStretch,feetSpacing=a.feetSpacing});
   if(!avatar||!avatar.isHuman||!avatar.isValid)throw new Exception("Unable to rebuild original humanoid avatar");
   handler=new HumanPoseHandler(avatar,transform);handler.GetHumanPose(ref pose);
   foreach(int id in new[]{1907,1897,1891,1904,1913,1912,2203,1875,1867,1868,1903,1881,1728,1911,1888,1729,1918,1908,1906,1905,1910,1909,1871,1896,1895,1890,1880,1878,1874,1877,1876}){
    var data=Resources.Load<TextAsset>("Motions/"+id);if(!data)continue;var clip=JsonUtility.FromJson<Clip>(data.text);if(clip!=null&&clip.frames>0&&clip.values!=null&&clip.values.Length==clip.frames*99)clips[id]=clip;
   }
  }catch(Exception e){Debug.LogWarning(e.Message);handler?.Dispose();handler=null;}
  finally{for(int i=0;i<bones.Length;i++)bones[i].localRotation=original[i];}
 }
 static bool Loop(int id)=>id==1907||id==1891||id==1904||id==1913||id==1875||id==1728||id==1911||id==1888||id==1729;
 int Select(float dt){
  bool flying=player.Flying,grounded=controller&&controller.isGrounded;
  float yaw=player.transform.eulerAngles.y,delta=Mathf.Abs(Mathf.DeltaAngle(lastYaw,yaw));lastYaw=yaw;turn=Mathf.Lerp(turn,Mathf.Clamp01(delta/Mathf.Max(.01f,dt*135)),1-Mathf.Exp(-7*dt));
  if(!flying){if(!wasGrounded&&grounded)land=.75f;land=Mathf.Max(0,land-dt);return grounded?(land>0?1903:player.Speed>6?1729:player.Speed>1?1888:1911):1728;}
  if(!wasFlying)return 1867;
  if(current==1867&&clock<.65f)return 1867;
  moving=player.Speed>(moving?2.6f:4.2f);
  if(player.Turbo&&moving)return 1875;
  if(!moving){if(current==1891||current==1904||current==1913||current==1875||current==1897){brake=current==1875?.65f:.25f;return current==1875?2203:1912;}if(brake>0){brake-=dt;return current;}return 1907;}
  if(current==1907||current==1911||current==1728||current==1903)return 1897;
  if(current==1897&&clock<.55f)return 1897;
  return 1891;
 }
 void LateUpdate(){
  if(handler==null||!player)return;float dt=Time.deltaTime;
  int next=player.AttackTime>Time.time?1918:Select(dt);
  wasFlying=player.Flying;wasTurbo=player.Turbo;wasGrounded=controller&&controller.isGrounded;
  if(!clips.TryGetValue(next,out var clip))return;
  if(next!=current){current=next;clock=0;}
  clock+=dt;
  float phase=(clock*clip.rate/clip.frames)%1f;
  Clip first=clip,second=clip;float weight=0;float sampleFirst=clock,sampleSecond=clock;
  if(current==1891&&clips.TryGetValue(1904,out var medium)&&clips.TryGetValue(1913,out var hard)){
   // The original controller's yaw blend tree uses 0, 0.7, 1. Continuous weights avoid snapping and phase resets.
   first=turn<=.7f?clip:medium;second=turn<=.7f?medium:hard;
   weight=turn<=.7f?turn/.7f:(turn-.7f)/.3f;
   sampleFirst=phase*first.frames/first.rate;sampleSecond=phase*second.frames/second.rate;
  }
  bool loop=Loop(current);
  void Frame(Clip motion,float time,out int i,out int j,out float f){
   float sample=loop?(time*motion.rate)%motion.frames:Mathf.Min(motion.frames-1,time*motion.rate);
   i=(int)sample;j=loop?(i+1)%motion.frames:Mathf.Min(i+1,motion.frames-1);f=sample-i;
  }
  Frame(first,sampleFirst,out int a,out int b,out float u);Frame(second,sampleSecond,out int c,out int d,out float v);
  float Muscle(Clip motion,int i,int j,float f,int k)=>Mathf.Lerp(motion.values[i*99+k],motion.values[j*99+k],f);
  Quaternion Root(Clip motion,int n)=>new Quaternion(motion.values[n*99+95],motion.values[n*99+96],motion.values[n*99+97],motion.values[n*99+98]).normalized;
  handler.GetHumanPose(ref pose);
  for(int k=0;k<Math.Min(95,pose.muscles.Length);k++){
   float target=Mathf.Lerp(Muscle(first,a,b,u,k),Muscle(second,c,d,v,k),weight);
   pose.muscles[k]=Mathf.Lerp(pose.muscles[k],target,1-Mathf.Exp(-20*dt));
  }
  handler.SetHumanPose(ref pose);
  Quaternion root=Quaternion.Slerp(Quaternion.Slerp(Root(first,a),Root(first,b),u),Quaternion.Slerp(Root(second,c),Root(second,d),v),weight);
  if(player.Flying&&player.Speed>3.6f&&player.View){float pitch=Mathf.DeltaAngle(0,player.View.transform.eulerAngles.x);root=Quaternion.Euler(pitch*.75f,0,0)*root;}
  displayRoot=Quaternion.Slerp(displayRoot,root,1-Mathf.Exp(-10*dt));Vector3 pivot=Vector3.up*.98f;transform.localRotation=restRotation*displayRoot;transform.localPosition=restPosition+pivot-displayRoot*pivot;
 }
 void OnDestroy(){handler?.Dispose();if(avatar)Destroy(avatar);}
}
