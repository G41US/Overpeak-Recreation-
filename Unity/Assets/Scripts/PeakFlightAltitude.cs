using UnityEngine;

// Shared finite flight/save limit and atmospheric layers in game-world metres.
// Ceiling slows upward motion near the boundary without forcing the hero down.
public static class PeakFlightAltitude
{
    public const float Ceiling=3000,SoftStart=2850,CloudBase=520,CloudTop=850;
    public static bool ValidAltitude(float metres)=>!float.IsNaN(metres)&&!float.IsInfinity(metres)&&metres>=0&&metres<=Ceiling;
    public static bool CanClimb(float metres)=>metres<Ceiling-12;
    public static float LimitUpward(float speed,float metres,float dt)
    {
        if(speed<=0)return speed;
        float remaining=Mathf.Max(0,Ceiling-metres);
        float taper=Mathf.Clamp01(remaining/(Ceiling-SoftStart));
        return Mathf.Min(speed*taper,remaining/Mathf.Max(.001f,dt));
    }
    public static float AboveCloudBlend(float metres)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(CloudTop-60,CloudTop+260,metres));
    public static float InsideCloudBlend(float metres)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(CloudBase-100,CloudBase+100,metres))*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(CloudTop-90,CloudTop+130,metres)));
}
