using UnityEngine;

// Adapted from Strada's MIT city-traffic.js: common 44s directional signals,
// amber clearance, following envelopes and quality-scaled nearby streams.
public static class PeakTrafficPolicy
{
    public const float Cycle=44,Amber=3,Acceleration=2.6f,Braking=7.5f;
    public enum Light { Green=0,Amber=1,Red=2 }
    public static Light Signal(bool eastWest,float time)
    {
        float phase=Mathf.Repeat(time/Cycle+(eastWest?.5f:0),1);
        return phase<.5f?Light.Red:((1-phase)*Cycle<Amber?Light.Amber:Light.Green);
    }
    public static bool EastWest(Vector3 direction)=>Mathf.Abs(direction.x)>=Mathf.Abs(direction.z);
    public static int MovingBudget(int q)=>q<=0?20:q==1?34:52;
    public static int ParkedBudget(int q)=>q<=0?6:q==1?18:30;
    public static int WalkerBudget(int q)=>q<=0?12:q==1?24:36;
    public static float DesiredFollow(float gap,float speed,float lead)
    {
        float safe=1.9f+Mathf.Max(0,speed)*.75f;
        float stop=Mathf.Sqrt(Mathf.Max(0,(gap-1.35f)*2*Braking+Mathf.Max(0,lead)*Mathf.Max(0,lead)));
        return Mathf.Min(Mathf.Max(0,lead+(gap-safe)*.66f),stop);
    }
    public static float StopSpeed(float remaining)=>Mathf.Min(Mathf.Max(0,remaining)*1.25f,Mathf.Sqrt(Mathf.Max(0,remaining)*2*Braking));
    public static float StopMargin(float crossingWidth,float ownLength,float segmentLength)
        =>Mathf.Min(Mathf.Max(1.5f,segmentLength*.50f),Mathf.Clamp(crossingWidth*.5f+ownLength*.5f+1.2f,3.8f,17));
    public static bool MustStop(Light light,bool committed,bool blocked,bool yield)
        =>!committed&&(blocked||(!yield&&light!=Light.Green));
    public static bool SelfTest()
    {
        if(Signal(false,0)!=Light.Red||Signal(true,0)!=Light.Green||Signal(true,20)!=Light.Amber||
           Signal(false,23)!=Light.Green||Signal(true,23)!=Light.Red||Signal(false,42)!=Light.Amber)return false;
        if(!MustStop(Light.Red,false,false,false)||!MustStop(Light.Amber,false,false,false)||MustStop(Light.Red,true,false,false)||
           MustStop(Light.Green,false,false,false)||!MustStop(Light.Green,false,true,false)||MustStop(Light.Red,false,false,true))return false;
        if(DesiredFollow(.4f,13,0)!=0||DesiredFollow(20,8,8)<=8||StopSpeed(0)!=0||StopSpeed(1)>=StopSpeed(8))return false;
        return MovingBudget(0)<MovingBudget(1)&&MovingBudget(1)<MovingBudget(2)&&MovingBudget(2)<=56&&ParkedBudget(2)<=30&&WalkerBudget(2)<=36;
    }
}
