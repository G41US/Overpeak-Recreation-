using UnityEngine;
namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private Vector3 airVelocity;
        private float takeoffTime,flightIntensity;
        private float flightPoseBlend;
        private void UpdateFlightMotor(Vector3 motion,Vector2 axes,bool boost,float dt)
        {
            if(!flying)
            {
                airVelocity=Vector3.zero;flightIntensity=0;
                motor.Move((motion*walkSpeed*(boost?1.75f:1)+Vector3.up*vertical)*dt);return;
            }
            takeoffTime=Mathf.Max(0,takeoffTime-dt);
            float speed=flightSpeed*(boost?2.3f:1f)*(1+.12f*skillFlight);
            // Forward movement follows the camera pitch once the player requests forward flight.
            Vector3 aim=motion;
            if(axes.y>.25f){var forward=Quaternion.Euler(pitch,yaw,0)*Vector3.forward;aim=Vector3.ClampMagnitude(forward*axes.y+hero.right*axes.x,1);}
            var target=aim*speed+Vector3.up*(vertical+(takeoffTime>0?4:0));
            airVelocity=Vector3.MoveTowards(airVelocity,target,dt*(target.sqrMagnitude<1?105:52));
            motor.Move(airVelocity*dt);
            flightIntensity=Mathf.Clamp01(new Vector3(motor.velocity.x,0,motor.velocity.z).magnitude/(flightSpeed*2f));
        }
        private void ApplyCinematicFlight()
        {
            if(!flying)return;
            float bank=cruisePose?-touchMove.x*8f*flightIntensity:0;
            cameraRig.rotation*=Quaternion.Euler(0,0,bank);
        }
        private void AimBone(Transform bone,Transform child,Vector3 desired,float amount)
        {
            if(bone==null||child==null||desired.sqrMagnitude<.001f)return;
            Vector3 current=child.position-bone.position;if(current.sqrMagnitude<.00001f)return;
            bone.rotation=Quaternion.Slerp(bone.rotation,Quaternion.FromToRotation(current,desired)*bone.rotation,amount);
        }
        private void PoseHeroFlight()
        {
            flightPoseBlend=Mathf.MoveTowards(flightPoseBlend,flying&&cruisePose&&attackAnim<=0?1:0,Time.deltaTime*5);
            if(heroAnimator==null||!heroAnimator.isHuman||flightPoseBlend<.001f)return;
            var a=heroAnimator;
            Transform B(HumanBodyBones id)=>a.GetBoneTransform(id);
            var hip=B(HumanBodyBones.Hips);var spine=B(HumanBodyBones.Spine);var head=B(HumanBodyBones.Head);
            var velocity=motor.velocity;var direction=velocity.sqrMagnitude>9?velocity.normalized:hero.forward;
            // Start from the upright animation, rotate the whole torso, then straighten each limb.
            AimBone(hip,spine,direction,flightPoseBlend);
            foreach(bool left in new[]{true,false})
            {
                var leg=B(left?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg);
                var shin=B(left?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
                var foot=B(left?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot);
                AimBone(leg,shin,-direction+hero.right*(left?-.035f:.035f),flightPoseBlend);
                AimBone(shin,foot,-direction,flightPoseBlend);
                var arm=B(left?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm);
                var fore=B(left?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm);
                var hand=B(left?HumanBodyBones.LeftHand:HumanBodyBones.RightHand);
                Vector3 armDir=left?-direction+hero.right*-.09f:direction+hero.right*.08f;
                AimBone(arm,fore,armDir,flightPoseBlend);AimBone(fore,hand,armDir,flightPoseBlend);
            }
            if(head!=null){var current=head.forward;head.rotation=Quaternion.Slerp(head.rotation,Quaternion.FromToRotation(current,direction)*head.rotation,flightPoseBlend*.6f);}
        }
    }
}
