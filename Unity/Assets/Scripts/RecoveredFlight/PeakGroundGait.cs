using UnityEngine;

// Ground locomotion uses the recovered 1729 sprint and 1888 walk clips. These
// are recreated timing/support rules, not original controller constants.
public static class PeakGroundGait
{
    public static bool IsGait(string state)=>state=="walk"||state=="run";
    // Sprint 1729's recovered stance travels about 1.08 m in .25 s. Match
    // playback to physical travel, not the old 6.2 m/s assumption.
    public static float Cadence(string state,float pace)=>state=="run"?Mathf.Clamp(pace/4.4f,.65f,2.35f):state=="walk"?Mathf.Clamp(pace/1.85f,.55f,1.8f):1;
    public static float ContactStart(string state,int support)=>state=="run"?(support==0?.458f:.208f):support==0?0:.417f;
    public static float ForwardLean(Quaternion root){Vector3 up=root*Vector3.up;return Mathf.Atan2(up.z,up.y)*Mathf.Rad2Deg;}
    public static Quaternion ModerateLean(Quaternion root,float pace)
    {
        float lean=ForwardLean(root);
        // Native sprint root has a 35–41 degree forward lean, appropriate for
        // high-speed sprint but over-crouched at the game's normal 6 m/s run.
        float normal=Mathf.Lerp(11,22,Mathf.InverseLerp(3,6,pace));
        float allowed=Mathf.Lerp(normal,Mathf.Max(normal,lean),Mathf.InverseLerp(6,15,pace));
        return lean>allowed?Quaternion.AngleAxis(allowed-lean,Vector3.right)*root:root;
    }
    public static float AerialClearance(float soleRelativeToRoot)=>Mathf.Clamp((soleRelativeToRoot-.18f)*.66f,0,.13f);
}
