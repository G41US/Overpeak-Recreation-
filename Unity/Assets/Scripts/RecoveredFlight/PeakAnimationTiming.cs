using UnityEngine;

// Named markers read from original AnimationClip m_Events, not guessed from
// clip lengths. Movement response is recreated, source marker times are exact.
public static class PeakAnimationTiming
{
    public const float HoverLaunch=.2f,GroundLaunch=.875f,UTurn=.375f,FootSlide=1f/6f;
    public static float Hit(string clip)
    {
        switch(clip){
            case "punch":return .55f;
            case "groundpunch2":return 25f/60;
            case "groundpunch3":return 34f/60;
            case "airpunch":return 11f/60;
            case "airpunch2":return 16f/60;
            case "airpunch3":return 22f/60;
            case "chargepunch":return .2f;
            default:return .2f;
        }
    }
    public static float Approach(string clip)
    {
        switch(clip){
            case "punch":return 28f/60;
            case "groundpunch2":return 22f/60;
            case "groundpunch3":return .5f;
            case "airpunch":return 2f/60;
            case "airpunch2":return 10f/60;
            case "airpunch3":return .25f;
            default:return -1;
        }
    }
}
