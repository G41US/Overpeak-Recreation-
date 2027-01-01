using UnityEngine;
namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private Vector3 airVelocity;
        private float takeoffTime,flightIntensity,flightPoseBlend;
        private Vector3 flightDirection=Vector3.forward;
        private float flightRoll,flightSpeedBlend;
        private void UpdateFlightMotor(Vector3 motion,Vector2 axes,bool boost,float dt)
        {
            if(!flying){airVelocity=Vector3.zero;flightIntensity=0;float down=vertical;var groundFlags=motor.Move((motion*walkSpeed*(boost?(civilianMode?1.5f:3.2f):1)+Vector3.up*vertical)*dt);if((groundFlags&CollisionFlags.Below)!=0&&down<-16&&!civilianMode)HeavyLanding(-down);return;}
            takeoffTime=Mathf.Max(0,takeoffTime-dt);
            var heading=Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
            var side=Quaternion.Euler(0,yaw,0)*Vector3.right;
            // Forward/back uses camera pitch, lateral movement uses camera right, not the rotating body.
            var aim=Vector3.ClampMagnitude(heading*axes.y+side*axes.x,1);
            float speed=flightSpeed*(boost?(hyperFlight?5.2f:2.65f):1f)*(1+.12f*skillFlight);
            var target=aim*speed+Vector3.up*(vertical+(takeoffTime>0?6:0));
            float damping=target.sqrMagnitude<1?11f:3.4f;
            airVelocity=Vector3.Lerp(airVelocity,target,1-Mathf.Exp(-damping*dt));
            // Never outrun the loader into a building that is not solid yet.
            if(city!=null&&!city.IsSolid(hero.position+airVelocity*.3f))airVelocity*=Mathf.Exp(-9*dt);
            var flags=motor.Move(airVelocity*dt);
            if((flags&CollisionFlags.Sides)!=0){airVelocity.x=motor.velocity.x;airVelocity.z=motor.velocity.z;}
            if((flags&CollisionFlags.Below)!=0&&airVelocity.y<0)airVelocity.y=0;
            if((flags&CollisionFlags.Above)!=0&&airVelocity.y>0)airVelocity.y=0;
            float horizontal=Vector3.ProjectOnPlane(motor.velocity,Vector3.up).magnitude;
            flightIntensity=Mathf.Clamp01(horizontal/(flightSpeed*2.4f));
            if(hyperFlight&&boost&&horizontal>flightSpeed*3.2f&&Time.time>nextSonicBurst){nextSonicBurst=Time.time+2;SonicBurst();}
            if(horizontal>2){var d=Vector3.ProjectOnPlane(motor.velocity,Vector3.up).normalized;hero.rotation=Quaternion.Slerp(hero.rotation,Quaternion.LookRotation(d),1-Mathf.Exp(-7*dt));}
            if(motor.velocity.sqrMagnitude>9)flightDirection=Vector3.Slerp(flightDirection,motor.velocity.normalized,1-Mathf.Exp(-5*dt));
            flightRoll=Mathf.Lerp(flightRoll,-axes.x*12f*flightIntensity,1-Mathf.Exp(-6*dt));
        }
        private void ApplyCinematicFlight()
        {
            if(flying)cameraRig.rotation*=Quaternion.Euler(0,0,flightRoll*.24f);
        }
        private void AimBone(Transform bone,Transform child,Vector3 desired,float amount)
        {
            if(bone==null||child==null||desired.sqrMagnitude<.001f)return;
            var current=child.position-bone.position;if(current.sqrMagnitude<.00001f)return;
            bone.rotation=Quaternion.Slerp(bone.rotation,Quaternion.FromToRotation(current,desired)*bone.rotation,amount);
        }
        private void PoseHeroFlight()
        {
            if(importedHero==null||heroAnimator==null||!heroAnimator.isHuman)return;
            float dt=Time.deltaTime;
            flightPoseBlend=Mathf.Lerp(flightPoseBlend,flying&&cruisePose?1:0,1-Mathf.Exp(-6*dt));
            flightSpeedBlend=Mathf.Lerp(flightSpeedBlend,flightIntensity,1-Mathf.Exp(-5*dt));
            var a=heroAnimator;
            Transform B(HumanBodyBones id)=>a.GetBoneTransform(id);
            var hip=B(HumanBodyBones.Hips);
            // Rotate the complete rig about its pelvis, rather than twisting the hips away from the skeleton.
            var root=importedHero.transform;
            root.localPosition=heroRestPosition+Vector3.up*(flying?.07f+Mathf.Sin(Time.time*2)*.035f*(1-flightPoseBlend):0);
            root.localRotation=heroRestRotation;
            if(!flying&&flightPoseBlend<.02f){flightPoseBlend=0;return;}
            var anchor=hip!=null?hip.position:hero.position+Vector3.up*.95f;
            var direction=flightDirection.sqrMagnitude>.5f?flightDirection:hero.forward;
            var side=Vector3.Lerp(hero.right,Vector3.Cross(Vector3.up,direction).normalized,flightPoseBlend);if(side.sqrMagnitude<.04f)side=hero.right;side.Normalize();
            var bodyUp=Vector3.Slerp(Vector3.up,direction,flightPoseBlend*.88f).normalized;
            var bodyForward=Vector3.Cross(side,bodyUp).normalized;
            if(bodyForward.sqrMagnitude<.001f)bodyForward=hero.forward;
            var orientation=Quaternion.LookRotation(bodyForward,bodyUp)*Quaternion.AngleAxis(flightRoll*flightPoseBlend,Vector3.up);
            root.rotation=orientation*heroRestRotation;
            if(hip!=null)root.position+=anchor-hip.position;
            if(!flying&&flightPoseBlend<.02f)return;
            float blend=Mathf.Clamp01(flightPoseBlend);
            for(int i=0;i<2;i++)
            {
                bool left=i==0;float sign=left?-1:1;
                var leg=B(left?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg);
                var shin=B(left?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
                var foot=B(left?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot);
                AimBone(leg,shin,-bodyUp+side*sign*.045f,blend*.92f);
                AimBone(shin,foot,-bodyUp+bodyForward*.09f,blend*.9f);
                var arm=B(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
                var fore=B(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
                var hand=B(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
                // One arm tucked along the flank, the other extended along the flight axis.
                // Avoid interpolating between opposite directions, which produced an unintended T-pose.
                var reach=left?(-bodyUp+side*sign*.08f+bodyForward*.08f):(bodyUp+side*sign*.10f+bodyForward*.035f);
                if(!cruisePose)reach=-bodyUp+side*sign*.08f;
                if(attackAnim<=0){AimBone(arm,fore,reach,blend);AimBone(fore,hand,reach+bodyForward*(left?.08f:.02f),blend);}
            }
        }
    }
}
