using System;
using System.Collections;
using System.Globalization;
using OverPeak.World;
using UnityEngine;

// Starts the game: opens New York, puts the hero over Times Square and ties the parts together.
public sealed class CityGame : MonoBehaviour
{
    public static CityGame Instance { get; private set; }
    public CityStreamer City { get; private set; }
    public PeakPlayer Player { get; private set; }
    public Patrol Patrol { get; private set; }
    public CityLife Life { get; private set; }
    public CityLook Look { get; private set; }
    public CityStreetProps Props { get; private set; }
    public CityIncidentEffects IncidentFx { get; private set; }
    public SideMissionDirector Missions { get; private set; }
    public FlightChallengeDirector Challenges {get;private set;}
    public PeakFreeRoamExtras Extras {get;private set;}
    public PeakLivingLandmarks LivingLandmarks {get;private set;}
    public void Say(string text)=>hud?.Say(text);
    public MobilePerformanceController Performance { get; private set; }
    public Rect MapArea { get; private set; } // world metres covered by the map picture
    public Vector3? Waypoint;
    public int Quality { get; private set; }
    public bool Ready { get; private set; }
    GameHud hud;

    void Awake(){Instance=this;Application.targetFrameRate=30;Time.timeScale=1;hud=new GameObject("Interface").AddComponent<GameHud>();hud.Begin(this);}

    IEnumerator Start()
    {
        IEnumerator start=Open();
        while(true)
        {
            bool more;try{more=start.MoveNext();}catch(Exception e){Debug.LogException(e);hud.Loading("New York could not be opened. Please reinstall the app.\n"+e.Message,0);yield break;}
            if(!more)break;yield return start.Current;
        }
    }
    static byte[] Bytes(string name){var t=Resources.Load<TextAsset>("NYC/"+name);if(!t)throw new InvalidOperationException("missing "+name);var b=t.bytes;Resources.UnloadAsset(t);return b;}
    IEnumerator Open()
    {
        hud.Loading("Opening New York",.05f);yield return null;yield return null;
        var n=Resources.Load<TextAsset>("NYC/map").text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        float F(int i)=>float.Parse(n[i],CultureInfo.InvariantCulture);MapArea=Rect.MinMaxRect(F(0),F(1),F(2),F(3));
        var pack=CityPack.Load(Bytes("city"),Resources.Load<TextAsset>("NYC/names").text);yield return null;
        Material M(string name)=>Resources.Load<Material>("NYC/Materials/"+name)??throw new InvalidOperationException("missing material "+name);
        City=CityStreamer.Create(pack,new CityMaterials{city=M("city"),ground=M("ground"),pavement=M("pavement"),grass=M("grass"),garden=M("garden"),water=M("water"),markings=M("markings"),trunk=M("trunk"),leaves=M("leaves"),metal=M("metal"),lampGlow=M("lampGlow"),landmark=M("landmark"),land=M("land")},Bytes("land"),Bytes("landmarks"));
        Life=new GameObject("City life").AddComponent<CityLife>();Life.Listen(City);
        Quality=Mathf.Clamp(PlayerPrefs.GetInt("PeakQualityV9",2),0,3);City.Quality=MobilePerformanceController.StartupTier(Quality);
        hud.Loading("Building Times Square",.25f);yield return null;
        // The city is built by worker threads, so the screen keeps moving while it loads.
        var start=new Vector3(0,40,0);float began=Time.realtimeSinceStartup;
        while(!City.IsSolid(start)||Time.realtimeSinceStartup-began<1.5f)
        {
            City.Tick(start,start,Vector3.forward,Vector3.zero);hud.Loading("Building Times Square",.25f+.6f*(1-Mathf.Exp(-(Time.realtimeSinceStartup-began)/6)));
            if(Time.realtimeSinceStartup-began>90)throw new TimeoutException("the streets did not load");yield return null;
        }
        Physics.SyncTransforms();while(start.y<400&&Physics.CheckSphere(start+Vector3.up,3))start.y+=10;
        var hero=new GameObject("Hero",typeof(CharacterController));Player=hero.AddComponent<PeakPlayer>();Player.city=City;Player.spawn=start;Player.lookSpeed=PlayerPrefs.GetFloat("peak.look",1);yield return null;
        var restored=RecoveredFlightHero.Attach(Player);if(!restored.Ready||hero.GetComponentInChildren<HeroBody>())throw new InvalidOperationException("Recovered player hero did not initialize");PeakWardrobe.Attach(hero);Look=new GameObject("Look").AddComponent<CityLook>();Look.Begin(Player,City);
        hero.AddComponent<LowAltitudeFlightEffects>();
        Life.player=Player;Life.Populate();LivingLandmarks=gameObject.AddComponent<PeakLivingLandmarks>();LivingLandmarks.Begin(this);Patrol=new GameObject("Patrol").AddComponent<Patrol>();Patrol.player=Player;
        IncidentFx=new GameObject("Street impact pool").AddComponent<CityIncidentEffects>();
        Props=new GameObject("Interactive street props").AddComponent<CityStreetProps>();Props.Begin(Life,Player);
        Missions=new GameObject("City incidents").AddComponent<SideMissionDirector>();Missions.Begin(this);
        Challenges=gameObject.AddComponent<FlightChallengeDirector>();Challenges.Begin(this);Challenges.Said+=hud.Say;Challenges.Completed+=_=>Patrol.Reward(10);
        Extras=gameObject.AddComponent<PeakFreeRoamExtras>();Extras.Begin(this);
        SetQuality(Quality);Look.RestoreTimeMode();
        Performance=gameObject.AddComponent<MobilePerformanceController>();Performance.Begin(this,ApplyEffectiveQuality);
        hud.Loading("Ready",1);yield return null;hud.Play();Ready=true;
#if !PEAK_AUTOTEST
        if(PeakOptions.ResumeLastLocation)Extras.ResumeSaved();
#endif
        Debug.Log("PeakStartup: READY "+City.Stats);
    }
    void Update()
    {
        if(!Ready)return;
        City.Tick(Player.transform.position,Player.View.transform.position,Player.View.transform.forward,Player.Velocity);
        if(Waypoint.HasValue){var d=Waypoint.Value-Player.transform.position;d.y=0;if(d.sqrMagnitude<30*30){Waypoint=null;hud.Say("You have arrived");}}
    }
    public void SetQuality(int q){Quality=Mathf.Clamp(q,0,3);PlayerPrefs.SetInt("PeakQualityV9",Quality);if(Performance)Performance.SetCeiling(Quality);else ApplyEffectiveQuality(Quality);}
    void ApplyEffectiveQuality(int q){City.Quality=q;Look.SetQuality(q);Life.SetQuality(Mathf.Min(q,2));Props?.SetQuality(Mathf.Min(q,2));}
    public void ApplyProgression(){if(Patrol)PeakProgression.SyncReputation(Patrol.Reputation);PlayerPrefs.Save();}
    public void SetNight(bool night){PlayerPrefs.SetInt("peak.night",night?1:0);Look.SetNight(night);}
    public void Travel(Vector3 place){if(!City.IsSolid(place))City.LoadNow(place,Vector3.forward,false);Player.MoveTo(place);}
    void OnApplicationPause(bool paused){if(!Ready||!paused)return;Patrol.Save();PlayerPrefs.Save();hud.OpenPause();}
}
