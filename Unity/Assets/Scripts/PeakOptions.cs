using UnityEngine;

// Optional accessibility and performance controls. Defaults preserve the recovered touch layout.
public static class PeakOptions
{
    static int Get(string key,int max,int fallback)=>Mathf.Clamp(PlayerPrefs.GetInt("peak.option."+key,fallback),0,max);
    static void Put(string key,int value,int max){PlayerPrefs.SetInt("peak.option."+key,Mathf.Clamp(value,0,max));PlayerPrefs.Save();}
    static readonly float[] Controls={.86f,1f,1.12f},Opacity={.38f,.65f,.82f,1f},Map={.8f,1,1.15f};
    static readonly string[] Sizes={"Small","Normal","Large"};
    public static int ControlSize=>Get("controlSize",2,1);
    public static float ControlScale=>Controls[ControlSize];
    public static string ControlSizeName=>Sizes[ControlSize];
    public static void CycleControlSize()=>Put("controlSize",(ControlSize+1)%3,2);
    public static int ControlAlpha=>Get("controlAlpha",3,3);
    public static float ControlOpacity=>Opacity[ControlAlpha];
    public static void CycleControlOpacity()=>Put("controlAlpha",(ControlAlpha+1)%4,3);
    public static int HudAlpha=>Get("hudAlpha",3,3);
    public static float HudOpacity=>Opacity[HudAlpha];
    public static void CycleHudOpacity()=>Put("hudAlpha",(HudAlpha+1)%4,3);
    public static int MinimapSize=>Get("mapSize",2,1);
    public static float MinimapScale=>Map[MinimapSize];
    public static string MinimapSizeName=>Sizes[MinimapSize];
    public static void CycleMinimapSize()=>Put("mapSize",(MinimapSize+1)%3,2);
    public static int FieldOfViewMode=>Get("fov",2,1);
    public static float FieldOfViewTrim=>(FieldOfViewMode-1)*8;
    public static string FovName=>FieldOfViewMode==0?"Narrow":FieldOfViewMode==2?"Wide":"Normal";
    public static void CycleFov()=>Put("fov",(FieldOfViewMode+1)%3,2);
    public static bool InvertLookY=>Get("invertLook",1,0)==1;
    public static void ToggleInvertLook()=>Put("invertLook",InvertLookY?0:1,1);
    public static bool Limit30=>Get("fpsCap",1,0)==1;
    public static void ToggleFrameRate()=>Put("fpsCap",Limit30?0:1,1);
    public static bool ResumeLastLocation=>Get("resume",1,0)==1;
    public static void ToggleResume()=>Put("resume",ResumeLastLocation?0:1,1);
}
