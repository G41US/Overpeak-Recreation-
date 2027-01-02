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
    public static Frame Target(bool flying,bool turbo,float speed,int preset,float cinematicMotion=1f)
    {
        float modeScale=NormalizePreset(preset)==0?.78f:NormalizePreset(preset)==2?1.30f:1f;
        float cruise=flying?Mathf.SmoothStep(0,1,Mathf.Clamp01((speed-2)/30)):0;
        float fast=flying&&turbo?Mathf.SmoothStep(0,1,Mathf.Clamp01((speed-28)/60)):0;
        // The ordinary chase profile is preserved. Additional cinematic distance
        // follows real speed, not a stationary turbo button, and the user can
        // suppress the extra motion with the existing camera-shake accessibility setting.
        float cinematic=flying?Mathf.Clamp01(cinematicMotion)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(25,105,speed)):0;
        float pressure=flying?Mathf.Clamp01(cinematicMotion)*Pressure(speed):0;
        float distance=flying?4.25f+1.45f*cruise+1.15f*fast+.65f*cinematic+1.15f*pressure:3.85f;
        float fov=Mathf.Clamp((flying?72+8*cruise+6*fast+1*cinematic+3*pressure:65)+PeakOptions.FieldOfViewTrim,50,100);
        float height=flying?.65f+.55f*cruise+.25f*fast+.18f*pressure:.60f;
        float shoulder=flying?.20f+.08f*cruise:.24f;
        return new Frame(distance*modeScale,fov,height,shoulder,flying?1.23f:1.40f);
    }
    // Progressive pressure across the game's scaled sonic threshold. No
    // real-world Mach claim: this uses the same game speed as SonicBoomGate.
    public static float Pressure(float speed)
        =>Mathf.SmoothStep(0,1,Mathf.InverseLerp(SonicBoomGate.EnterSpeed-12,105,speed));
    public static float TurnRoll(bool flying,bool engaged,float speed,float bank,float dt,float previous)
    {
        // Follow the actual recovered pose bank, not an additional input/steering
        // controller. Moderate roll in hover; never invert the mobile horizon.
        float weight=engaged?Mathf.Lerp(.55f,1f,Mathf.InverseLerp(5,40,speed)):.35f;
        float target=flying?Mathf.Clamp(bank*.24f,-6f,6f)*weight:0;
        return Smooth(previous,target,dt,7f);
    }
    public static float TravelVibration(float speed,bool flying,bool engaged,bool turbo)
        =>flying&&engaged?Mathf.Min(.83f,PeakFlightResponse.Wake(speed)*(turbo?.29f:.13f)+.54f*Pressure(speed)):0;
#if PEAK_AUTOTEST
    public static bool CinematicSelfTest()
    {
        Frame still=Target(true,true,0,1),hover=Target(true,false,0,1),cruise=Target(true,false,32,1),
            fast=Target(true,true,105,1),reduced=Target(true,true,105,1,0);
        if(still.Distance!=hover.Distance||fast.Distance<=cruise.Distance+1.4f||fast.Distance<=reduced.Distance+1.5f||
           fast.Fov<Mathf.Min(100,reduced.Fov+3.5f)||fast.Distance>=9||Pressure(0)!=0||Pressure(105)!=1||
           TravelVibration(0,true,true,true)!=0||TravelVibration(105,false,true,true)!=0||
           TravelVibration(105,true,true,true)<.6f||TravelVibration(105,true,true,true)>.85f)return false;
        float r=0;for(int i=0;i<25;i++)r=TurnRoll(true,true,100,-25,.033f,r);
        if(r> -5.5f||r< -6.01f)return false;
        for(int i=0;i<25;i++)r=TurnRoll(false,false,0,0,.033f,r);
        return Mathf.Abs(r)<.05f;
    }
#endif
    public static float Smooth(float current,float target,float dt,float rate=4.5f)
        =>Mathf.Lerp(current,target,1-Mathf.Exp(-rate*Mathf.Max(0,dt)));
    // Widen only when the camera physically tucks toward the hero; zoom preference
    // and normal slow approach cannot defeat the wall/ground collision clearance.
    public static float TuckedFov(float fov,float distanceFraction)
        =>Mathf.Lerp(Mathf.Max(fov,91),fov,Mathf.InverseLerp(.24f,.75f,distanceFraction));
}
