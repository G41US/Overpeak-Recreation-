#if PEAK_AUTOTEST
using System.Collections;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using OverPeak.World;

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
    // The hero alone, filmed from every side; a second test run does this so neither takes an hour.
    IEnumerator HeroScenes(GameHud ui,RecoveredFlightHero recovered)
    {
        // On the ground, in a sunny street: standing from all sides, close up, walking, running, a hard landing and a camera turn.
        Show(ui,false);Vector3 road=hero.transform.position;{float best=1e9f;foreach(var l in game.Life.lanes){var m=(l.a+l.b)*.5f;if(m.sqrMagnitude<best&&m.y<.5f&&!Physics.CheckSphere(m+Vector3.up*1.5f,.6f)&&!Physics.Raycast(m+Vector3.up*2,-RenderSettings.sun.transform.forward,400)){best=m.sqrMagnitude;road=m;}}}
        IEnumerator Look(string name,float angle,float range,float aim){hero.TestSide=true;hero.TestAngle=angle;hero.TestRange=range;hero.TestAim=aim;yield return null;yield return null;yield return Shot(name);}
        game.Travel(road+Vector3.up*.3f);hero.TestPose(25,4,false,Vector2.zero,false);for(int i=0;i<60;i++)yield return null;
        Log("standing state="+recovered.CurrentState+" gap="+recovered.SoleGap);
        foreach(float angle in new[]{0f,60f,120f,180f,240f,300f})yield return Look("41_stand_"+angle,angle,3.4f,1);
        yield return Look("42_face",20,1.1f,1.68f);yield return Look("42_face_side",80,1.1f,1.68f);yield return Look("42_back_of_head",165,1.3f,1.7f);yield return Look("42_chest",-25,1.7f,1.35f);
        foreach(var (name,stick) in new[]{("43_walk",new Vector2(0,.45f)),("44_run",Vector2.up)})
        {
            game.Travel(road+Vector3.up*.3f);hero.TestPose(25,4,false,stick,false);for(int i=0;i<35;i++)yield return null;
            for(int i=0;i<4;i++){yield return Look(name+"_"+i,i<3?100:160,3.6f,1);Log(name+" state="+recovered.CurrentState+" speed="+hero.Speed+" gap="+recovered.SoleGap);yield return null;yield return null;}
        }
        // Sample actual recovered sprint cycles, stance corrections and source
        // arm swing instead of assuming that selecting the clip means it looks right.
        bool leftStance=false,rightStance=false,aerial=false;float rawDrift=0,plantedDrift=0,maxCorrection=0;
        Vector2 armMin=new Vector2(float.MaxValue,float.MaxValue),armMax=-armMin;
        int stepsBefore=PeakFoley.Instance?PeakFoley.Instance.FootstepCount:0;
        for(int i=0;i<24;i++){
            yield return null;var arms=recovered.TestGaitArmSwing();armMin=Vector2.Min(armMin,arms);armMax=Vector2.Max(armMax,arms);
            leftStance|=recovered.GaitSupportSide==0;rightStance|=recovered.GaitSupportSide==1;aerial|=recovered.GaitAerialClearance>.018f;
            rawDrift+=recovered.GaitUncorrectedDrift;plantedDrift+=recovered.GaitPlantedDrift;maxCorrection=Mathf.Max(maxCorrection,recovered.GaitFootCorrection);
            if(recovered.CurrentClip!=1729||recovered.GaitRootLean>25||recovered.SoleGap<-.035f||recovered.SoleGap>.18f){Log("FAILED running pose/contact clip="+recovered.CurrentClip+" lean="+recovered.GaitRootLean+" sole="+recovered.SoleGap);Application.Quit(1);yield break;}
        }
        if(!leftStance||!rightStance||!aerial||maxCorrection<.01f||maxCorrection>.221f||rawDrift<.02f||plantedDrift>=rawDrift*.9f||Mathf.Min((armMax-armMin).x,(armMax-armMin).y)<.20f
            ||recovered.AnimationDuration<.55f||recovered.AnimationDuration>.60f||recovered.GaitPlaybackRate<1.15f||!PeakFoley.Instance||PeakFoley.Instance.FootstepCount<=stepsBefore){
            Log("FAILED sprint gait period="+recovered.AnimationDuration+" pace="+recovered.GaitPlaybackRate+" stance="+leftStance+"/"+rightStance+" aerial="+aerial+" drift="+plantedDrift+"/"+rawDrift+" arm="+(armMax-armMin));Application.Quit(1);yield break;
        }
        yield return Look("44_run_footplant",85,3.3f,.95f);
        hero.TestPose(25,4,false,new Vector2(0,.45f),false);for(int i=0;i<14;i++)yield return null;
        if(recovered.CurrentClip!=1888||recovered.SoleGap<-.035f){Log("FAILED run to walk transition "+recovered.CurrentState);Application.Quit(1);yield break;}
        hero.TestPose(25,4,false,Vector2.up,false);for(int i=0;i<14;i++)yield return null;
        if(recovered.CurrentClip!=1729){Log("FAILED walk to run transition "+recovered.CurrentState);Application.Quit(1);yield break;}
        Log("recovered sprint cadence posture footplant and walk transition OK");
        var feel=hero.GetComponent<FlightEffects>();
        if(!feel||!PeakFlightResponse.PolicySelfTest()){Log("FAILED flight response policy");Application.Quit(1);yield break;}
        int landingBefore=feel.LandingImpactCount;
        game.Travel(road+Vector3.up*45);hero.TestPose(25,4,false,Vector2.zero,false);int wait=0;while(!recovered.CurrentState.EndsWith("land")&&wait++<200){if(wait==40)yield return Look("45_fall",100,3.8f,1);yield return null;}
        if(wait>=200||feel.LandingImpactCount!=landingBefore+1||feel.LastLandingImpactSpeed<15||feel.LandingDustParticles<=0||feel.LandingDustParticles>100||feel.ShakeAmount<.4f){
            Log("FAILED real landing feedback speed="+feel.LastLandingImpactSpeed+" dust="+feel.LandingDustParticles+" shake="+feel.ShakeAmount);Application.Quit(1);yield break;
        }
        yield return Look("45_landing_dust",100,3.8f,.8f);
        for(int i=0;i<9;i++){yield return Look("45_land_"+i,i%3==0?100:i%3==1?25:170,3.6f,.8f);Log("land "+i+" state="+recovered.CurrentState+" gap="+recovered.SoleGap);yield return null;yield return null;yield return null;}
        if(feel.LandingImpactCount!=landingBefore+1||feel.ShakeAmount>.12f){Log("FAILED repeated landing dust/shake");Application.Quit(1);yield break;}
        Log("measured landing impact and bounded dust shake OK");
        hero.TestSide=false;game.Travel(road+Vector3.up*.3f);hero.TestPose(25,4,false,Vector2.zero,false);for(int i=0;i<40;i++)yield return null;
        foreach(float turn in new[]{25f,115f,205f,295f}){hero.TestOrbit(turn,8);for(int i=0;i<12;i++)yield return null;yield return Shot("46_orbit_"+turn);}
        Log("orbit hero="+hero.Yaw+" camera="+hero.LookYaw);if(Mathf.Abs(Mathf.DeltaAngle(hero.Yaw,25))>1){Log("FAILED the hero turned with the camera");Application.Quit(1);yield break;}
        game.Travel(new Vector3(-1900,150,-5200));hero.TestPose(28,4,true,Vector2.zero,false);for(int i=0;i<40;i++)yield return null;hero.TestOrbit(190,2);for(int i=0;i<12;i++)yield return null;yield return Shot("47_hover_orbit");
        float cruiseRate=0,cruiseWake=0;
        foreach(var (name,stick,turbo) in new[]{("48_cruise",Vector2.up,false),("48_turbo",Vector2.up,true)}){
            game.Travel(new Vector3(-1900,190,-5200));hero.TestPose(28,0,true,stick,turbo);
            float firstReady=-1,previous=0;bool monotonic=true;
            for(int i=0;i<40;i++){yield return null;float v=hero.Speed;if(hero.FlightLaunchReady&&firstReady<0)firstReady=v;if(v<previous-.35f)monotonic=false;previous=v;}
            if(firstReady<0||firstReady>35||!monotonic||hero.Speed<(turbo?SonicBoomGate.EnterSpeed:25)||!feel.WindTrailActive||!recovered.TestBoundedMovingCape()
                ||(turbo&&(!feel.TurboTrailActive||feel.WindTrailRate<cruiseRate+15||recovered.CapeWakeStrength<cruiseWake+2))){
                Log("FAILED speed feedback first="+firstReady+" speed="+hero.Speed+" wind="+feel.WindTrailRate+" wake="+recovered.CapeWakeStrength);Application.Quit(1);yield break;
            }
            if(!turbo){cruiseRate=feel.WindTrailRate;cruiseWake=recovered.CapeWakeStrength;}
            yield return Look(name+"_back",150,3.6f,1);yield return Look(name+"_top",200,3.6f,1.9f);yield return Look(name+"_front",40,3.6f,1);hero.TestSide=false;
        }
        hero.TestPose(28,0,true,Vector2.zero,false);yield return null;
        if(hero.Speed<=PeakPlayer.HoverSpeed){Log("FAILED braking snapped to hover");Application.Quit(1);yield break;}
        for(int i=0;i<30;i++)yield return null;
        if(hero.Speed>1||feel.WindTrailActive||feel.TurboTrailActive||recovered.CapeWakeStrength>cruiseWake*.25f){Log("FAILED smooth brake settling");Application.Quit(1);yield break;}
        Log("eased flight speed and progressive wind cape OK");
        hero.TestAngle=115;game.SetNight(true);game.Travel(road+Vector3.up*.3f);hero.TestPose(25,4,false,Vector2.zero,false);for(int i=0;i<50;i++)yield return null;yield return Look("49_night_front",25,3.2f,1);yield return Look("49_night_back",200,3.2f,1);hero.TestSide=false;game.SetNight(false);

        // His other suits keep the same quality.
        var wardrobe=hero.GetComponent<PeakWardrobe>();game.Travel(road+Vector3.up*.3f);hero.TestPose(25,4,false,Vector2.zero,false);for(int i=0;i<40;i++)yield return null;
        foreach(int suit in new[]{1,3,5,8}){wardrobe.PreviewSuit(suit);yield return Look("50_suit_"+suit,suit%2==0?200:25,3.2f,1);}wardrobe.CancelPreview();
        foreach(bool charged in new[]{false,true}){hero.TestMelee(charged);for(int i=0;i<4;i++){for(int k=0;k<5;k++)yield return null;yield return Look("51_punch_"+(charged?"charged_":"")+i,100,3.6f,1);}for(int i=0;i<30;i++)yield return null;}
        hero.TestSide=false;
        yield return PeakCinematicTakeoff.RuntimeTest(game,hero,recovered,road,Shot);
    }
    // Runs separately from city/hero rendering tests; actual in-game camera and peaceful patrol behavior.
    IEnumerator QualityScenes(GameHud ui)
    {
        int prior=hero.CameraDistancePreset;var patrol=game.Patrol;
        float ground=PeakCameraFraming.Target(false,false,0,1).Distance,hover=PeakCameraFraming.Target(true,false,0,1).Distance;
        float cruise=PeakCameraFraming.Target(true,false,40,1).Distance,turbo=PeakCameraFraming.Target(true,true,100,1).Distance;
        if(!(ground<hover&&hover<cruise&&cruise<turbo)){Log("FAILED camera speed profiles");Application.Quit(1);yield break;}
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(0,0,true,Vector2.zero,false);hero.TestSide=false;
        float last=0;
        for(int preset=0;preset<3;preset++)
        {
            hero.SetCameraDistancePreset(preset);for(int i=0;i<40;i++)yield return null;
            float actual=hero.CameraActualDistance;
            var viewport=hero.View.WorldToViewportPoint(hero.transform.position+Vector3.up*1.0f);
            if(hero.CameraDistancePreset!=preset||PlayerPrefs.GetInt(PeakCameraFraming.PreferenceKey,-1)!=preset||hero.CameraObstructed||Mathf.Abs(actual-hero.CameraDesiredDistance)>.25f||actual<=last+.5f||Mathf.Abs(hero.View.fieldOfView-hero.CameraTargetFov)>1f||viewport.z<=0||viewport.x<.2f||viewport.x>.8f||viewport.y<.1f||viewport.y>.9f){Log("FAILED camera preset "+preset+" actual="+actual+" desired="+hero.CameraDesiredDistance+" viewport="+viewport);Application.Quit(1);yield break;}
            last=actual;yield return Shot("60_camera_"+hero.CameraDistanceLabel.ToLowerInvariant());
        }
        // A real blocking wall exercises the inherited collision resolver.
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Camera test wall";wall.transform.position=hero.transform.position+Vector3.up*1.65f-Vector3.forward*2;wall.transform.localScale=new Vector3(9,8,.5f);Physics.SyncTransforms();
        for(int i=0;i<5;i++)yield return null;
        if(!hero.CameraObstructed||hero.CameraActualDistance>3){Log("FAILED camera collision tuck");Application.Quit(1);yield break;}
        yield return Shot("61_camera_obstruction");Destroy(wall);
        hero.SetCameraDistancePreset(prior);for(int i=0;i<50;i++)yield return null;
        if(hero.CameraObstructed||Mathf.Abs(hero.CameraActualDistance-hero.CameraDesiredDistance)>.25f){Log("FAILED camera collision recovery");Application.Quit(1);yield break;}
        Log("camera framing presets OK");
        // Run the actual high-speed flight camera, not a stationary pose/fake camera.
        var cinematicFx=hero.GetComponent<FlightEffects>();
        if(!cinematicFx||!PeakCameraFraming.CinematicSelfTest()){Log("FAILED cinematic camera tuning bounds");Application.Quit(1);yield break;}
        float previousMotion=cinematicFx.MotionEffectsStrength;cinematicFx.MotionEffectsStrength=1;
        hero.SetCameraDistancePreset(1);game.Travel(new Vector3(-1900,650,-5200));
        hero.TestPose(25,0,true,Vector2.up,true);
        for(int i=0;i<55;i++)yield return null;
        float cinemaDistance=hero.CameraActualDistance,cinemaFov=hero.View.fieldOfView;
        if(hero.Speed<90||hero.CameraObstructed||hero.CameraDesiredDistance<7.9f||
           Mathf.Abs(hero.CameraActualDistance-hero.CameraDesiredDistance)>.5f||cinematicFx.CinematicSpeedShake<.45f||
           cinematicFx.CinematicSpeedShake>.85f||Mathf.Abs(Mathf.DeltaAngle(hero.LookYaw,25))>.1f)
        {Log("FAILED live cinematic pullback speed="+hero.Speed+" actual="+cinemaDistance+" desired="+hero.CameraDesiredDistance+" shake="+cinematicFx.CinematicSpeedShake);Application.Quit(1);yield break;}
        yield return Shot("60b_cinematic_supersonic");
        // The existing Camera shake setting turns off the additional pullback,
        // any sustained bank and vibration, while retaining the ordinary preset.
        cinematicFx.MotionEffectsStrength=0;
        for(int i=0;i<40;i++)yield return null;
        if(hero.CameraObstructed||hero.Speed<84||hero.CameraActualDistance>=cinemaDistance-1.1f||
           hero.View.fieldOfView>cinemaFov-2f||cinematicFx.CinematicSpeedShake!=0||cinematicFx.CameraRoll!=0)
        {Log("FAILED reduced-motion flight camera");Application.Quit(1);yield break;}
        cinematicFx.MotionEffectsStrength=1;hero.TestPose(25,0,true,new Vector2(.6f,.8f),true);
        float bankPeak=0;for(int i=0;i<24;i++){yield return null;bankPeak=Mathf.Max(bankPeak,Mathf.Abs(cinematicFx.CameraRoll));}
        if(bankPeak<.65f||bankPeak>6.01f||Mathf.Abs(Mathf.DeltaAngle(hero.LookYaw,25))>.1f)
        {Log("FAILED cinematic bank "+bankPeak);Application.Quit(1);yield break;}
        yield return Shot("60c_cinematic_banked_turn");
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(0,0,true,Vector2.zero,false);
        for(int i=0;i<35;i++)yield return null;
        if(cinematicFx.CinematicSpeedShake>.01f||Mathf.Abs(cinematicFx.CameraRoll)>.1f||hero.CameraObstructed||
           Mathf.Abs(hero.CameraActualDistance-PeakCameraFraming.Target(true,false,0,1).Distance)>.3f)
        {Log("FAILED cinematic hover/travel camera reset");Application.Quit(1);yield break;}
        cinematicFx.MotionEffectsStrength=previousMotion;hero.SetCameraDistancePreset(prior);
        Log("cinematic flight pullback, turn bank, sonic vibration and reduced motion OK");
        // More than five virtual seconds have already elapsed, including the old Patrol spawn threshold.
        if(!patrol.FreeRoamQuiet||patrol.HostileShotCount!=0||patrol.Shield!=patrol.MaxShield){Log("FAILED ambient enemy or shot in free roam");Application.Quit(1);yield break;}
        if(!patrol.StartBossEncounter()){Log("FAILED opt-in boss");Application.Quit(1);yield break;}
        for(int i=0;i<90&&!patrol.Drone;i++)yield return null;
        if(!patrol.BossActive||!patrol.Drone||!patrol.Drone.IsBoss){Log("FAILED opt-in boss spawn");Application.Quit(1);yield break;}
        patrol.CancelBossEncounter();int shots=patrol.HostileShotCount;
        for(int i=0;i<100;i++)yield return null;
        if(!patrol.FreeRoamQuiet||patrol.HostileShotCount!=shots||patrol.Shield!=patrol.MaxShield){Log("FAILED enemy returned after challenge cancel");Application.Quit(1);yield break;}
        Log("peaceful free roam OK");
        // Exercise actual settings and expanded-map UI click/pan/zoom, not only math helpers.
        ui.OpenSettings();yield return null;
        Button distanceButton=null;foreach(var b in ui.GetComponentsInChildren<Button>())if(b.name=="Camera distance")distanceButton=b;
        int before=hero.CameraDistancePreset;if(!distanceButton){Log("FAILED camera settings control");Application.Quit(1);yield break;}
        distanceButton.onClick.Invoke();if(hero.CameraDistancePreset!=(before+1)%3){Log("FAILED camera settings button");Application.Quit(1);yield break;}
        hero.SetCameraDistancePreset(prior);ui.Close();yield return null;
        game.Travel(new Vector3(0,20,0));hero.TestPose(25,4,true,Vector2.zero,false);for(int i=0;i<12;i++)yield return null;
        var area=game.MapArea;var uv=PeakMapProjection.ToUV(area,hero.transform.position);var world=PeakMapProjection.ToWorld(area,uv);
        if(Vector2.Distance(new Vector2(world.x,world.z),new Vector2(hero.transform.position.x,hero.transform.position.z))>.05f||PeakMapProjection.MetresAcross(500,100)<=PeakMapProjection.MetresAcross(1,0)){Log("FAILED map projection/scale");Application.Quit(1);yield break;}
        game.Waypoint=null;ui.OpenMap();yield return null;Canvas.ForceUpdateCanvases();
        var input=ui.GetComponentInChildren<PeakMapViewport>();if(!input){Log("FAILED expanded map input");Application.Quit(1);yield break;}
        var rect=(RectTransform)input.transform;var raw=rect.GetComponent<RawImage>();if(!raw||!raw.texture||raw.uvRect.width<=0){Log("FAILED real expanded map raster");Application.Quit(1);yield break;}
        Vector2 ScreenAt(Vector2 n)=>RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(new Vector3(rect.rect.xMin+n.x*rect.rect.width,rect.rect.yMin+n.y*rect.rect.height,0)));
        var pointer=new PointerEventData(EventSystem.current);var chosen=new Vector2(.72f,.36f);pointer.position=ScreenAt(chosen);
        var expected=PeakMapProjection.ToWorld(area,raw.uvRect.position+chosen*raw.uvRect.width);input.OnPointerClick(pointer);
        if(!game.Waypoint.HasValue||Vector3.Distance(expected,game.Waypoint.Value)>1){Log("FAILED map tap waypoint");Application.Quit(1);yield break;}
        var pin=game.Waypoint.Value;var oldView=raw.uvRect;pointer.position=ScreenAt(new Vector2(.5f,.5f));input.OnBeginDrag(pointer);pointer.position=ScreenAt(new Vector2(.64f,.58f));input.OnDrag(pointer);input.OnEndDrag(pointer);input.OnPointerClick(pointer);
        if(!game.Waypoint.HasValue||Vector3.Distance(pin,game.Waypoint.Value)>.01f||Vector2.Distance(raw.uvRect.position,oldView.position)<.001f){Log("FAILED map drag/waypoint separation");Application.Quit(1);yield break;}
        float span=raw.uvRect.width;pointer.scrollDelta=new Vector2(0,1);input.OnScroll(pointer);
        if(raw.uvRect.width>=span||raw.uvRect.xMin<0||raw.uvRect.yMin<0||raw.uvRect.xMax>1.0001f||raw.uvRect.yMax>1.0001f){Log("FAILED map zoom/edge bounds");Application.Quit(1);yield break;}
        yield return Shot("62_expanded_map");ui.Close();yield return null;
        if(!game.Waypoint.HasValue||Vector3.Distance(pin,game.Waypoint.Value)>.01f){Log("FAILED minimap waypoint retained");Application.Quit(1);yield break;}
        yield return Shot("63_minimap_waypoint");game.Waypoint=null;Log("minimap navigation OK");
        // The same game input classifier and joystick path are exercised through the test pointer.
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(0,-20,true,Vector2.zero,false);hero.TestSide=false;
        var recovered=hero.GetComponent<RecoveredFlightHero>();for(int i=0;i<12;i++)yield return null;
        var centre=hero.PadRect(PeakPlayer.Pad.Walk).center;float radius=hero.JoystickRadius;
        var target=hero.PadRect(PeakPlayer.Pad.Boost).center;
        if(radius<=0||Vector2.Distance(centre,target)<radius*1.2f){Log("FAILED joystick extension layout");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(centre,true);yield return null;
        hero.TestJoystickPointer(centre+Vector2.right*radius*.72f,true);for(int i=0;i<30;i++)yield return null;
        if(!hero.Flying||hero.FlightEngaged||hero.StickExtended||recovered.CurrentState!="hover"||hero.Velocity.x<.5f||Mathf.Abs(hero.Velocity.y)>.15f||hero.Speed>PeakPlayer.HoverSpeed*1.5f){Log("FAILED directional hover "+recovered.CurrentState+" speed="+hero.Speed+" vel="+hero.Velocity);Application.Quit(1);yield break;}
        if(!ui.TestCleanJoystickArt(false,false)){Log("FAILED clean joystick art on hover");Application.Quit(1);yield break;}
        yield return Shot("64_directional_hover");
        hero.TestJoystickPointer(centre+Vector2.down*radius*.95f,true);for(int i=0;i<16;i++)yield return null;
        if(hero.FlightEngaged||hero.StickExtended||recovered.CurrentState!="hover"){Log("FAILED ring edge must stay hovering");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(centre+Vector2.right*Vector2.Distance(target,centre)*1.1f,true);for(int i=0;i<12;i++)yield return null;
        if(hero.FlightEngaged||hero.StickExtended){Log("FAILED side extension must not activate flight");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(target,true);for(int i=0;i<30;i++)yield return null;
        if(!hero.FlightEngaged||!hero.StickExtended||recovered.CurrentState!="flight"||hero.Speed<PeakPlayer.HoverSpeed*2||hero.Velocity.y<=.5f){Log("FAILED extended joystick flight "+recovered.CurrentState+" speed="+hero.Speed+" vel="+hero.Velocity);Application.Quit(1);yield break;}
        yield return Shot("65_joystick_extended_flight");
        hero.TestJoystickPointer(centre+Vector2.down*radius*.7f,true);for(int i=0;i<30;i++)yield return null;
        if(hero.FlightEngaged||hero.StickExtended||recovered.CurrentState!="hover"||hero.Speed>PeakPlayer.HoverSpeed*1.5f){Log("FAILED retract to hover "+recovered.CurrentState+" speed="+hero.Speed);Application.Quit(1);yield break;}
        hero.TestJoystickPointer(target,true);for(int i=0;i<16;i++)yield return null;
        hero.TestJoystickPointer(target,false);for(int i=0;i<30;i++)yield return null;
        if(!hero.Flying||hero.FlightEngaged||hero.StickExtended||recovered.CurrentState!="hover"||hero.Speed>1.5f){Log("FAILED release returns to hover");Application.Quit(1);yield break;}
        hero.TestFlightLockTap();yield return null;
        if(hero.FlightEngaged||hero.Locked||hero.StickExtended){Log("FAILED direct flight icon tap must not start flight");Application.Quit(1);yield break;}
        yield return Shot("66_joystick_released_hover");
        // Standalone pointer at upper icon also must not enter flight; an intentional
        // second-finger lock is supported only during an extended joystick gesture.
        hero.TestJoystickPointer(target,true);yield return null;
        if(hero.Locked||hero.FlightEngaged){Log("FAILED upper icon without joystick ownership");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(target,false);yield return null;
        hero.TestJoystickPointer(centre,true);yield return null;hero.TestJoystickPointer(target,true);yield return null;
        hero.TestFlightLockTap();yield return null;
        if(!hero.Locked||!hero.FlightEngaged){Log("FAILED explicit flight lock");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(target,false);yield return null;
        if(!hero.Locked||!hero.FlightEngaged){Log("FAILED explicit lock release behavior");Application.Quit(1);yield break;}
        hero.TestFlightLockTap();yield return null;
        if(hero.Locked||hero.FlightEngaged){Log("FAILED explicit flight unlock");Application.Quit(1);yield break;}
        Log("two-stage joystick hover and flight OK");
        // The compact joystick remains disjoint from the closer upper icon.
        var walkBox=hero.PadRect(PeakPlayer.Pad.Walk);var flightBox=hero.PadRect(PeakPlayer.Pad.Boost);
        if(walkBox.Overlaps(flightBox)||Mathf.Abs(Vector2.Distance(centre,target)/radius-2f)>.01f||PeakPlayer.JoystickBaseSize>=150||PeakPlayer.JoystickKnobSize>=64){Log("FAILED compact joystick geometry");Application.Quit(1);yield break;}
        // Entering the flight icon is not enough to lock. Briefly leaving
        // the target within the flight corridor must reset the dwell timer.
        hero.TestJoystickPointer(centre,true);yield return null;
        hero.TestJoystickPointer(target,true);for(int i=0;i<31;i++)yield return null;
        if(hero.Locked||hero.FlightLockProgress<.40f||hero.FlightLockProgress>.60f||!ui.TestCleanJoystickArt(false,true)){Log("FAILED partial flight lock dwell/art "+hero.FlightLockProgress);Application.Quit(1);yield break;}
        yield return Shot("65b_joystick_hold_progress");
        hero.TestJoystickPointer(Vector2.Lerp(centre,target,.70f),true);for(int i=0;i<4;i++)yield return null;
        if(hero.Locked||hero.FlightLockProgress>.001f||!hero.StickExtended){Log("FAILED target exit must restart lock dwell");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(target,true);for(int i=0;i<31;i++)yield return null;
        if(hero.Locked||hero.FlightLockProgress<.40f||hero.FlightLockProgress>.60f){Log("FAILED disjoint dwell must not accumulate");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(target,false);yield return null;
        if(hero.Locked||hero.FlightEngaged||hero.FlightLockProgress>.001f){Log("FAILED early release must not latch flight");Application.Quit(1);yield break;}
        // Hold continuously for two seconds, then release at the top icon.
        // Real joystick input, flight state and visible knob coordinates are checked.
        hero.TestJoystickPointer(centre,true);yield return null;
        hero.TestJoystickPointer(target,true);float beganLock=Time.time;
        for(int i=0;i<59;i++)yield return null;
        if(hero.Locked||hero.FlightLockProgress<.9f){Log("FAILED joystick latched before two seconds "+hero.FlightLockProgress);Application.Quit(1);yield break;}
        for(int i=0;i<8&&!hero.Locked;i++)yield return null;
        if(!hero.Locked||!hero.FlightEngaged||Time.time-beganLock<PeakPlayer.FlightLockHoldSeconds-.04f||hero.FlightLockProgress<.999f){Log("FAILED two-second auto flight lock");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(target,false);for(int i=0;i<16;i++)yield return null;
        Vector2 visualPoint=centre+new Vector2(hero.StickVisual.x,-hero.StickVisual.y)*radius;
        if(!hero.Locked||!hero.FlightEngaged||hero.Speed<PeakPlayer.HoverSpeed*2||Vector2.Distance(visualPoint,target)>1){Log("FAILED latched release must retain flight and exact upper knob");Application.Quit(1);yield break;}
        if(!ui.TestCleanJoystickArt(true,false)){Log("FAILED latched joystick art");Application.Quit(1);yield break;}
        yield return Shot("66b_joystick_latched");
        Log("single-rim translucent joystick art and latch feedback OK");
        // Reclaim the visible upper knob with a new touch; dragging it down
        // unlocks and returning to centre must not leave a ghost flight lock.
        hero.TestJoystickPointer(target,true);for(int i=0;i<3;i++)yield return null;
        if(!hero.Locked||!hero.StickExtended||!hero.FlightEngaged){Log("FAILED reclaim latched upper knob");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(centre,true);yield return null;
        if(hero.Locked||hero.FlightEngaged||hero.StickExtended||hero.FlightLockProgress>.001f){Log("FAILED pull latched knob back to unlock");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(centre,false);for(int i=0;i<30;i++)yield return null;
        if(hero.Locked||hero.FlightEngaged||hero.Speed>1.5f){Log("FAILED released reclaimed knob left flight on");Application.Quit(1);yield break;}
        // The same continuous owner can also pull back immediately after
        // locking. Use the existing explicit second-finger latch path here.
        hero.TestJoystickPointer(centre,true);yield return null;hero.TestJoystickPointer(target,true);yield return null;
        hero.TestFlightLockTap();yield return null;
        if(!hero.Locked){Log("FAILED same-owner lock setup");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(centre,true);yield return null;
        if(hero.Locked||hero.FlightEngaged){Log("FAILED same owner pull down did not clear latch");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(centre,false);yield return null;
        // Pause, explicit landing and travel each cancel a latched cruise.
        hero.TestJoystickPointer(centre,true);yield return null;hero.TestJoystickPointer(target,true);yield return null;hero.TestFlightLockTap();yield return null;
        if(!hero.Locked){Log("FAILED pause lock setup");Application.Quit(1);yield break;}
        ui.OpenPause();yield return null;
        if(hero.Locked||hero.FlightEngaged||hero.FlightLockProgress>.001f){Log("FAILED pause did not clear flight latch");Application.Quit(1);yield break;}
        ui.Close();yield return null;
        hero.TestJoystickPointer(centre,true);yield return null;hero.TestJoystickPointer(target,true);yield return null;hero.TestFlightLockTap();yield return null;
        hero.TestJoystickPointer(target,false);yield return null;
        if(!hero.Locked){Log("FAILED landing lock setup");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(hero.PadRect(PeakPlayer.Pad.Fly).center,true);yield return null;
        if(hero.Flying||hero.Locked||hero.FlightEngaged||hero.FlightLockProgress>.001f){Log("FAILED landing did not clear flight latch");Application.Quit(1);yield break;}
        hero.TestJoystickPointer(centre,false);yield return null;
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(0,-20,true,Vector2.zero,false);yield return null;
        hero.TestJoystickPointer(centre,true);yield return null;hero.TestJoystickPointer(target,true);yield return null;hero.TestFlightLockTap();yield return null;
        hero.TestJoystickPointer(target,false);yield return null;
        if(!hero.Locked){Log("FAILED travel lock setup");Application.Quit(1);yield break;}
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(0,-20,true,Vector2.zero,false);yield return null;
        if(hero.Locked||hero.FlightEngaged||hero.FlightLockProgress>.001f){Log("FAILED travel did not clear latch");Application.Quit(1);yield break;}
        Log("compact joystick and two-second flight latch OK");
        yield return AerialManeuverScenes(ui,recovered);
    }
    IEnumerator UltraScenes()
    {
        var prior=game.Quality;bool adaptive=game.Performance.Adaptive,night=game.Look.Night;
        var high=CityRings.For(2);var ultra=CityRings.For(3);
        // Pure policy check: Ultra surrounds the player rather than only loading the forward wedge,
        // and predicts farther ahead while keeping the expensive collision ring much smaller.
        if(ultra.far<2500||ultra.back!=ultra.far||ultra.lead<=high.lead||ultra.near>=ultra.far*.5f||ultra.sky<=11000)
        {Log("FAILED Ultra streaming policy");Application.Quit(1);yield break;}
        game.Performance.SetAdaptive(false);game.SetQuality(3);
        game.Travel(new Vector3(0,250,0));hero.TestPose(0,0,true,Vector2.zero,false);hero.TestSide=false;game.SetNight(true);
        float until=Time.realtimeSinceStartup+150;
        while(Time.realtimeSinceStartup<until)
        {
            if(game.City.VisibleFarLampTiles>=4&&game.City.VisibleLampPoolTiles>=4&&game.City.SkylineCount>=5&&game.City.DetailsBeyond(hero.transform.position,1600)>0)break;
            yield return null;
        }
        string stats=" detail="+game.City.ShownDetailCount+" far="+game.City.DetailsBeyond(hero.transform.position,1600)+" skyline="+game.City.SkylineCount+
            " heads="+game.City.DistantLampCount+" farLampTiles="+game.City.VisibleFarLampTiles+" litTiles="+game.City.VisibleLampPoolTiles+" meshMB="+game.City.VisualMeshMB+"/"+game.City.CinematicMeshBudgetMB;
        if(game.City.Quality!=3||game.City.VisibleFarLampTiles<4||game.City.VisibleLampPoolTiles<4||game.City.SkylineCount<5||game.City.DetailsBeyond(hero.transform.position,1600)<1||
            !game.City.DistantLampsWithinBudget||!game.City.ContinuousLoadedBuildings||game.Look.ActiveStreetLamps>game.Look.StreetLampBudget||
            hero.View.farClipPlane<11000||Shader.GetGlobalFloat("_CityNight")<.9f||game.City.VisualMeshMB>game.City.CinematicMeshBudgetMB*1.25f)
        {Log("FAILED Ultra resident geometry and lighting"+stats);yield return Shot("90_failed_ultra");Application.Quit(1);yield break;}
        yield return Shot("90_ultra_night_city");
        game.SetNight(false);for(int i=0;i<8;i++)yield return null;
        if(Shader.GetGlobalFloat("_CityNight")>.01f||!game.City.ContinuousLoadedBuildings){Log("FAILED Ultra daytime lighting");Application.Quit(1);yield break;}
        yield return Shot("91_ultra_day_city");
        // Turn while the detail ring stays loaded, and verify proxy swaps remain mutually exclusive.
        hero.TestOrbit(180,8);for(int i=0;i<20;i++)yield return null;
        if(!game.City.ContinuousLoadedBuildings||game.City.VisibleFarLampTiles<1){Log("FAILED Ultra turn continuity");Application.Quit(1);yield break;}
        yield return Shot("92_ultra_turned_city");
        Log("Ultra resident geometry, lamp cap, continuity and night/day OK"+stats);
        game.SetQuality(prior);game.Performance.SetAdaptive(adaptive);game.SetNight(night);
    }
    IEnumerator AerialManeuverScenes(GameHud ui,RecoveredFlightHero recovered)
    {
        bool Fail(string reason){Log("FAILED aerial maneuvers "+reason);Application.Quit(1);return false;}
        if(!PeakAerialManeuvers.PolicySelfTest()){Fail("gesture/frame policy");yield break;}
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(20,0,true,Vector2.zero,false);hero.TestSide=false;
        for(int i=0;i<8;i++)yield return null;
        var centre=hero.PadRect(PeakPlayer.Pad.Walk).center;var target=hero.PadRect(PeakPlayer.Pad.Boost).center;
        if(hero.PadRect(PeakPlayer.Pad.Stunt).width>1){Fail("stunt pad visible in ordinary hover");yield break;}
        hero.TestJoystickPointer(centre,true);yield return null;hero.TestJoystickPointer(target,true);yield return null;
        hero.TestFlightLockTap();yield return null;hero.TestJoystickPointer(target,false);for(int i=0;i<28;i++)yield return null;
        var pad=hero.PadRect(PeakPlayer.Pad.Stunt);
        if(!hero.Locked||!hero.FlightEngaged||hero.Speed<20||pad.width<=1||!hero.TestStuntPadPick(pad.center))
        {Fail("context button or latch missing");yield break;}
        foreach(var other in new[]{PeakPlayer.Pad.Walk,PeakPlayer.Pad.Boost,PeakPlayer.Pad.Beam,PeakPlayer.Pad.Punch,PeakPlayer.Pad.Pulse,PeakPlayer.Pad.Fly})
            if(pad.Overlaps(hero.PadRect(other))||hero.TestStuntPadPick(hero.PadRect(other).center)){Fail("control overlap "+other);yield break;}
        float cameraYaw=hero.LookYaw,cameraPitch=hero.LookPitch;
        // Real independent right-finger pipeline, short taps do not rotate.
        hero.TestStuntPointer(pad.center,true);yield return null;hero.TestStuntPointer(pad.center,false);yield return null;
        if(hero.AerialMove!=PeakAerialManeuvers.Move.None||!hero.Locked){Fail("quick tap or latch");yield break;}
        // Start in the pad and swipe away; the same finger keeps ownership.
        Vector2 Swipe(Vector2 direction)=>pad.center+direction*(pad.width*.8f);
        hero.TestStuntPointer(pad.center,true);yield return null;
        hero.TestStuntPointer(Swipe(Vector2.right),true);yield return null;hero.TestStuntPointer(Swipe(Vector2.right),false);
        for(int i=0;i<13;i++)yield return null;
        if(hero.AerialMove!=PeakAerialManeuvers.Move.RollRight||hero.AerialRoll>-100||hero.AerialRoll<-270||
            recovered.TestAppliedAerialRoll<75||!hero.Locked||Mathf.Abs(Mathf.DeltaAngle(cameraYaw,hero.LookYaw))>.01f||Mathf.Abs(cameraPitch-hero.LookPitch)>.01f)
        {Fail("barrel roll rig/camera/latch roll="+hero.AerialRoll+" rig="+recovered.TestAppliedAerialRoll);yield break;}
        hero.TestSide=true;hero.TestAngle=150;hero.TestRange=5;hero.TestAim=1;yield return Shot("82_air_barrel_roll");hero.TestSide=false;
        for(int i=0;i<23;i++)yield return null;
        if(hero.AerialMove!=PeakAerialManeuvers.Move.None||Mathf.Abs(hero.AerialRoll)>.01f||!hero.Locked)
        {Fail("barrel recovery");yield break;}
        hero.TestStuntPointer(pad.center,true);yield return null;
        hero.TestStuntPointer(Swipe(Vector2.up*-1),true);yield return null;hero.TestStuntPointer(Swipe(Vector2.up*-1),false);
        float startY=hero.transform.position.y;
        for(int i=0;i<19;i++)yield return null;
        if(hero.AerialMove!=PeakAerialManeuvers.Move.Climb||hero.Velocity.y<10||hero.transform.position.y<startY+2||!hero.Locked)
        {Fail("climbing arc vertical="+hero.Velocity.y);yield break;}
        yield return Shot("83_air_climbing_arc");for(int i=0;i<27;i++)yield return null;
        hero.TestStuntPointer(pad.center,true);yield return null;
        hero.TestStuntPointer(Swipe(Vector2.up),true);yield return null;hero.TestStuntPointer(Swipe(Vector2.up),false);
        startY=hero.transform.position.y;
        for(int i=0;i<17;i++)yield return null;
        if(hero.AerialMove!=PeakAerialManeuvers.Move.Dive||hero.Velocity.y>-12||hero.transform.position.y>startY-2||!hero.Locked)
        {Fail("steep dive vertical="+hero.Velocity.y);yield break;}
        yield return Shot("84_air_steep_dive");for(int i=0;i<28;i++)yield return null;
        // Hold the center to brake, not a tap or a replacement for latch.
        float before=hero.Speed;hero.TestStuntPointer(pad.center,true);for(int i=0;i<8;i++)yield return null;
        if(!hero.AerialBraking||hero.Speed>=before||hero.Speed<3||!hero.Locked){Fail("smooth brake initial speed="+hero.Speed);yield break;}
        float previous=hero.Speed;
        for(int i=0;i<24;i++){yield return null;if(hero.Speed>previous+.2f){Fail("brake acceleration");yield break;}previous=hero.Speed;}
        if(hero.Speed>before*.2f||!hero.AerialBraking||!hero.Locked){Fail("held brake not stopping");yield break;}
        yield return Shot("85_air_brake");hero.TestStuntPointer(pad.center,false);for(int i=0;i<17;i++)yield return null;
        if(hero.AerialMove!=PeakAerialManeuvers.Move.None||hero.Speed<before*.6f||!hero.Locked){Fail("brake release/latch");yield break;}
        // A genuine wall collision must interrupt a trick before its normal
        // duration. The capsule stays upright, no flipping through the wall.
        hero.TestStuntPointer(pad.center,true);yield return null;
        hero.TestStuntPointer(Swipe(Vector2.left),true);yield return null;hero.TestStuntPointer(Swipe(Vector2.left),false);
        if(hero.AerialMove!=PeakAerialManeuvers.Move.RollLeft){Fail("left roll");yield break;}
        var forward=Vector3.ProjectOnPlane(hero.Velocity,Vector3.up).normalized;
        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Aerial stunt collision regression";
        wall.transform.SetPositionAndRotation(hero.transform.position+forward*6+Vector3.up,Quaternion.LookRotation(forward));
        wall.transform.localScale=new Vector3(10,8,1);Physics.SyncTransforms();
        for(int i=0;i<14;i++)yield return null;
        bool cancelled=hero.AerialMove==PeakAerialManeuvers.Move.None&&hero.AerialRoll==0;
        Destroy(wall);yield return null;
        if(!cancelled){Fail("collision did not cancel roll");yield break;}
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(20,0,true,Vector2.zero,false);yield return null;
        if(hero.AerialMove!=PeakAerialManeuvers.Move.None||hero.Locked||hero.PadRect(PeakPlayer.Pad.Stunt).width>1)
        {Fail("travel cleanup");yield break;}
        Log("contextual aerial stunts, physical dive/climb and latch-safe brake OK");
    }
    // Presentation checks run separately; compare actual beam renderers against Unity-baked eye surfaces.
    IEnumerator PresentationScenes(GameHud ui,RecoveredFlightHero recovered)
    {
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(35,-5,true,Vector2.up,false);hero.TestHoldBeam(true);hero.TestSide=false;
        for(int i=0;i<26;i++)yield return null;
        yield return new WaitForEndOfFrame();
        bool CorrectEyeOrigins(out Vector3 left,out Vector3 right)
        {
            left=right=Vector3.zero;
            if(!hero.TestBeamStarts(out left,out right,out var lg,out var rg)||!recovered.TestRenderedEyeOrigins(out var bakedLeft,out var bakedRight))return false;
            float separation=Vector3.Distance(left,right);
            return separation>.06f&&separation<.08f&&Vector3.Distance(left,bakedLeft)<.005f&&Vector3.Distance(right,bakedRight)<.005f&&Vector3.Distance(lg,bakedLeft)<.005f&&Vector3.Distance(rg,bakedRight)<.005f;
        }
        if(!CorrectEyeOrigins(out var l1,out var r1)){Log("FAILED lasers do not start on moving animated pupils");Application.Quit(1);yield break;}
        hero.TestSide=true;hero.TestAngle=30;hero.TestRange=2.3f;hero.TestAim=1.4f;yield return Shot("67_eye_beams_flight");hero.TestSide=false;
        hero.TestPose(110,12,true,Vector2.zero,false);hero.TestHoldBeam(true);for(int i=0;i<26;i++)yield return null;
        yield return new WaitForEndOfFrame();
        if(!CorrectEyeOrigins(out var l2,out var r2)||Vector3.Distance(l1,l2)<.15f||Vector3.Distance(r1,r2)<.15f){Log("FAILED eye beams did not track changed pose");Application.Quit(1);yield break;}
        hero.TestSide=true;hero.TestAngle=25;hero.TestRange=2.1f;hero.TestAim=1.55f;yield return Shot("68_eye_beams_hover");hero.TestSide=false;
        hero.TestHoldBeam(false);yield return null;yield return new WaitForEndOfFrame();
        if(hero.BeamLinesActive){Log("FAILED released eye beams");Application.Quit(1);yield break;}
        Log("animated pupil eye lasers OK");
        // Physical high-speed crossing in the actual flight loop; bounded billowing front, wake and report.
        var fx=hero.GetComponent<FlightEffects>();
        if(!fx||!FlightEffects.SonicGateSelfTest()||!fx.TestSonicThunderWaveform()){Log("FAILED sonic boom threshold or original thunder waveform");Application.Quit(1);yield break;}
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(20,0,true,Vector2.zero,false);for(int i=0;i<15;i++)yield return null;
        int booms=fx.SonicBoomCount,reports=fx.SonicSoundPlays;hero.TestPose(20,0,true,Vector2.up,true);
        for(int i=0;i<60&&fx.SonicBoomCount==booms;i++)yield return null;
        yield return new WaitForEndOfFrame();
        if(fx.SonicBoomCount!=booms+1||fx.SonicSoundPlays!=reports+1||!fx.SonicCloudActive||
            !fx.TestSonicVolumetricFront()||fx.TestSonicCloudNearHero()<10||fx.SonicCloudParticles>SonicBoom.CloudCap){
            Log("FAILED thick condensation crossing speed="+hero.Speed+" booms="+fx.SonicBoomCount+" particles="+fx.SonicCloudParticles+" reports="+fx.SonicSoundPlays);Application.Quit(1);yield break;}
        yield return Shot("69_sonic_boom");
        for(int i=0;i<3;i++)yield return null;
        if(fx.SonicWakeBursts<2||fx.TestSonicCloudNearHero()<3||fx.SonicCloudParticles>SonicBoom.CloudCap){Log("FAILED trailing sonic cloud wake "+fx.SonicWakeBursts);Application.Quit(1);yield break;}
        yield return Shot("69b_sonic_wake");
        for(int i=0;i<35;i++)yield return null;
        if(fx.SonicBoomCount!=booms+1||fx.SonicSoundPlays!=reports+1||fx.SonicCloudParticles>SonicBoom.CloudCap){Log("FAILED sonic repeated while turbo held");Application.Quit(1);yield break;}
        hero.TestPose(20,0,true,Vector2.zero,false);for(int i=0;i<75;i++)yield return null;
        if(fx.SonicCloudActive||fx.SonicCloudParticles!=0||fx.SonicBoomCount!=booms+1){Log("FAILED sonic cloud cleanup");Application.Quit(1);yield break;}
        hero.TestPose(20,0,true,Vector2.up,true);for(int i=0;i<60&&fx.SonicBoomCount==booms+1;i++)yield return null;
        if(fx.SonicBoomCount!=booms+2||fx.SonicSoundPlays!=reports+2){Log("FAILED sonic rearm crossing");Application.Quit(1);yield break;}
        Log("sonic boom effect OK");
        Log("thick irregular condensation and thunder report OK");
        // The user-approved Skyline screen uses an actual isolated recovered hero portrait and real buttons.
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(28,4,true,Vector2.zero,false);for(int i=0;i<18;i++)yield return null;
        yield return new WaitForEndOfFrame();var at=hero.transform.position;var rotation=hero.transform.rotation;var cameraAt=hero.View.transform.position;
        ui.OpenPause();yield return null;Canvas.ForceUpdateCanvases();
        Button MenuButton(string label){foreach(var b in ui.GetComponentsInChildren<Button>())if(b.name.StartsWith(label,System.StringComparison.Ordinal))return b;return null;}
        if(!ui.SkylinePauseVisible||Time.timeScale!=0||!ui.SkylinePortraitAvailable||!ui.TestSkylinePortraitPixels()||!Resources.Load<Texture2D>("UI/SkylineBackdrop")||Vector3.Distance(at,hero.transform.position)>.01f||Quaternion.Angle(rotation,hero.transform.rotation)>.01f||Vector3.Distance(cameraAt,hero.View.transform.position)>.01f){Log("FAILED Skyline art/portrait or pause mutated player/camera");Application.Quit(1);yield break;}
        foreach(string label in new[]{"RESUME GAME","WORLD MAP","HERO & SKILLS","BOSS CHALLENGE","SETTINGS","CHECK FOR UPDATES","Back to Times Square"})if(!MenuButton(label)){Log("FAILED Skyline menu option "+label);Application.Quit(1);yield break;}
        bool wordmark=false;foreach(var t in ui.GetComponentsInChildren<Text>())if(t.text=="PEAK"&&t.cachedTextGenerator.vertexCount>=16)wordmark=true;
        if(!wordmark){Log("FAILED visible PEAK wordmark");Application.Quit(1);yield break;}
        yield return Shot("70_skyline_pause");
        MenuButton("WORLD MAP").onClick.Invoke();yield return null;
        if(ui.SkylinePauseVisible||!ui.GetComponentInChildren<PeakMapViewport>()||Time.timeScale!=0){Log("FAILED Skyline world map button");Application.Quit(1);yield break;}
        ui.OpenPause();yield return null;MenuButton("HERO & SKILLS").onClick.Invoke();yield return null;
        if(!MenuButton("Wardrobe")||!MenuButton("Skills")){Log("FAILED Skyline hero & skills button");Application.Quit(1);yield break;}
        ui.OpenPause();yield return null;MenuButton("SETTINGS").onClick.Invoke();yield return null;
        if(!MenuButton("Camera distance")){Log("FAILED Skyline settings button");Application.Quit(1);yield break;}
        yield return Shot("71_skyline_settings");
        ui.OpenPause();yield return null;MenuButton("CHECK FOR UPDATES").onClick.Invoke();yield return null;
        bool updatesPage=false;foreach(var t in ui.GetComponentsInChildren<Text>())if(t.text=="Installed")updatesPage=true;
        if(!updatesPage){Log("FAILED Skyline updates button");Application.Quit(1);yield break;}
        ui.OpenPause();yield return null;MenuButton("RESUME GAME").onClick.Invoke();
        if(ui.SkylinePauseVisible||Time.timeScale!=1||Vector3.Distance(at,hero.transform.position)>.01f){Log("FAILED Skyline resume returns to same place");Application.Quit(1);yield break;}
        yield return null;Log("Skyline pause menu OK");
        yield return LowAltitudeFlightAutotest.Run(game,hero,Shot,Log);
        yield return PeakCityAudioAutotest.Run(game,hero,Shot,Log,dir);
    }
    // Newly recovered content and working menu/power/challenge paths, separate from long city regression tours.
    IEnumerator AltitudeWeatherScenes()
    {
        var oldWeather=game.Look.CurrentWeather;var oldTime=game.Look.CurrentTimeMode;
        game.Look.SetTimeMode(CityLook.TimeMode.Day);game.Look.SetWeather(CityLook.Weather.Cloudy);
        // Real controlled flight, not a teleport-only validation.
        game.Travel(new Vector3(0,910,0));hero.TestPose(0,-65,true,Vector2.up,true);
        for(int i=0;i<90;i++)yield return null;
        if(hero.transform.position.y<955||hero.transform.position.y>PeakFlightAltitude.Ceiling){Log("FAILED high-altitude flight beyond legacy ceiling "+hero.transform.position.y);Application.Quit(1);yield break;}
        game.Travel(new Vector3(0,1600,0));hero.TestPose(0,26,true,Vector2.zero,false);for(int i=0;i<25;i++)yield return null;
        if(game.Look.AboveClouds<.98f||game.Look.CloudDeckCount<1){Log("FAILED real cloud deck/above-cloud transition");Application.Quit(1);yield break;}
        yield return Shot("93_above_clouds");
        var saved=hero.transform.position;if(!game.Extras.SavePosition()){Log("FAILED save above old altitude limit");Application.Quit(1);yield break;}
        game.Travel(new Vector3(0,35,0));
        if(!game.Extras.ResumeSaved()||Vector3.Distance(hero.transform.position,saved)>.5f){Log("FAILED above-cloud save/resume");Application.Quit(1);yield break;}
        game.Travel(new Vector3(0,2996,0));hero.TestPose(0,-70,true,Vector2.up,true);float high=hero.transform.position.y;
        for(int i=0;i<100;i++){yield return null;high=Mathf.Max(high,hero.transform.position.y);}
        if(high>PeakFlightAltitude.Ceiling+.02f||high<2996.1f||!PeakFlightAltitude.ValidAltitude(PeakFlightAltitude.Ceiling)||PeakFlightAltitude.ValidAltitude(PeakFlightAltitude.Ceiling+1))
        {Log("FAILED finite high flight ceiling "+high);Application.Quit(1);yield break;}
        hero.TestPose(0,22,true,Vector2.zero,false);game.Look.SetWeather(CityLook.Weather.Clear);game.Look.TestTimeHour(5.8f);
        for(int i=0;i<12;i++)yield return null;
        if(game.Look.Twilight<.65f||game.Look.NightBlend<.20f||game.Look.NightBlend>.95f){Log("FAILED dawn transition");Application.Quit(1);yield break;}
        yield return Shot("94_high_dawn");
        float hour=game.Look.ClockHour;for(int i=0;i<45;i++)yield return null;
        if(game.Look.ClockHour<=hour+.01f){Log("FAILED automatic clock advance");Application.Quit(1);yield break;}
        game.Look.TestTimeHour(22);for(int i=0;i<12;i++)yield return null;
        if(game.Look.NightBlend<.99f){Log("FAILED moonlit night phase");Application.Quit(1);yield break;}
        yield return Shot("95_high_moon");
        game.Look.SetTimeMode(CityLook.TimeMode.Day);game.Travel(new Vector3(0,35,0));
        Vector3 street=hero.transform.position;float nearest=float.MaxValue;
        foreach(var lane in game.Life.lanes)
        {
            var at=(lane.a+lane.b)*.5f;
            if(at.y>.5f||Physics.Raycast(at+Vector3.up*2,Vector3.up,12,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
            if(at.sqrMagnitude<nearest){nearest=at.sqrMagnitude;street=at;}
        }
        game.Travel(street+Vector3.up*1.2f);hero.TestPose(25,2,true,Vector2.zero,false);game.Look.SetWeather(CityLook.Weather.Snow);
        for(int i=0;i<260;i++)yield return null;
        if(game.Look.SnowCoverage<.25f||game.Look.SnowParticleCount<=0||game.Look.SnowParticleCount>game.Look.SnowParticleBudget||
           Mathf.Abs(Shader.GetGlobalFloat("_CitySnow")-game.Look.SnowCoverage)>.01f||game.Look.NightBlend>.01f)
        {Log("FAILED snow accumulation/particle budget "+game.Look.SnowCoverage+" particles "+game.Look.SnowParticleCount);Application.Quit(1);yield break;}
        yield return Shot("96_snow_street");
        game.Travel(new Vector3(0,180,0));hero.TestPose(25,30,true,Vector2.zero,false);for(int i=0;i<25;i++)yield return null;
        yield return Shot("97_snow_roofs");
        float coverage=game.Look.SnowCoverage;game.Look.SetWeather(CityLook.Weather.Clear);for(int i=0;i<90;i++)yield return null;
        if(game.Look.SnowCoverage>=coverage){Log("FAILED snow melt");Application.Quit(1);yield break;}
        Log("3000m ceiling, high save/resume, cloud deck, auto time and bounded snow OK high="+high+" cover="+coverage+" snowBudget="+game.Look.SnowParticleBudget);
        game.Look.SetTimeMode(oldTime);game.Look.SetWeather(oldWeather);
    }
    IEnumerator ExpansionScenes(GameHud ui,RecoveredFlightHero recovered)
    {
        var wardrobe=hero.GetComponent<PeakWardrobe>();
        if(!wardrobe||!wardrobe.VerifyOriginalOutfits()){Log("FAILED 14 original outfit templates/paint policy");Application.Quit(1);yield break;}
        wardrobe.PreviewSuit(3);yield return Shot("72_original_armoured_outfit");wardrobe.PreviewSuit(5);yield return Shot("73_original_hooded_outfit");wardrobe.CancelPreview();Log("original outfits and paint OK");
        var courses=game.Challenges;int sum=0,route=-1;for(int i=0;i<courses.RouteCount;i++){sum+=courses.RouteCheckpointCount(i);if(courses.RouteCheckpointCount(i)==40)route=i;}
        if(courses.RouteCount!=35||sum!=571||route<0){Log("FAILED expected recovered course data "+sum);Application.Quit(1);yield break;}
        int done=courses.TotalCompleted;if(!courses.StartRoute(route)){Log("FAILED start course");Application.Quit(1);yield break;}
        var first=courses.NextCheckpoint.Value;courses.TestAdvance(first,false,.1f);
        if(courses.CurrentCheckpoint!=0||courses.Timing){Log("FAILED course must be airborne");Application.Quit(1);yield break;}
        courses.TestAdvance(first,true,.1f);
        if(!courses.Timing||courses.CurrentCheckpoint!=1){Log("FAILED first checkpoint");Application.Quit(1);yield break;}
        while(courses.Active&&courses.NextCheckpoint.HasValue){courses.TestAdvance(courses.NextCheckpoint.Value,true,.25f);}
        if(courses.TotalCompleted!=done+1||courses.BestTime(route)<=0){Log("FAILED course record completion");Application.Quit(1);yield break;}
        float best=courses.BestTime(route);courses.StartRoute(route);courses.Cancel();if(courses.BestTime(route)!=best||courses.TotalCompleted!=done+1){Log("FAILED cancellation changes record");Application.Quit(1);yield break;}
        yield return null;Log("original flight challenges and records OK");
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(0,0,true,Vector2.zero,false);for(int i=0;i<15;i++)yield return null;
        var target=GameObject.CreatePrimitive(PrimitiveType.Sphere);target.transform.position=hero.transform.position+Vector3.up+hero.transform.forward*1.7f;var enemy=target.AddComponent<PatrolDrone>();enemy.health=1000;Physics.SyncTransforms();
        float called=Time.time;hero.TestQueueMelee(false);float scheduled=hero.MeleeImpactAt;
        if(!hero.MeleeImpactPending||Mathf.Abs((scheduled-called)-PeakAnimationTiming.Hit("airpunch"))>.005f||enemy.health!=1000){Log("FAILED original melee marker or immediate damage");Application.Quit(1);yield break;}
        for(int i=0;i<20&&hero.MeleeImpactPending;i++)yield return null;
        if(hero.MeleeImpactPending||enemy.health>=1000||hero.LastMeleeImpactTime<scheduled||hero.LastMeleeImpactTime-scheduled>.08f){Log("FAILED melee animation event damage");Application.Quit(1);yield break;}Destroy(target);for(int i=0;i<35;i++)yield return null;
        int priorBeam=(int)PeakPowerLoadout.SelectedBeam,priorSignature=(int)PeakPowerLoadout.SelectedSignature;
        PeakPowerLoadout.SetBeam(1);var iceTarget=GameObject.CreatePrimitive(PrimitiveType.Cube);iceTarget.transform.position=hero.transform.position+Vector3.up+Vector3.forward*8;var actor=CityInteractable.Attach(iceTarget,CityInteractable.Kind.Vehicle,iceTarget.GetComponent<Collider>(),"Ice test target");Physics.SyncTransforms();
        if(!PeakPowerLoadout.OnBeamContact(iceTarget.GetComponent<Collider>(),iceTarget.transform.position,Vector3.back)||!actor.Frozen){Log("FAILED ice power freeze");Application.Quit(1);yield break;}
        PeakPowerLoadout.SetSignature(1);if(!PeakPowerLoadout.TrySignature(hero)){Log("FAILED force wave selectable action");Application.Quit(1);yield break;}
        PeakPowerLoadout.SetBeam(priorBeam);PeakPowerLoadout.SetSignature(priorSignature);Destroy(iceTarget);Log("timed melee and powers OK");
        // Save/resume location, daily course reward, and actual menu controls.
        var e=game.Extras;Vector3 saved=hero.transform.position;
        if(!e.SavePosition()){Log("FAILED save location");Application.Quit(1);yield break;}
        game.Travel(saved+Vector3.right*65);if(!e.ResumeSaved()||Vector3.Distance(saved,hero.transform.position)>.1f){Log("FAILED resume saved location");Application.Quit(1);yield break;}
        if(!e.CanClaim(2)||!e.Claim(2)||!e.IsClaimed(2)||e.Claim(2)){Log("FAILED daily course reward exactly once");Application.Quit(1);yield break;}
        e.StartTutorial();if(!e.TutorialActive||string.IsNullOrEmpty(e.TutorialText)){Log("FAILED interactive tutorial start");Application.Quit(1);yield break;}e.CancelTutorial();
        ui.OpenHero();yield return null;
        Button FindButton(string name){foreach(var b in ui.GetComponentsInChildren<Button>())if(b.name==name)return b;return null;}
        if(!FindButton("Power loadout")||!FindButton("Paint studio")||!FindButton("Flight challenges")||!FindButton("Free roam tools")){Log("FAILED expansion UI pages");Application.Quit(1);yield break;}
        FindButton("Free roam tools").onClick.Invoke();yield return null;var photo=FindButton("Photo mode");if(!photo){Log("FAILED photo mode UI");Application.Quit(1);yield break;}
        photo.onClick.Invoke();yield return null;var capture=FindButton("Capture");if(!capture){Log("FAILED photo capture control");Application.Quit(1);yield break;}
        string photos=Path.Combine(Application.persistentDataPath,"PeakPhotos");int countBefore=Directory.Exists(photos)?Directory.GetFiles(photos,"*.jpg").Length:0;capture.onClick.Invoke();for(int i=0;i<5;i++)yield return null;
        if(!Directory.Exists(photos)||Directory.GetFiles(photos,"*.jpg").Length<=countBefore){Log("FAILED actual saved photo file");Application.Quit(1);yield break;}
        FindButton("Exit").onClick.Invoke();yield return null;FindButton("Saved photos").onClick.Invoke();yield return null;yield return Shot("74_photo_album");ui.Close();Log("extras, tutorial and photo mode OK");
    }
    IEnumerator WorldScenes(GameHud ui)
    {
        game.Travel(new Vector3(0,35,0));hero.TestPose(25,2,true,Vector2.zero,false);for(int i=0;i<35;i++)yield return null;
        if(game.Life.TrailerVariants!=3||game.Life.BirdVariants!=3){Log("FAILED recovered trailer/bird assets");Application.Quit(1);yield break;}
        Log("recovered city traffic and birds OK");
        var root=new GameObject("CI social civilian");root.transform.position=hero.transform.position+hero.transform.forward*2;
        var ped=RecoveredPedestrian.TryCreateNamed("Male_01",root.transform,1.75f);
        if(!ped||ped.ActionCount!=25||RecoveredPedestrianProps.VariantCount!=5||!ped.TryPlayAction("photo")||ped.CurrentActionSource!=1823||!ped.HasHeldProp){Log("FAILED original NPC social props");Application.Quit(1);yield break;}
        // Actual recovered photo events are at 4.208 and 5.958 seconds.
        for(int i=0;i<186;i++)yield return null;
        if(ped.PhotoEvents!=2||!ped.TryStartContact(Vector3.forward,false)||ped.CurrentActionSource!=1848||!ped.TryHoldProp("Apple")||!ped.HasHeldProp||!ped.SetPassengerPose("speedboat")||ped.CurrentActionSource!=1855||!ped.PassengerPose){Log("FAILED NPC timed photo, bump, carry or passenger pose "+ped.PhotoEvents);Application.Quit(1);yield break;}
        ped.StopAction();if(ped.HasHeldProp||ped.PassengerPose){Log("FAILED pooled NPC action release");Application.Quit(1);yield break;}Destroy(root);Log("recovered civilian actions and props OK");
        var room=System.Array.Find(FindObjectsByType<OverPeak.World.CityBreakableSection>(FindObjectsSortMode.None),s=>s.CanOpenRoom&&s.CollisionEnabled&&!s.Broken);
        if(!room){Log("FAILED no nearby accessible room facade");Application.Quit(1);yield break;}
        room.Impact(200,room.transform.position,Vector3.forward);Physics.SyncTransforms();
        if(!room.Broken||room.CollisionEnabled||!room.HasRoom||OverPeak.World.CityRecoveredRoom.RecoveredVariantCount!=4){Log("FAILED original interior revealed");Application.Quit(1);yield break;}
        yield return Shot("75_recovered_room");for(int i=0;i<8;i++)yield return null;
        room.Impact(300,room.transform.position,Vector3.forward);if(!room.RoomDamaged){Log("FAILED original destroyed room mesh");Application.Quit(1);yield break;}
        var fx=game.IncidentFx;var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=hero.transform.position+Vector3.forward*7;var collider=wall.GetComponent<Collider>();
        fx.BeamContact(collider,wall.transform.position+Vector3.back*.5f,Vector3.back,false);fx.BeamContact(collider,wall.transform.position+Vector3.up*.5f,Vector3.up,true);int splashes=fx.WaterSplashEvents;fx.BeamContact(null,new Vector3(0,-1.5f,0),Vector3.up,false);
        if(fx.ActiveScorches<2||fx.ActiveScorches>fx.ScorchCapacity||fx.WaterSplashEvents!=splashes+1){Log("FAILED heat/ice/water surface effects");Application.Quit(1);yield break;}
        Destroy(wall);Log("recovered interior destruction and beam contacts OK");
        var foley=PeakFoley.Instance;if(!foley||!PeakFoley.PolicySelfTest()||foley.VoiceCap!=16||foley.ActiveVehicleVoices>4){Log("FAILED Foley source policy");Application.Quit(1);yield break;}
        int impacts=foley.ImpactCount;for(int i=0;i<4;i++)yield return null;PeakFoley.EmitImpact(hero.transform.position,50);if(foley.ImpactCount!=impacts+1){Log("FAILED actual Foley impact event");Application.Quit(1);yield break;}
        Log("Foley policy and bounded voices OK");
        yield return PeakSocialAutotest.Run(game,hero,Shot,Log,dir);
        yield return PeakWaterLandmarkAutotest.Run(game,hero,Shot,Log);
    }
    IEnumerator Start()
    {
        dir=System.Environment.GetEnvironmentVariable("PEAK_SHOTS")??"shots";Directory.CreateDirectory(dir);UnityEngine.Debug.developerConsoleVisible=false;
        float began=Time.realtimeSinceStartup;while(!(game=CityGame.Instance)||!game.Ready){if(Time.realtimeSinceStartup-began>300){Log("FAILED to start");yield return Shot("00_failed");Application.Quit(1);yield break;}yield return null;}
        Log("started in "+(Time.realtimeSinceStartup-began)+"s");hero=game.Player;var recovered=hero.GetComponent<RecoveredFlightHero>();if(!recovered||!recovered.Ready||recovered.RigBoneCount!=65||recovered.TrackCount!=64||hero.GetComponentInChildren<HeroBody>()){Log("FAILED recovered hero rig");Application.Quit(1);yield break;}Time.captureDeltaTime=1/30f;game.SetQuality(2);
        var ui=game.GetComponentInChildren<GameHud>()??FindAnyObjectByType<GameHud>();
        yield return null;
        float u=hero.Unit/60f;
        var walkPad=hero.PadRect(PeakPlayer.Pad.Walk);var boostPad=hero.PadRect(PeakPlayer.Pad.Boost);
        if(u<=0||Mathf.Abs(walkPad.width/u-228)>.01f||Mathf.Abs(walkPad.height/u-176)>.01f||
           Mathf.Abs((walkPad.center.y-boostPad.center.y)/u-114)>.01f||walkPad.Overlaps(boostPad)||
           Mathf.Abs(hero.PadRect(PeakPlayer.Pad.Fly).width/u-62)>.01f||
           Mathf.Abs(hero.PadRect(PeakPlayer.Pad.Punch).width/u-100)>.01f||
           Mathf.Abs(hero.PadRect(PeakPlayer.Pad.Beam).width/u-55)>.01f||
           !Resources.Load<Texture2D>("RecoveredFlight/Controls/Button_Boost"))
        {Log("FAILED recovered touch controls");Application.Quit(1);yield break;}
        Log("recovered touch controls OK");
        if(RecoveredPedestrian.VariantCount!=11||game.Life.RecoveredPeople<11||game.Life.OriginalGaitPeople<10||game.Life.RecoveredVehicleVariants!=11)
        {Log("FAILED recovered city actor variants");Application.Quit(1);yield break;}
        Log("recovered actors OK: 11 vehicles, 11 civilian variants, "+game.Life.OriginalGaitPeople+" active original-gait rigs");
        if(!MobilePerformanceController.PolicySelfTest()||!PeakProgression.VerifyProgression()){Log("FAILED mobile/wardrobe policy");Application.Quit(1);yield break;}
        Log("mobile quality policy OK");
        var wardrobe=hero.GetComponent<PeakWardrobe>();int equipped=PeakProgression.EquippedSuit;
        if(!wardrobe||PeakProgression.SuitCount!=14){Log("FAILED wardrobe initialization");Application.Quit(1);yield break;}
        wardrobe.PreviewSuit(2);if(wardrobe.ShownSuit!=2){Log("FAILED transient wardrobe preview");Application.Quit(1);yield break;}
        wardrobe.CancelPreview();if(wardrobe.ShownSuit!=equipped){Log("FAILED wardrobe preview restoration");Application.Quit(1);yield break;}
        Log("wardrobe preview and progression OK");
        if(!game.Life.Transport||game.Life.Transport.CarrierCount!=15){Log("FAILED recovered transport models/routes");Application.Quit(1);yield break;}
        Log("recovered transport routes OK: "+game.Life.Transport.CarrierCount+" carriers");
        if(System.Environment.GetEnvironmentVariable("PEAK_PART")=="expansion"){yield return ExpansionScenes(ui,recovered);Log("DONE expansion");Application.Quit();yield break;}
        if(System.Environment.GetEnvironmentVariable("PEAK_PART")=="world"){yield return WorldScenes(ui);Log("DONE world");Application.Quit();yield break;}
        if(System.Environment.GetEnvironmentVariable("PEAK_PART")=="presentation"){yield return PresentationScenes(ui,recovered);yield return AltitudeWeatherScenes();Log("DONE presentation");Application.Quit();yield break;}
        if(System.Environment.GetEnvironmentVariable("PEAK_PART")=="quality"){yield return QualityScenes(ui);yield return UltraScenes();Log("DONE quality");Application.Quit();yield break;}
        if(System.Environment.GetEnvironmentVariable("PEAK_PART")=="hero"){yield return HeroScenes(ui,recovered);Log("DONE hero");Application.Quit();yield break;}
        foreach(var v in Views)
        {
            if(game.Look.Night!=v.night)game.SetNight(v.night);
            var clock=Stopwatch.StartNew();var at=v.at;
            if(!v.fly){float best=1e9f;foreach(var l in game.Life.lanes){var m=(l.a+l.b)*.5f;if(m.sqrMagnitude<best&&m.y<.5f&&!Physics.CheckSphere(m+Vector3.up*1.5f,.6f)){best=m.sqrMagnitude;at=m+Vector3.up*.3f;}}}
            game.Travel(at);hero.TestPose(v.yaw,v.pitch,v.fly,Vector2.zero,false);long load=clock.ElapsedMilliseconds;
            for(int i=0;i<22;i++)yield return null;
            if(v.name=="02_street")
            {
                var asphalt=Resources.Load<Material>("NYC/Materials/ground");var paving=Resources.Load<Material>("NYC/Materials/pavement");
                if(game.City.StreetFixtureCount<=0||!game.City.StreetFixturesWithinBudget||!asphalt||!paving||
                   asphalt.GetFloat("_StreetSurface")!=1||paving.GetFloat("_StreetSurface")!=2||game.Life.WalkerSpawnChecks<=0||game.Life.People<=0||game.Look.ActiveStreetLamps!=0)
                {Log("FAILED street polish fixtures="+game.City.StreetFixtureCount+" walkers="+game.Life.People+" checks="+game.Life.WalkerSpawnChecks);Application.Quit(1);yield break;}
                Log("street polish geometry, surfaces and sidewalk actors OK");
                if(!PeakTrafficPolicy.SelfTest()||!StradaTrafficVisual.VerifyGeometry()||game.Life.StradaVehicleVariants!=6||
                    game.Life.ActiveStradaTraffic<3||game.Life.NearMovingTraffic(hero.transform.position,175)<8||game.Life.NearPeople(hero.transform.position,110)<4||
                    game.Life.ActiveMovingTraffic>PeakTrafficPolicy.MovingBudget(2)||game.Life.ActiveParkedTraffic>PeakTrafficPolicy.ParkedBudget(2))
                {Log("FAILED traffic models/density: models="+game.Life.StradaVehicleVariants+" active="+game.Life.ActiveStradaTraffic+" moving="+game.Life.ActiveMovingTraffic+" near="+game.Life.NearMovingTraffic(hero.transform.position,175)+" people="+game.Life.NearPeople(hero.transform.position,110));Application.Quit(1);yield break;}
                bool trafficOK=false;string trafficDetail="";
                yield return game.Life.TrafficRuntimeTest((ok,detail)=>{trafficOK=ok;trafficDetail=detail;});
                if(!trafficOK){Log("FAILED traffic runtime "+trafficDetail);Application.Quit(1);yield break;}
                Log("Strada original vehicle meshes, street density and traffic rules OK: "+trafficDetail);
            }
            if(v.name=="14_night_street")
            {
                if(game.Look.ActiveStreetLamps<=0||game.Look.ActiveStreetLamps>game.Look.StreetLampBudget)
                {Log("FAILED street lamp budget active="+game.Look.ActiveStreetLamps+" budget="+game.Look.StreetLampBudget);Application.Quit(1);yield break;}
                Log("street polish local light budget OK");
            }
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
        if(!fx){Log("FAILED missing flight effects");Application.Quit(1);yield break;}
        // The recovered hover launch and reversal now gate acceleration at their
        // source animation markers. Observe the bank during the turn, and separately
        // require actual acceleration/trails after the gate (not at frame eight).
        game.Travel(new Vector3(-1900,650,-5200));
        float start=Time.time,launchMarker=-1,turnMarker=-1;
        int launchCount=0,turnCount=0;
        void FlightMarker(string name,Vector3 at){
            if(name=="StartFlight"){launchMarker=Time.time;launchCount++;}
            if(name=="UTurnFlightForce"){turnMarker=Time.time;turnCount++;}
        }
        hero.AnimationEvent+=FlightMarker;
        hero.TestPose(28,4,true,Vector2.left,false);
        Vector3 cameraRight=Quaternion.Euler(0,28,0)*Vector3.right;
        bool leftLean=false,leftCruise=false,prematureAcceleration=false;
        for(int i=0;i<36;i++){
            yield return null;
            leftLean|=recovered.DirectionalBlend.x<-.1f&&recovered.Bank>=5;
            if(launchCount==0&&hero.Speed>PeakPlayer.HoverSpeed+1)prematureAcceleration=true;
            leftCruise=hero.FlightLaunchReady&&fx.WindTrailActive&&Vector3.Dot(hero.Velocity,-cameraRight)>13;
            if(leftLean&&leftCruise&&launchCount==1)break;
        }
        if(!leftLean||!leftCruise||prematureAcceleration||launchCount!=1||
            launchMarker-start<PeakAnimationTiming.HoverLaunch-.035f||launchMarker-start>PeakAnimationTiming.HoverLaunch+.1f){
            Log("FAILED left directional flight: lean="+leftLean+" cruise="+leftCruise+" premature="+prematureAcceleration+" launch="+(launchMarker-start)+" count="+launchCount+" speed="+hero.Speed);Application.Quit(1);yield break;
        }
        yield return Shot("21_left_bank");
        float reverseStart=Time.time;bool rightLean=false,sawUTurn=false,rightCruise=false;
        hero.TestPose(28,4,true,Vector2.right,false);
        for(int i=0;i<42;i++){
            yield return null;
            rightLean|=recovered.DirectionalBlend.x>.1f&&recovered.Bank<=-5;
            sawUTurn|=hero.UTurnActive;
            rightCruise=Vector3.Dot(hero.Velocity,cameraRight)>13&&recovered.Glide>0&&fx.WindTrailActive;
            if(rightLean&&sawUTurn&&rightCruise&&turnCount==1&&!hero.UTurnActive)break;
        }
        hero.AnimationEvent-=FlightMarker;
        if(!rightLean||!sawUTurn||!rightCruise||hero.UTurnActive||turnCount!=1||launchCount!=1||
            turnMarker-reverseStart<PeakAnimationTiming.UTurn-.035f||turnMarker-reverseStart>PeakAnimationTiming.UTurn+.1f){
            Log("FAILED right directional flight: lean="+rightLean+" reversal="+sawUTurn+" cruise="+rightCruise+" marker="+(turnMarker-reverseStart)+" count="+turnCount+" velocity="+hero.Velocity);Application.Quit(1);yield break;
        }
        Log("original hover launch and reversal marker timing OK");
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
        yield return PeakRagdollAutotest.Run(game,hero,Shot,Log);
        yield return PeakCarryAutotest.Run(game,hero,Shot,Log);
        // Real streamed facade collision opens after damage; vehicle destruction and pooled original shards.
        game.Travel(new Vector3(0,35,0));hero.TestPose(25,2,true,Vector2.zero,false);
        for(int i=0;i<45;i++)yield return null;
        var wall=game.City.FindBreakable(hero.transform.position,OverPeak.World.CityBreakableSection.Kind.Facade,600);
        if(!wall||!wall.CollisionEnabled){Log("FAILED loaded facade section");Application.Quit(1);yield break;}
        Physics.SyncTransforms();
        if(!Physics.Raycast(wall.transform.position+wall.SurfaceNormal*.5f,-wall.SurfaceNormal,out var wallHit,1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||wallHit.collider.GetComponentInParent<OverPeak.World.CityBreakableSection>()!=wall){Log("FAILED intact facade collision");Application.Quit(1);yield break;}
        int chipBefore=game.IncidentFx.StructureChipEvents;
        wall.Impact(25,wallHit.point,-wall.SurfaceNormal);
        if(wall.Broken||!wall.CollisionEnabled||wall.DamageStage!=1||game.IncidentFx.StructureChipEvents!=chipBefore+1){Log("FAILED staged facade impact");Application.Quit(1);yield break;}
        for(float until=Time.time+.11f;Time.time<until;)yield return null;
        wall.Impact(200,wall.transform.position,Vector3.forward);Physics.SyncTransforms();
        if(!wall.Broken||wall.CollisionEnabled){Log("FAILED breakable facade");Application.Quit(1);yield break;}
        if(Physics.Raycast(wall.transform.position+wall.SurfaceNormal*.5f,-wall.SurfaceNormal,out var afterHit,1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)&&afterHit.collider.GetComponentInParent<OverPeak.World.CityBreakableSection>()==wall){Log("FAILED facade collision still active");Application.Quit(1);yield break;}
        game.Travel(new Vector3(-250,75,-6250));hero.TestPose(265,6,true,Vector2.zero,false);
        for(int i=0;i<50;i++)yield return null;
        var bridge=game.City.FindBreakable(hero.transform.position,OverPeak.World.CityBreakableSection.Kind.BridgeGuardrail,700);
        if(!bridge||!bridge.CollisionEnabled){Log("FAILED loaded bridge guardrail");Application.Quit(1);yield break;}
        bridge.Impact(28,bridge.transform.position,-bridge.SurfaceNormal);
        if(bridge.Broken||!bridge.CollisionEnabled||bridge.DamageStage!=1){Log("FAILED staged bridge guardrail");Application.Quit(1);yield break;}
        for(float until=Time.time+.11f;Time.time<until;)yield return null;
        bridge.Impact(200,bridge.transform.position,Vector3.forward);
        if(!bridge.Broken||bridge.CollisionEnabled){Log("FAILED bridge section destruction");Application.Quit(1);yield break;}
        var wreck=GameObject.CreatePrimitive(PrimitiveType.Cube);wreck.transform.position=hero.transform.position+Vector3.up;
        var wreckActor=CityInteractable.Attach(wreck,CityInteractable.Kind.Vehicle,wreck.GetComponent<Collider>(),"Test wreck");
        wreckActor.Impact(220,Vector3.forward);
        if(!wreckActor.IsDamaged||!wreckActor.VisualDestroyed||wreck.GetComponent<Collider>().enabled||game.IncidentFx.RecoveredFragmentCount!=8||game.IncidentFx.ActiveDebrisCount>game.IncidentFx.DebrisCapacity||game.IncidentFx.DebrisCapacity!=24){Log("FAILED vehicle destruction or recovered debris pool");Application.Quit(1);yield break;}
        wreckActor.ResetForPool();if(wreckActor.VisualDestroyed||!wreck.GetComponent<Collider>().enabled){Log("FAILED reset pooled wreck");Application.Quit(1);yield break;}
        Destroy(wreck);Log("facade bridge vehicle and bounded recovered debris OK");yield return Shot("24_bridge_destruction");
        bool deepDestruction=false;
        yield return DeepDestructionAutotest.Run(game,hero,dir,ok=>deepDestruction=ok);
        if(!deepDestruction){Log("FAILED deeper destruction runtime checks");Application.Quit(1);yield break;}
        Log("staged facade guardrail damage, streetlamp fracture, real vehicle panel dent and collision glass, bounded pooled debris OK");
        // Verified actual municipal vehicle art/geometry and real directed road routing.
        game.Travel(new Vector3(0,8,0));hero.TestPose(0,0,true,Vector2.zero,false);
        for(int i=0;i<35;i++)yield return null;
        if(!game.Life.Transport.TestResponderFleet()){Log("FAILED emergency mesh equipment, lights, siren or Strada van art");Application.Quit(1);yield break;}
        bool routed=false;Vector3 call=hero.transform.position;
        foreach(var lane in game.Life.lanes)
        {
            var mid=(lane.a+lane.b)*.5f;if((mid-call).sqrMagnitude>130*130||Mathf.Abs(mid.y)>3)continue;
            if(game.Life.TryResponderPath(mid,null,out var route)&&route.Length>=2){call=mid;routed=true;break;}
        }
        if(!routed){Log("FAILED directed responder routing");Application.Quit(1);yield break;}
        game.Travel(call+Vector3.up*4);hero.TestPose(0,0,true,Vector2.zero,false);
        for(int i=0;i<12;i++)yield return null;
        game.Life.ReportCrime(call,100);game.Life.ReportEmergency(call,false);
        if(game.Life.Transport.WantedLevel<=0){Log("FAILED police wanted response");Application.Quit(1);yield break;}
        bool yielding=false;
        for(int i=0;i<90;i++){yield return null;yielding|=game.Life.Transport.TestResponderYield();}
        if(game.Life.Transport.ActivePolice<1||game.Life.Transport.ActiveEmergency<1||game.Life.Transport.ActiveAmbulance<1||!yielding){Log("FAILED active police/ambulance routing or civilian yield "+yielding);Application.Quit(1);yield break;}
        game.Life.ReportEmergency(call,true);
        for(int i=0;i<45&&game.Life.Transport.ActiveFire<1;i++)yield return null;
        if(game.Life.Transport.ActiveFire<1||!game.Life.Transport.TestActiveResponder(EmergencyVehicleVisual.Service.Fire,out _,out _)){Log("FAILED fire-engine dispatch");Application.Quit(1);yield break;}
        // Capture actual active vehicles with the game camera at street scale,
        // retaining camera state and the gameplay HUD for subsequent tests.
        bool CaptureResponder(EmergencyVehicleVisual.Service service,string name)
        {
            if(!game.Life.Transport.TestActiveResponder(service,out var at,out var forward))return false;
            var cam=hero.View;var pos=cam.transform.position;var rot=cam.transform.rotation;float fov=cam.fieldOfView;
            var target=cam.targetTexture;var previous=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);
            Texture2D image=null;
            try{
                var side=Vector3.Cross(Vector3.up,forward).normalized;
                float range=service==EmergencyVehicleVisual.Service.Fire?8.0f:5.0f;
                var aim=at+Vector3.up*1.25f;
                var place=at+forward*range*.85f+side*range+Vector3.up*(service==EmergencyVehicleVisual.Service.Fire?3.4f:2.25f);
                // Find a clear angle without moving the vehicle or hiding city traffic.
                float best=-1;foreach(float angle in new[]{42f,-42f,66f,-66f,120f,-120f,155f,-155f})
                {
                    var candidate=at+Quaternion.AngleAxis(angle,Vector3.up)*forward*range*1.28f+Vector3.up*(service==EmergencyVehicleVisual.Service.Fire?3.4f:2.25f);
                    if(Physics.CheckSphere(candidate,.30f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                    float visible=0;
                    foreach(var point in new[]{aim,aim+forward*1.3f,aim-forward*1.3f,aim+Vector3.up*.85f})
                    {
                        if(!Physics.Linecast(candidate,point,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))visible++;
                        else if(hit.collider.GetComponentInParent<EmergencyVehicleVisual>()?.Kind==service)visible++;
                    }
                    if(visible>best){best=visible;place=candidate;}if(visible>=4)break;
                }
                cam.transform.SetPositionAndRotation(place,Quaternion.LookRotation(aim-place));
                cam.fieldOfView=48;cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
                image=new Texture2D(1280,720,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();
                File.WriteAllBytes(Path.Combine(dir,name+".png"),image.EncodeToPNG());return true;
            }
            finally{if(image)Destroy(image);cam.targetTexture=target;RenderTexture.active=previous;cam.fieldOfView=fov;cam.transform.SetPositionAndRotation(pos,rot);RenderTexture.ReleaseTemporary(rt);}
        }
        yield return new WaitForEndOfFrame();
        if(!CaptureResponder(EmergencyVehicleVisual.Service.Police,"25a_police_cruiser")||!CaptureResponder(EmergencyVehicleVisual.Service.Ambulance,"25b_ambulance")||!CaptureResponder(EmergencyVehicleVisual.Service.Fire,"25c_fire_engine")){Log("FAILED responder visual capture");Application.Quit(1);yield break;}
        Log("realistic emergency equipment, alternating lights, original sirens and yield OK");
        Log("police and emergency responder routing OK");yield return Shot("25_street_response");
        // Controlled combat target; no story mode.
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(0,0,true,Vector2.zero,false);
        for(int i=0;i<30;i++)yield return null;
        var enemy=GameObject.CreatePrimitive(PrimitiveType.Sphere);enemy.transform.position=hero.transform.position+Vector3.up+hero.transform.forward*1.7f;
        var enemyState=enemy.AddComponent<PatrolDrone>();enemyState.health=1000;Physics.SyncTransforms();
        hero.TestMelee(false);float melee=hero.LastMeleeDamage;
        if(hero.LastMeleeHits!=1||hero.ComboCount!=1||melee<=0||enemyState.health>=1000||enemyState.StaggerUntil<=Time.time){Log("FAILED first aerial combo");Application.Quit(1);yield break;}
        hero.TestMelee(false);if(hero.ComboCount!=2||hero.LastMeleeDamage<=melee){Log("FAILED second combo");Application.Quit(1);yield break;}
        hero.TestMelee(false);if(hero.ComboCount!=3||hero.LastMeleeHits!=1){Log("FAILED third combo");Application.Quit(1);yield break;}
        hero.TestMelee(true);if(hero.ComboCount!=0||hero.LastMeleeDamage<=melee*1.5f){Log("FAILED charged punch");Application.Quit(1);yield break;}
        Destroy(enemy);
        // The recovered charged-punch clip owns the combat lock for its complete
        // duration. Verify that lock, then test the beam after it actually expires.
        float chargeEnds=hero.AttackTime;
        if(chargeEnds>Time.time+.035f){
            hero.TestHoldBeam(true);yield return null;
            if(hero.BeamActive||hero.BeamLinesActive){Log("FAILED laser bypassed active charged punch");Application.Quit(1);yield break;}
        }
        hero.TestHoldBeam(false);
        float waitEnds=Time.time+8;
        while(Time.time<=chargeEnds&&Time.time<waitEnds)yield return null;
        if(Time.time<chargeEnds||hero.MeleeImpactPending){Log("FAILED charged punch never released laser lock");Application.Quit(1);yield break;}
        hero.TestHoldBeam(true);yield return null;yield return new WaitForEndOfFrame();
        if(!hero.BeamActive||!hero.BeamLinesActive||hero.BeamEnergy>=1){Log("FAILED laser did not activate after charge lock: energy="+hero.BeamEnergy+" attackEnds="+chargeEnds+" now="+Time.time);Application.Quit(1);yield break;}
        // Advance the actual energy policy in bounded frame-sized steps without
        // rendering another four seconds of identical frames on the CI runner.
        for(int i=0;i<125&&!hero.BeamCooling;i++)hero.TestCombatBeam(1f/30f,true);
        if(!hero.BeamCooling||hero.BeamEnergy>.01f||hero.BeamActive){Log("FAILED laser overheat: active="+hero.BeamActive+" cooling="+hero.BeamCooling+" energy="+hero.BeamEnergy);Application.Quit(1);yield break;}
        for(int i=0;i<60;i++)hero.TestCombatBeam(1f/30f,true);
        if(!hero.BeamCooling||hero.BeamActive||hero.BeamEnergy<.35f){Log("FAILED laser held during cooling");Application.Quit(1);yield break;}
        hero.TestHoldBeam(false);yield return null;
        if(hero.BeamCooling||hero.BeamEnergy<.35f){Log("FAILED laser release to recharge");Application.Quit(1);yield break;}
        hero.TestHoldBeam(true);yield return null;yield return new WaitForEndOfFrame();
        if(!hero.BeamActive||!hero.BeamLinesActive){Log("FAILED laser did not rearm after release");Application.Quit(1);yield break;}
        hero.TestHoldBeam(false);yield return null;
        Log("charged punch lock, laser overheat and release-to-rearm OK");
        if(!game.Patrol.StartBossEncounter()){Log("FAILED start boss challenge");Application.Quit(1);yield break;}
        for(int i=0;i<90;i++){yield return null;if(game.Patrol.Drone&&game.Patrol.Drone.IsBoss)break;}
        var boss=game.Patrol.Drone;
        if(!game.Patrol.BossActive||!boss||!boss.IsBoss||game.Patrol.BossPhase!=1){Log("FAILED boss spawn");Application.Quit(1);yield break;}
        boss.React(boss.health*.5f,Vector3.forward);if(game.Patrol.BossPhase!=2){Log("FAILED boss phase 2");Application.Quit(1);yield break;}
        boss.React(boss.health*.6f,Vector3.forward);if(game.Patrol.BossPhase!=3){Log("FAILED boss phase 3");Application.Quit(1);yield break;}
        yield return Shot("26_boss_encounter");int wins=game.Patrol.BossVictories;boss.React(10000,Vector3.forward);
        for(int i=0;i<5;i++)yield return null;
        if(game.Patrol.BossActive||game.Patrol.BossVictories!=wins+1){Log("FAILED boss victory");Application.Quit(1);yield break;}
        Log("combo charge laser and three-phase boss OK");
        game.Travel(new Vector3(0,15,0));hero.TestPose(25,4,true,Vector2.zero,false);
        game.Look.SetWeather(CityLook.Weather.Rain);for(int i=0;i<60;i++)yield return null;
        if(game.Look.CurrentWeather!=CityLook.Weather.Rain||game.Look.Wetness<=.01f||game.Look.RainParticleCount>game.Look.RainParticleBudget){Log("FAILED rainy weather budget");Application.Quit(1);yield break;}
        yield return Shot("27_rain");game.Look.SetWeather(CityLook.Weather.Storm);for(int i=0;i<40;i++)yield return null;
        if(game.Look.CurrentWeather!=CityLook.Weather.Storm||game.Look.RainParticleCount>game.Look.RainParticleBudget){Log("FAILED storm");Application.Quit(1);yield break;}
        yield return Shot("28_storm");game.Look.SetWeather(CityLook.Weather.Clear);Log("weather and bounded rain effects OK");
        ui.OpenHero();yield return Shot("33_hero_menu");ui.OpenWardrobe();yield return Shot("34_wardrobe");ui.OpenSkills();yield return Shot("35_skills");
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
