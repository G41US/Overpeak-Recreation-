using System;
using UnityEngine;
using UnityEngine.Profiling;

// Pure policy; no Unity scene dependencies, so deterministic scenarios also run in desktop CI.
public sealed class MobilePerformancePolicy
{
    public int Ceiling { get; private set; }
    public int Tier { get; private set; }
    int slow, steady;
    float nextChange,nextUp,hold=60; // every step down makes the next try upwards wait longer, or quality would flap all game
    public MobilePerformancePolicy(int ceiling, int initial, float now)
    {
        Ceiling=Math.Max(0,Math.Min(3,ceiling));
        Tier=Math.Max(0,Math.Min(Ceiling,initial));
        nextChange=now+12;
    }
    public void SetCeiling(int requested,float now)
    {
        Ceiling=Math.Max(0,Math.Min(3,requested));
        Tier=Ceiling;slow=steady=0;nextChange=now+12;nextUp=0;hold=60;
    }
    public void ForceLowest(float now)
    {
        Tier=0;slow=steady=0;nextChange=nextUp=now+60;
    }
    // Called every four seconds, not every frame. Bad p95 proportionality is represented by late-frame fraction.
    public bool Observe(float now,float meanMs,float lateFraction,bool memoryPressure,int fpsOverride=0)
    {
        int before=Tier;
        if(memoryPressure){ForceLowest(now);return before!=Tier;}
        float budget=fpsOverride>0?1000f/fpsOverride:Tier>=2?1000f/60:1000f/30;
        bool bad=meanMs>budget*1.23f||lateFraction>.25f;
        bool good=meanMs<budget*1.09f&&lateFraction<.05f;
        slow=bad?slow+1:0;steady=good?steady+1:0;
        if(now<nextChange)return false;
        if(slow>=3&&Tier>0)
        {
            Tier--;nextChange=now+12;nextUp=now+hold;hold=Math.Min(hold*4,960);slow=steady=0;
        }
        else if(steady>=5&&Tier<Ceiling&&now>=nextUp)
        {
            Tier++;nextChange=now+24;slow=steady=0;
        }
        return before!=Tier;
    }
    public static bool SelfTest()
    {
        var p=new MobilePerformancePolicy(2,2,0);
        if(p.Observe(4,30,.6f,false)||p.Observe(8,30,.6f,false))return false;
        if(!p.Observe(12,30,.6f,false)||p.Tier!=1)return false;
        // A brief quiet spell cannot immediately promote an overheating device.
        for(int t=16;t<=68;t+=4)if(p.Observe(t,33,.01f,false))return false;
        if(!p.Observe(72,33,.01f,false)||p.Tier!=2)return false;
        if(!p.Observe(76,16,.01f,true)||p.Tier!=0)return false;
        p.SetCeiling(1,80);
        if(p.Tier!=1)return false;
        for(int t=84;t<180;t+=4)if(p.Observe(t,33,0,false)||p.Tier>1)return false;
        p.SetCeiling(0,180);if(p.Tier!=0||p.Ceiling!=0)return false;
        // A device that holds 30 but not 60 FPS settles down within the hour.
        p=new MobilePerformancePolicy(2,1,0);int changes=0;
        for(int t=4;t<=3600;t+=4)if(p.Observe(t,p.Tier==2?24:33,p.Tier==2?.4f:0,false))changes++;
        if(changes>12)return false;
        p=new MobilePerformancePolicy(3,3,0);if(p.Tier!=3||p.Ceiling!=3||!p.Observe(4,16,0,true)||p.Tier!=0)return false;
        return true;
    }
}

// Mobile-only adaptive quality. Existing ring geometry, collision safety, loading and touch coordinates
// remain under CityStreamer/PeakPlayer. Effective tier never exceeds the user's selected graphics ceiling.
[DefaultExecutionOrder(600)]
public sealed class MobilePerformanceController : MonoBehaviour
{
    const string AdaptivePref="peak.adaptiveQuality";
    const float WindowSeconds=4;
    static readonly string[] TierNames={"Low","Medium","High","Ultra / Cinematic"};
    CityGame game;
    Action<int> apply;
    MobilePerformancePolicy policy;
    float sum, nextSample, lastFrameAt;
    int frames, late;
    volatile bool lowMemory;
    int ceiling;
    long memoryBudget;
    public bool Adaptive { get; private set; }
    public int EffectiveTier => policy==null?ceiling:policy.Tier;
    public float AverageFps { get; private set; }
    public float LateFraction { get; private set; }
    public long UnityAllocatedMB { get; private set; }
    public long MemoryBudgetMB => memoryBudget>>20;
    public int TargetFps => !PeakOptions.Limit30&&EffectiveTier>=2?60:30;
    public string Status => (Adaptive?"Adaptive":"Manual")+" · "+TierNames[EffectiveTier]+
        " · "+(AverageFps>0?AverageFps.ToString("0")+" FPS":"warming up")+
        " · "+UnityAllocatedMB+"/"+MemoryBudgetMB+" MB Unity memory"+(game&&game.City&&game.City.CinematicBudgetLimited?" · detail guard":"");
    public static bool PolicySelfTest()=>MobilePerformancePolicy.SelfTest();
    static bool DefaultAdaptive=>Application.isMobilePlatform;
    static bool StoredAdaptive=>PlayerPrefs.GetInt(AdaptivePref,DefaultAdaptive?1:0)!=0;
    public static int StartupTier(int selected)=>StoredAdaptive&&Application.isMobilePlatform?(selected==3?(SystemInfo.systemMemorySize>=6000?3:2):Mathf.Min(1,Mathf.Clamp(selected,0,3))):Mathf.Clamp(selected,0,3);

    public void Begin(CityGame owner,Action<int> applyEffective=null)
    {
        game=owner;apply=applyEffective??ApplyFallback;
        Adaptive=StoredAdaptive;ceiling=Mathf.Clamp(owner.Quality,0,3);
        float now=Time.realtimeSinceStartup;
        policy=new MobilePerformancePolicy(ceiling,Adaptive?StartupTier(ceiling):ceiling,now);
        // Unity tracked allocations are not total Android RSS. Conservative soft guard from installed RAM;
        // native OS low-memory notification is the authoritative emergency signal.
        int memoryMB=SystemInfo.systemMemorySize;
        UpdateMemoryBudget();
        Application.lowMemory+=OnLowMemory;
        ApplyTier();ResetWindow(now);
        Debug.Log("PeakPerf: initialized ceiling="+ceiling+" effective="+EffectiveTier+" adaptive="+Adaptive+" budgetMB="+MemoryBudgetMB+" deviceRAM="+memoryMB);
    }
    void UpdateMemoryBudget(){int ram=SystemInfo.systemMemorySize;memoryBudget=(long)(ceiling==3?Mathf.Clamp(ram>0?ram*.30f:1600,1100,2600):Mathf.Clamp(ram>0?ram*.22f:1300,900,1650))*1024*1024;}
    void OnDestroy(){Application.lowMemory-=OnLowMemory;}
    void OnLowMemory(){lowMemory=true;}
    void ApplyFallback(int tier)
    {
        if(!game)return;
        game.City.Quality=tier;game.Look.SetQuality(tier);game.Life.SetQuality(Mathf.Min(2,tier));game.Props?.SetQuality(Mathf.Min(2,tier));
    }
    void ApplyTier()
    {
        if(policy==null)return;
        apply(EffectiveTier);
        // Respect Android display refresh divisors. Both 60 and 120 Hz panels can pace at 30/60.
        // Keep gameplay physics/timeScale and screen resolution unchanged (touch remains pixel accurate).
        QualitySettings.vSyncCount=0;
        Application.targetFrameRate=TargetFps;
        // No graphics-API-specific queued-frame overrides; Android GLES and Vulkan use their own driver pacing.
    }
    public void SetCeiling(int selected)
    {
        ceiling=Mathf.Clamp(selected,0,3);UpdateMemoryBudget();memoryWindows=0;
        if(policy==null)return;
        float now=Time.realtimeSinceStartup;
        policy.SetCeiling(ceiling,now);
        ApplyTier();ResetWindow(now);
    }
    public void RefreshFrameCap(){if(policy!=null){ApplyTier();ResetWindow(Time.realtimeSinceStartup);}}
    public void SetAdaptive(bool enabled)
    {
        if(Adaptive==enabled)return;
        Adaptive=enabled;PlayerPrefs.SetInt(AdaptivePref,enabled?1:0);PlayerPrefs.Save();
        float now=Time.realtimeSinceStartup;
        policy=new MobilePerformancePolicy(ceiling,enabled?Mathf.Min(EffectiveTier,ceiling):ceiling,now);
        ApplyTier();ResetWindow(now);
    }
    void ResetWindow(float now){sum=0;frames=late=0;nextSample=now+WindowSeconds;lastFrameAt=now;}
    void OnApplicationPause(bool paused){ResetWindow(Time.realtimeSinceStartup);}
    void OnApplicationFocus(bool focus){ResetWindow(Time.realtimeSinceStartup);}
    void Update()
    {
        if(!game||!game.Ready||policy==null)return;
        float now=Time.realtimeSinceStartup;
        if(lowMemory)
        {
            lowMemory=false;
            if((Adaptive||ceiling==3)&&EffectiveTier!=0){policy.ForceLowest(now);ApplyTier();}
            else if(Adaptive||ceiling==3)policy.ForceLowest(now);
            Debug.LogWarning("PeakPerf: Android low-memory notification; effective tier="+EffectiveTier);
            ResetWindow(now);return;
        }
        // Exclude pause menus and focus loss. Cap a single stall to avoid a teleport dominating several windows.
        float dt=now-lastFrameAt;lastFrameAt=now;
        if(Time.timeScale<=0||!Application.isFocused){ResetWindow(now);return;}
        dt=Mathf.Min(dt,.5f);
        if(dt>0){sum+=dt;frames++;if(dt>1.5f/TargetFps)late++;}
        if(now<nextSample)return;
        if(frames>=4&&sum>0)
        {
            AverageFps=frames/sum;LateFraction=(float)late/frames;
            long bytes=Profiler.GetTotalAllocatedMemoryLong();UnityAllocatedMB=bytes>>20;
            // Require two consecutive over-budget windows before forcing lowest, except OS warning.
            bool over=bytes>memoryBudget;memoryWindows=over?memoryWindows+1:0;
            if(!Adaptive&&ceiling==3&&memoryWindows>=2&&EffectiveTier>0)
            {
                policy.ForceLowest(now);ApplyTier();Debug.LogWarning("PeakPerf: manual Ultra memory safety fallback to Low");
            }
            else if(Adaptive&&policy.Observe(now,sum/frames*1000,LateFraction,memoryWindows>=2,PeakOptions.Limit30?30:0))
            {
                ApplyTier();
                Debug.Log("PeakPerf: tier="+EffectiveTier+" target="+TargetFps+" observed="+AverageFps.ToString("0.0")+" FPS late="+LateFraction.ToString("0.00")+" memMB="+UnityAllocatedMB);
            }
        }
        ResetWindow(now);
    }
    int memoryWindows;
}
