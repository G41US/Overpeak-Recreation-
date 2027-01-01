#if PEAK_AUTOTEST
using System.Collections;
using System.Diagnostics;
using System.IO;
using UnityEngine;

// Compiled only into the CI test player: visits viewpoints, opens the menus, saves pictures and measures the city loader.
public sealed class AutoTest : MonoBehaviour
{
    static readonly (string name,Vector3 at,float yaw,float pitch,bool fly,bool night,bool hud)[] Views=
    {
        ("01_times_square",new Vector3(0,40,0),25,6,true,false,true),("02_street",new Vector3(0,1,0),25,2,false,false,true),("03_empire_state",new Vector3(-250,230,-1450),150,8,true,false,false),
        ("04_midtown_from_park",new Vector3(900,170,1900),205,6,true,false,false),("05_central_park",new Vector3(900,420,900),20,28,true,false,false),("06_village",new Vector3(-1500,30,-2700),60,14,true,false,false),
        ("07_downtown",new Vector3(-2100,260,-6700),35,8,true,false,false),("08_brooklyn_bridge",new Vector3(-250,75,-6250),265,6,true,false,false),("09_liberty",new Vector3(-4750,70,-7350),215,2,true,false,false),
        ("10_brooklyn_rows",new Vector3(900,55,-9700),330,18,true,false,false),("11_queens",new Vector3(11800,45,-4200),60,20,true,false,false),("12_high",new Vector3(-900,800,-4200),28,24,true,false,false),
        ("13_night_midtown",new Vector3(-300,210,-900),60,10,true,true,false),("14_night_street",new Vector3(0,1,0),205,2,false,true,true),
    };
    CityGame game; PeakPlayer hero; string dir; double worst;
    [RuntimeInitializeOnLoadMethod] static void Begin()=>new GameObject("Auto test").AddComponent<AutoTest>();
    IEnumerator Shot(string name){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(dir,name+".png"));yield return null;yield return null;}
    static void Show(GameHud ui,bool on){foreach(var c in ui.GetComponentsInChildren<Canvas>())c.enabled=on;}
    static void Log(string s)=>UnityEngine.Debug.Log("PeakTest: "+s);
    IEnumerator Start()
    {
        dir=System.Environment.GetEnvironmentVariable("PEAK_SHOTS")??"shots";Directory.CreateDirectory(dir);UnityEngine.Debug.developerConsoleVisible=false;
        float began=Time.realtimeSinceStartup;while(!(game=CityGame.Instance)||!game.Ready){if(Time.realtimeSinceStartup-began>300){Log("FAILED to start");yield return Shot("00_failed");Application.Quit(1);yield break;}yield return null;}
        Log("started in "+(Time.realtimeSinceStartup-began)+"s");hero=game.Player;var recovered=hero.GetComponent<RecoveredFlightHero>();if(!recovered||!recovered.Ready||recovered.RigBoneCount!=65||recovered.TrackCount!=48||hero.GetComponentInChildren<HeroBody>()){Log("FAILED recovered hero rig");Application.Quit(1);yield break;}Time.captureDeltaTime=1/30f;game.SetQuality(2);
        var ui=game.GetComponentInChildren<GameHud>()??FindAnyObjectByType<GameHud>();
        yield return null;
        float u=hero.Unit/60f;
        if(u<=0||Mathf.Abs(hero.PadRect(PeakPlayer.Pad.Walk).width/u-250)>.01f||
           Mathf.Abs(hero.PadRect(PeakPlayer.Pad.Fly).width/u-62)>.01f||
           Mathf.Abs(hero.PadRect(PeakPlayer.Pad.Punch).width/u-100)>.01f||
           Mathf.Abs(hero.PadRect(PeakPlayer.Pad.Beam).width/u-55)>.01f||
           !Resources.Load<Texture2D>("RecoveredFlight/Controls/Button_Boost"))
        {Log("FAILED recovered touch controls");Application.Quit(1);yield break;}
        Log("recovered touch controls OK");
        if(RecoveredPedestrian.VariantCount!=11||game.Life.RecoveredPeople<11||game.Life.OriginalGaitPeople<10||game.Life.RecoveredVehicleVariants!=11)
        {Log("FAILED recovered city actor variants");Application.Quit(1);yield break;}
        Log("recovered actors OK: 11 vehicles, 11 civilian variants, "+game.Life.OriginalGaitPeople+" active original-gait rigs");
        foreach(var v in Views)
        {
            if(game.Look.Night!=v.night)game.SetNight(v.night);
            var clock=Stopwatch.StartNew();var at=v.at;
            if(!v.fly){float best=1e9f;foreach(var l in game.Life.lanes){var m=(l.a+l.b)*.5f;if(m.sqrMagnitude<best&&m.y<.5f&&!Physics.CheckSphere(m+Vector3.up*1.5f,.6f)){best=m.sqrMagnitude;at=m+Vector3.up*.3f;}}}
            game.Travel(at);hero.TestPose(v.yaw,v.pitch,v.fly,Vector2.zero,false);long load=clock.ElapsedMilliseconds;
            for(int i=0;i<22;i++)yield return null;
            Show(ui,v.hud);
            yield return Shot(v.name);Log(v.name+" load="+load+"ms at "+hero.transform.position+" street="+game.City.StreetName(hero.transform.position)+" cars="+game.Life.Cars+" people="+game.Life.People+" | "+game.City.Stats);
        }
        Show(ui,true);game.SetNight(false);
        // The hero himself, in every kind of movement.
        foreach(var (name,stick,turbo) in new[]{("15_hover",Vector2.zero,false),("16_cruise",Vector2.up,false),("17_turbo",Vector2.up,true),("18_strafe",new Vector2(1,.4f),false)})
        {
            game.Travel(new Vector3(-1900,150,-5200));hero.TestPose(28,4,true,stick,turbo);for(int i=0;i<30;i++)yield return null;
            Log("recovered "+name+" state="+recovered.CurrentState+" clip="+recovered.CurrentClip);
            string expected=turbo?"turbo":stick.sqrMagnitude<.01f?"hover":"flight";
            if(recovered.CurrentState!=expected){Log("FAILED expected "+expected);yield return Shot(name+"_failed");Application.Quit(1);yield break;}
            yield return Shot(name);Show(ui,false);hero.TestSide=true;yield return null;yield return Shot(name+"_side");hero.TestSide=false;Show(ui,true);
        }
        var fx=hero.GetComponent<FlightEffects>();
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(28,4,true,Vector2.left,false);
        for(int i=0;i<35;i++)yield return null;float leftBank=recovered.Bank;
        if(recovered.DirectionalBlend.x>-.75f||leftBank<8||!fx||!fx.WindTrailActive){Log("FAILED left directional flight");Application.Quit(1);yield break;}
        yield return Shot("21_left_bank");hero.TestPose(28,4,true,Vector2.right,false);
        for(int i=0;i<45;i++)yield return null;
        if(recovered.DirectionalBlend.x<.75f||recovered.Bank>-8||recovered.Glide<=0){Log("FAILED right directional flight");Application.Quit(1);yield break;}
        yield return Shot("22_right_bank");hero.TestPose(28,4,true,Vector2.up,true);
        for(int i=0;i<40;i++)yield return null;
        if(!fx.TurboTrailActive||fx.ActiveTrailParticleCount>200){Log("FAILED bounded turbo effects");Application.Quit(1);yield break;}
        yield return Shot("23_turbo_trails");Log("directional flight and effects OK");
        game.Travel(new Vector3(0,1,0));hero.TestPose(25,4,false,Vector2.up,false);for(int i=0;i<18;i++)yield return null;hero.TestSide=true;yield return null;yield return Shot("19_run");hero.TestSide=false;hero.TestPose(25,4,true,Vector2.zero,false);
        // Real entry point checks for held, released, physically damaged and mission actors.
        var dummy=GameObject.CreatePrimitive(PrimitiveType.Cube);dummy.name="CI test vehicle";dummy.transform.position=hero.transform.position+Vector3.forward*4+Vector3.up;
        var actor=CityInteractable.Attach(dummy,CityInteractable.Kind.Vehicle,dummy.GetComponent<Collider>(),"Test vehicle");
        int completed=game.Missions.Completed;
        game.Missions.TestBegin(actor,SideMissionDirector.MissionKind.Pursuit,hero.transform.position);
        if(!hero.TestHold(actor)||!actor.IsHeld||!actor.Detached){Log("FAILED lift vehicle");Application.Quit(1);yield break;}
        game.Missions.TestEvaluate();
        if(actor.IsHeld||hero.Holding||game.Missions.Completed!=completed+1||!actor.Detached){Log("FAILED pursuit objective");Application.Quit(1);yield break;}
        Destroy(dummy);
        var prop=GameObject.CreatePrimitive(PrimitiveType.Cube);prop.transform.position=hero.transform.position+Vector3.right*3;
        var debris=CityInteractable.Attach(prop,CityInteractable.Kind.Prop,prop.GetComponent<Collider>(),"Test debris");
        game.Missions.TestBegin(debris,SideMissionDirector.MissionKind.ClearDebris,hero.transform.position);
        debris.Impact(80,Vector3.forward);game.Missions.TestEvaluate();
        if(!debris.IsDamaged||!debris.Detached||game.Missions.Completed!=completed+2){Log("FAILED prop destruction / debris objective");Application.Quit(1);yield break;}
        Destroy(prop);
        var person=GameObject.CreatePrimitive(PrimitiveType.Capsule);person.transform.position=hero.transform.position+Vector3.left*3;
        var civilian=CityInteractable.Attach(person,CityInteractable.Kind.Person,person.GetComponent<Collider>(),"Test rescue");
        game.Missions.TestBegin(civilian,SideMissionDirector.MissionKind.Rescue,hero.transform.position);
        if(!hero.TestHold(civilian)){Log("FAILED lift civilian");Application.Quit(1);yield break;}
        game.Missions.TestEvaluate();
        if(civilian.IsHeld||hero.Holding||game.Missions.Completed!=completed+3){Log("FAILED rescue objective");Application.Quit(1);yield break;}
        Destroy(person);Log("interactive lift, prop break and rescue/pursuit/debris mission tests OK");
        ui.OpenPause();yield return Shot("30_pause");ui.OpenSettings();yield return Shot("31_settings");game.Waypoint=new Vector3(-4700,0,-7700);ui.OpenMap();yield return Shot("32_map");ui.Close();game.Waypoint=null;
        // Full speed down Manhattan, then a sudden turn back.
        game.Travel(new Vector3(-2300,170,-7000));int soft=0,shot=0;
        for(int i=0;i<160;i++)
        {
            hero.TestPose(i<80?29:209,0,true,Vector2.up,true);if(!game.City.IsSolid(hero.transform.position))soft++;
            var t=Stopwatch.StartNew();game.City.Tick(hero.transform.position,hero.View.transform.position,hero.View.transform.forward,hero.Velocity);if(i>5)worst=System.Math.Max(worst,t.Elapsed.TotalMilliseconds);
            if(i%40==39){yield return Shot("20_flight_"+shot++);Log("flight "+i+" at "+hero.transform.position+" speed="+hero.Speed+" soft="+soft+" worstTick="+worst+"ms | "+game.City.Stats);}
            yield return null;
        }
        Log("DONE soft="+soft+" worstTick="+worst+"ms managedMB="+System.GC.GetTotalMemory(false)/1048576);Application.Quit();
    }
}
#endif
