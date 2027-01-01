using UnityEngine;

// Camera framing is a tuning profile, not a claim of original game follow distances.
// Serialized 0.72 camera reference: 80-degree initial vertical FOV.
// The current NYC collision solver remains in PeakPlayer.
public static class PeakCameraFraming
{
    public const int DefaultPreset=1;
    public const string PreferenceKey="peak.camera.distance";
    public readonly struct Frame
    {
        public readonly float Distance,Fov,Height,Shoulder,FocusHeight;
        public Frame(float distance,float fov,float height,float shoulder,float focusHeight)
        {Distance=distance;Fov=fov;Height=height;Shoulder=shoulder;FocusHeight=focusHeight;}
    }
    public static int NormalizePreset(int preset)=>Mathf.Clamp(preset,0,2);
    public static string Label(int preset)=>NormalizePreset(preset)==0?"Close":NormalizePreset(preset)==2?"Far":"Normal";
    public static Frame Target(bool flying,bool turbo,float speed,int preset)
    {
        float modeScale=NormalizePreset(preset)==0?.78f:NormalizePreset(preset)==2?1.30f:1f;
        float cruise=flying?Mathf.SmoothStep(0,1,Mathf.Clamp01((speed-2)/30)):0;
        float fast=flying&&turbo?Mathf.SmoothStep(0,1,Mathf.Clamp01((speed-28)/60)):0;
        // Turbo's extra pullback follows actual speed, not just a stationary button press.
        float distance=flying?4.25f+1.45f*cruise+1.15f*fast:3.85f;
        float fov=Mathf.Clamp((flying?72+8*cruise+6*fast:65)+PeakOptions.FieldOfViewTrim,50,100);
        float height=flying?.65f+.55f*cruise+.25f*fast:.60f;
        float shoulder=flying?.20f+.08f*cruise:.24f;
        return new Frame(distance*modeScale,fov,height,shoulder,flying?1.23f:1.40f);
    }
    public static float Smooth(float current,float target,float dt,float rate=4.5f)
        =>Mathf.Lerp(current,target,1-Mathf.Exp(-rate*Mathf.Max(0,dt)));
    // Widen only when the camera physically tucks toward the hero; zoom preference
    // and normal slow approach cannot defeat the wall/ground collision clearance.
    public static float TuckedFov(float fov,float distanceFraction)
        =>Mathf.Lerp(Mathf.Max(fov,91),fov,Mathf.InverseLerp(.24f,.75f,distanceFraction));
}
