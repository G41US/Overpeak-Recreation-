using UnityEngine;

// A compact original mission director: objectives are attached to actual nearby city actors.
// This is independent of the existing repeatable drone patrol.
public sealed class SideMissionDirector : MonoBehaviour
{
    public enum MissionKind { Rescue, Pursuit, ClearDebris }
    public bool Active => target && target.isActiveAndEnabled;
    public MissionKind CurrentKind {get;private set;}
    public CityInteractable Target => target;
    public Vector3? Marker => !Active?(Vector3?)null:CurrentKind==MissionKind.Pursuit||!target.IsHeld?target.transform.position+Vector3.up*1.5f:safe+Vector3.up;
    public string Instruction
    {
        get
        {
            if(!Active)return "";
            switch(CurrentKind)
            {
                case MissionKind.Rescue:return target.IsHeld?"Carry the civilian to the safe zone":"Rescue: approach the civilian and use Lift";
                case MissionKind.Pursuit:return "Pursuit: stop the marked vehicle with Lift";
                default:return target.IsHeld?"Move the debris to the drop zone":"Clear debris: lift the marked obstruction";
            }
        }
    }
    public int Completed {get;private set;}
    public event System.Action<string> Said;
    CityGame game;CityInteractable target;Vector3 safe;float expires,nextIncident,lastSmoke;int sequence;
    public void Begin(CityGame g)
    {
        game=g;nextIncident=Time.time+12;Completed=PlayerPrefs.GetInt("PeakIncidentsCompleted",0);sequence=Completed;
    }
    void Update()
    {
        if(!game||!game.Ready||Time.deltaTime<=0)return;
        if(!target)
        {
            if(Time.time<nextIncident||game.Player.transform.position.y>85)return;nextIncident=Time.time+5;
            MissionKind kind=(MissionKind)(sequence%3);var p=game.Player.transform.position;
            var t=kind==MissionKind.Rescue?game.Life.TargetNear(CityInteractable.Kind.Person,p,8,85):
                kind==MissionKind.Pursuit?game.Life.TargetNear(CityInteractable.Kind.Vehicle,p,15,110,true):game.Props.TargetNear(p,12,80);
            if(!t)return;
            if(kind!=MissionKind.Pursuit&&!game.Life.SafeSpot(t.transform.position,out safe))return;
            StartMission(t,kind,safe);sequence++;return;
        }
        if(!target.isActiveAndEnabled||Time.time>expires||(target.transform.position-game.Player.transform.position).sqrMagnitude>500*500)
        {End(false);return;}
        if(CurrentKind==MissionKind.Rescue&&Time.time>=lastSmoke&&!target.IsHeld)
        {
            lastSmoke=Time.time+2.5f;game.IncidentFx.Burst(target.transform.position+Vector3.up*.1f,false);
        }
        Evaluate();
    }
    void StartMission(CityInteractable t,MissionKind kind,Vector3 drop)
    {
        target=t;CurrentKind=kind;safe=drop;target.Reserved=true;expires=Time.time+100;lastSmoke=0;
        Said?.Invoke(kind==MissionKind.Rescue?"Civilian needs help nearby":kind==MissionKind.Pursuit?"Runaway vehicle reported":"Street obstruction reported");
    }
    void Evaluate()
    {
        if(CurrentKind==MissionKind.Pursuit)
        {
            if(target.IsHeld){game.Player.ReleaseHeldAt(target,target.transform.position);End(true);}
            else if(target.Detached&&target.Speed<2)End(true);
            return;
        }
        if(CurrentKind==MissionKind.ClearDebris&&target.IsDamaged){End(true);return;}
        if(target.IsHeld)
        {
            var d=game.Player.transform.position-safe;
            if(new Vector2(d.x,d.z).sqrMagnitude<6*6&&Mathf.Abs(d.y)<6&&game.Player.ReleaseHeldAt(target,safe))End(true);
        }
    }
    void End(bool success)
    {
        if(target)target.Reserved=false;target=null;nextIncident=Time.time+(success?22:14);
        if(success){Completed++;PlayerPrefs.SetInt("PeakIncidentsCompleted",Completed);game.Patrol.Reward(25);Said?.Invoke("Incident resolved  +25 reputation");}
        else Said?.Invoke("Incident expired");
    }
#if PEAK_AUTOTEST
    public void TestBegin(CityInteractable t,MissionKind kind,Vector3 drop){if(target)target.Reserved=false;StartMission(t,kind,drop);}
    public void TestEvaluate(){if(Active)Evaluate();}
#endif
}
