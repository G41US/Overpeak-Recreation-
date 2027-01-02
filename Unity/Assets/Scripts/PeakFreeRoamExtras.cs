using System;
using System.Globalization;
using UnityEngine;

// Offline free-roam utilities: explicit save position, a non-story interactive
// control tutorial, and date-scoped daily challenges. No network/account required.
public sealed class PeakFreeRoamExtras : MonoBehaviour
{
    CityGame game;
    const string Key="peak.freeroam.";
    string day;float distance,saveAt;int incidents,courses,claimed,oldIncidents,oldCourses;
    int tutorial=-1;float tutorialHold;
    public bool TutorialActive=>tutorial>=0&&tutorial<5;
    public string TutorialText=>tutorial==0?"Hover: drag inside the left stick ring":tutorial==1?"Flight: drag the same stick up to the flying icon":tutorial==2?"Release the stick to return to hover":tutorial==3?"Hold the eye-beam button":tutorial==4?"Tap the minimap and set a waypoint":"";
    public float DailyFlightMetres=>distance;
    public int DailyIncidents=>incidents;
    public int DailyCourses=>courses;
    public const float FlightGoal=2000;
    public const int IncidentGoal=3,CourseGoal=1;
    public bool Saved=>PlayerPrefs.GetInt(Key+"hasSave",0)==1;
    public string SavedLocation=>Saved?"Last position available":"No save yet";
    public void Begin(CityGame owner){game=owner;LoadDate();oldIncidents=owner.Missions.Completed;oldCourses=owner.Challenges?owner.Challenges.TotalCompleted:0;saveAt=Time.unscaledTime+15;}
    static string Today()=>DateTime.Now.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    void LoadDate()
    {
        day=Today();bool same=PlayerPrefs.GetString(Key+"day","")==day;
        distance=same?Mathf.Clamp(PlayerPrefs.GetFloat(Key+"flight",0),0,FlightGoal):0;
        incidents=same?Mathf.Clamp(PlayerPrefs.GetInt(Key+"incidents",0),0,IncidentGoal):0;
        courses=same?Mathf.Clamp(PlayerPrefs.GetInt(Key+"courses",0),0,CourseGoal):0;
        claimed=same?PlayerPrefs.GetInt(Key+"claimed",0)&7:0;
        if(!same)PersistDaily();
    }
    void PersistDaily(){PlayerPrefs.SetString(Key+"day",day??Today());PlayerPrefs.SetFloat(Key+"flight",distance);PlayerPrefs.SetInt(Key+"incidents",incidents);PlayerPrefs.SetInt(Key+"courses",courses);PlayerPrefs.SetInt(Key+"claimed",claimed);PlayerPrefs.Save();}
    void Update()
    {
        if(!game||!game.Ready||!game.Player)return;
        if(day!=Today()){LoadDate();oldIncidents=game.Missions.Completed;oldCourses=game.Challenges?game.Challenges.TotalCompleted:0;}
        var p=game.Player;
        if(Time.timeScale>0&&p.Flying&&p.FlightEngaged)distance=Mathf.Min(FlightGoal,distance+Mathf.Clamp(p.Speed,0,150)*Mathf.Min(Time.deltaTime,.08f));
        int n=game.Missions.Completed, c=game.Challenges?game.Challenges.TotalCompleted:0;
        if(n>oldIncidents)incidents=Mathf.Min(IncidentGoal,incidents+n-oldIncidents);
        if(c>oldCourses)courses=Mathf.Min(CourseGoal,courses+c-oldCourses);oldIncidents=n;oldCourses=c;
        if(Time.unscaledTime>=saveAt){saveAt=Time.unscaledTime+15;PersistDaily();}
        if(!TutorialActive)return;
        bool done=tutorial==0?p.Flying&&!p.FlightEngaged&&p.Stick.magnitude>.3f&&p.Speed>.5f:tutorial==1?p.FlightEngaged&&p.StickExtended:tutorial==2?p.Flying&&!p.FlightEngaged&&p.Speed<2:tutorial==3?p.BeamActive:game.Waypoint.HasValue;
        tutorialHold=done?tutorialHold+Time.unscaledDeltaTime:0;
        if(tutorialHold>.35f){tutorial++;tutorialHold=0;if(!TutorialActive){PlayerPrefs.SetInt(Key+"tutorialDone",1);PlayerPrefs.Save();game.Say("Flight tutorial complete");}}
    }
    public void StartTutorial(){tutorial=0;tutorialHold=0;game.Say("Interactive flight tutorial started");}
    public void CancelTutorial(){tutorial=-1;tutorialHold=0;}
    public string DailyLabel(int goal)=>goal==0?"Fly 2 km":goal==1?"Complete 3 incidents":"Complete a flight course";
    public string DailyProgress(int goal)=>goal==0?Mathf.RoundToInt(distance)+" / 2000 m":goal==1?incidents+" / 3":courses+" / 1";
    public bool IsClaimed(int goal)=>goal>=0&&goal<3&&(claimed&(1<<goal))!=0;
    public bool CanClaim(int goal)=>goal>=0&&goal<3&&!IsClaimed(goal)&&(goal==0?distance>=FlightGoal:goal==1?incidents>=IncidentGoal:courses>=CourseGoal);
    public bool Claim(int goal){if(!CanClaim(goal)||!game.Patrol)return false;claimed|=1<<goal;game.Patrol.Reward(goal==2?60:40);PersistDaily();return true;}
    static bool Finite(Vector3 p)=>!(float.IsNaN(p.x)||float.IsInfinity(p.x)||float.IsNaN(p.y)||float.IsInfinity(p.y)||float.IsNaN(p.z)||float.IsInfinity(p.z));
    bool Valid(Vector3 p)=>Finite(p)&&game.MapArea.Contains(new Vector2(p.x,p.z))&&PeakFlightAltitude.ValidAltitude(p.y);
    public bool SavePosition(){if(!game||!game.Player)return false;var p=game.Player.transform.position;if(!Valid(p))return false;PlayerPrefs.SetFloat(Key+"x",p.x);PlayerPrefs.SetFloat(Key+"y",p.y);PlayerPrefs.SetFloat(Key+"z",p.z);PlayerPrefs.SetInt(Key+"hasSave",1);PlayerPrefs.Save();PersistDaily();return true;}
    public bool ResumeSaved(){if(!Saved||!game.Ready)return false;var p=new Vector3(PlayerPrefs.GetFloat(Key+"x"),PlayerPrefs.GetFloat(Key+"y"),PlayerPrefs.GetFloat(Key+"z"));if(!Valid(p))return false;game.Travel(p);return true;}
    void OnApplicationPause(bool paused){if(paused&&game&&game.Ready){SavePosition();PersistDaily();}}
    void OnApplicationQuit(){if(game&&game.Ready){SavePosition();PersistDaily();}}
}
