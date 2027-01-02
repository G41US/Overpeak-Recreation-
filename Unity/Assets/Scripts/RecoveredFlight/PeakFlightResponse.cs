using UnityEngine;

// Reconstructed feel, not claimed to be original OverPeak numeric tuning. The
// player's recovered launch and U-turn markers still entirely gate acceleration.
public static class PeakFlightResponse
{
    public const float LandingThreshold=3.2f;
    static Vector3 Blend(Vector3 current,Vector3 target,float rate,float dt)=>
        Vector3.Lerp(current,target,1-Mathf.Exp(-rate*Mathf.Max(0,dt)));

    public static Vector3 Step(Vector3 current,Vector3 target,float dt,bool engaged,bool launchReady,bool reverseHold)
    {
        float speed=current.magnitude,max=target.magnitude;
        if(reverseHold)return Blend(current,Vector3.zero,15,dt);
        // Ordinary hover/retraction must still be immediate at low speed. At turbo
        // speed settle over a few frames, but do not retain direction/altitude.
        if(!engaged||!launchReady||max<.001f)
            return Blend(current,target,Mathf.Lerp(12.5f,9.8f,Mathf.InverseLerp(8,105,speed)),dt);

        // Speed is eased along the user's requested course; cross-course slip is
        // corrected independently at the original responsive steering rate.
        Vector3 dir=target/max;
        float along=Vector3.Dot(current,dir);
        Vector3 lateral=current-dir*along;
        float faster=Mathf.InverseLerp(5,105,Mathf.Max(0,along));
        float rate=along<0?12:along>max?Mathf.Lerp(10.8f,8.5f,faster):Mathf.Lerp(6.7f,8.8f,faster);
        float next=Mathf.Lerp(along,max,1-Mathf.Exp(-rate*Mathf.Max(0,dt)));
        return dir*next+lateral*Mathf.Exp(-10.5f*Mathf.Max(0,dt));
    }

    public static float Wake(float speed)=>Mathf.Clamp01(Mathf.InverseLerp(8,105,speed));
    public static float ClothFlow(float speed)=>17*(1-Mathf.Exp(-Mathf.Max(0,speed)/24f))+3.8f*Mathf.SmoothStep(0,1,Wake(speed));

    public static float ImpactStrength(float downwardSpeed)=>Mathf.SmoothStep(.05f,1,Mathf.InverseLerp(LandingThreshold,38,downwardSpeed));
    public static int LandingDustCount(float downwardSpeed)=>
        downwardSpeed<LandingThreshold?0:Mathf.RoundToInt(Mathf.Lerp(8,60,ImpactStrength(downwardSpeed)));

#if PEAK_AUTOTEST
    public static bool PolicySelfTest()
    {
        Vector3 v=Vector3.zero;float last=0;
        for(int i=0;i<30;i++){
            v=Step(v,Vector3.forward*105,1f/30,true,true,false);
            if(v.z<last||v.z>105.01f||i==0&&v.z>30)return false;
            last=v.z;
        }
        if(v.z<98||ClothFlow(105)<=ClothFlow(32)||ClothFlow(0)!=0)return false;
        for(int i=0;i<30;i++)v=Step(v,Vector3.zero,1f/30,false,false,false);
        if(v.magnitude>1||LandingDustCount(2)!=0||LandingDustCount(38)!=60)return false;
        var hold=Step(Vector3.forward*30,Vector3.back*30,.1f,true,true,true);
        return hold.z>0&&hold.z<10;
    }
#endif
}
