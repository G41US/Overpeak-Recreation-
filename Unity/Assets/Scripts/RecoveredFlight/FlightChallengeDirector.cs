using System;
using UnityEngine;

// Original route order/count/shape recovered from level2 TraversalChallenge groups 01/02.
// Positions are translated/scaled above NYC, not asserted to be the original map.
public sealed class FlightChallengeDirector : MonoBehaviour
{
    [Serializable] sealed class Route {public string name,city;public int source,seconds,limit;public Vector3[] points;}
    [Serializable] sealed class RoutePack {public Route[] routes;}
    Route[] routes=Array.Empty<Route>();
    CityGame game;
    LineRenderer gate;
    Material gateMaterial;
    Vector3 previous;
    bool hasPrevious,started;
    float elapsed,lastTime;
    int routeIndex=-1;
    public int RouteCount=>routes.Length;
    public bool Active=>routeIndex>=0;
    public int TotalCompleted {get;private set;}
    public event Action<int> Completed;
    public int RouteIndex=>routeIndex;
    public int CurrentCheckpoint {get;private set;}
    public int CheckpointCount=>Active?routes[routeIndex].points.Length:0;
    public Vector3? NextCheckpoint=>Active?routes[routeIndex].points[CurrentCheckpoint]:(Vector3?)null;
    public float Elapsed=>Active?elapsed:lastTime;
    public float TimeRemaining=>Active?Mathf.Max(0,routes[routeIndex].limit-elapsed):0;
    public bool Timing=>Active&&started;
    public string Result {get;private set;}="";
    public const float GateRadius=20;
    public event Action<string> Said;
    public string RouteName(int index)=>Valid(index)?routes[index].name:"";
    public int RouteCheckpointCount(int index)=>Valid(index)?routes[index].points.Length:0;
    public float BestTime(int index)=>Valid(index)?PlayerPrefs.GetFloat("peak.flight.record."+routes[index].source,0):0;
    bool Valid(int i)=>i>=0&&i<routes.Length;

    public void Begin(CityGame owner)
    {
        game=owner;TotalCompleted=PlayerPrefs.GetInt("peak.flight.completed",0);
        var data=Resources.Load<TextAsset>("Challenges/FlightRoutes");
        if(!data)throw new InvalidOperationException("Missing recovered flight routes");
        routes=JsonUtility.FromJson<RoutePack>(data.text).routes;
        if(routes.Length!=35)throw new InvalidOperationException("Incomplete flight routes");
        var shader=Shader.Find("Sprites/Default");if(!shader)return;
        gateMaterial=new Material(shader);
        gate=new GameObject("Flight challenge gate").AddComponent<LineRenderer>();gate.transform.SetParent(transform,false);
        gate.useWorldSpace=true;gate.sharedMaterial=gateMaterial;gate.positionCount=64;gate.loop=true;gate.widthMultiplier=.85f;
        gate.startColor=gate.endColor=new Color(.25f,.9f,1,.92f);gate.enabled=false;
    }
    public bool StartRoute(int index)
    {
        if(!Valid(index)||!game||!game.Player)return false;
        if(Active)Cancel();
        routeIndex=index;CurrentCheckpoint=0;elapsed=lastTime=0;started=false;hasPrevious=false;
        Result="Fly through the first gate to start";Said?.Invoke(Result);ShowGate();return true;
    }
    public void Cancel(){if(!Active)return;Finish(false,"Flight challenge cancelled");}
    void Finish(bool success,string text)
    {
        if(success){
            float best=BestTime(routeIndex);
            if(best<=0||elapsed<best){PlayerPrefs.SetFloat("peak.flight.record."+routes[routeIndex].source,elapsed);text+=" • new record";}
            TotalCompleted++;PlayerPrefs.SetInt("peak.flight.completed",TotalCompleted);PlayerPrefs.Save();Completed?.Invoke(routeIndex);
        }
        lastTime=elapsed;routeIndex=-1;started=hasPrevious=false;CurrentCheckpoint=0;Result=text;
        if(gate)gate.enabled=false;Said?.Invoke(Result);
    }
    void Update(){if(Active&&game&&game.Player)Advance(game.Player.transform.position+Vector3.up,game.Player.Flying,Time.deltaTime);}
    void Advance(Vector3 now,bool airborne,float dt)
    {
        if(!Active)return;
        if(started){elapsed+=Mathf.Max(0,dt);if(elapsed>=routes[routeIndex].limit){Finish(false,"Time expired");return;}}
        if(!hasPrevious){previous=now;hasPrevious=true;}
        // Ignore teleport segments (fast travel/respawn); normal flight can't
        // move 150 metres during a single frame. Sweep catches turbo crossings.
        Vector3 from=(now-previous).sqrMagnitude<150*150?previous:now;
        previous=now;
        if(!airborne)return;
        Vector3 next=routes[routeIndex].points[CurrentCheckpoint];
        if(SegmentDistanceSquared(from,now,next)>GateRadius*GateRadius)return;
        if(!started){started=true;elapsed=0;Result="Flight challenge started";Said?.Invoke(Result);}
        CurrentCheckpoint++;
        if(CurrentCheckpoint>=CheckpointCount){Finish(true,"Flight challenge complete");return;}
        ShowGate();
    }
    public static float SegmentDistanceSquared(Vector3 from,Vector3 to,Vector3 point)
    {
        Vector3 d=to-from;float f=d.sqrMagnitude>.0001f?Mathf.Clamp01(Vector3.Dot(point-from,d)/d.sqrMagnitude):0;
        return (from+d*f-point).sqrMagnitude;
    }
    void ShowGate()
    {
        if(!gate||!Active)return;
        var p=routes[routeIndex].points;Vector3 center=p[CurrentCheckpoint];
        Vector3 axis=CurrentCheckpoint==0?p[1]-p[0]:p[CurrentCheckpoint]-p[CurrentCheckpoint-1];
        axis=axis.normalized;Vector3 right=Vector3.Cross(Vector3.up,axis).normalized;if(right.sqrMagnitude<.01f)right=Vector3.right;
        Vector3 up=Vector3.Cross(axis,right).normalized;
        for(int i=0;i<gate.positionCount;i++){float a=i*2*Mathf.PI/gate.positionCount;gate.SetPosition(i,center+(right*Mathf.Cos(a)+up*Mathf.Sin(a))*GateRadius);}
        gate.enabled=true;
    }
#if PEAK_AUTOTEST
    public void TestAdvance(Vector3 position,bool airborne,float seconds)=>Advance(position,airborne,seconds);
#endif
    void OnDestroy(){if(gateMaterial)Destroy(gateMaterial);}
}
