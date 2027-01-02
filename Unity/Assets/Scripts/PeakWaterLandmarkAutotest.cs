#if PEAK_AUTOTEST
using System;
using System.Collections;
using UnityEngine;

// The real city, real controller and actual carrier routes. No unit-test-only
// substitutes are inserted into the scene to make these screenshots.
public static class PeakWaterLandmarkAutotest
{
    public static IEnumerator Run(CityGame game,PeakPlayer hero,Func<string,IEnumerator> shot,Action<string> log)
    {
        var water=hero.GetComponent<PeakWaterMovement>();var transport=game.Life.Transport;var landmarks=game.LivingLandmarks;
        if(!water||!transport||!landmarks||PeakLandmarkMeshes.Count!=4||transport.BalloonCount!=2||transport.RailSectionCount<2||landmarks.CabinCount!=16)
        {log("FAILED recovered water/landmark package");Application.Quit(1);yield break;}
        game.SetNight(false);hero.TestSide=false;
        var river=new Vector3(-2818,2.15f,-2390);
        game.Travel(river);hero.TestPose(0,60,true,Vector2.up,false);int splashes=water.SplashCount;
        for(int i=0;i<90&&!water.InWater;i++)yield return null;
        if(!water.InWater||water.SplashCount<=splashes){log("FAILED open water entry/splash "+hero.transform.position+" "+water.SplashCount);Application.Quit(1);yield break;}
        yield return shot("93a_water_entry");
        for(int i=0;i<55&&!water.Submerged;i++)yield return null;
        if(!water.Submerged){log("FAILED real submerged movement "+hero.transform.position);Application.Quit(1);yield break;}
        for(int i=0;i<45;i++)yield return null;
        if(hero.transform.position.y<PeakWaterMovement.MinimumDepth-.25f||hero.transform.position.y>PeakWaterMovement.Surface-2.0f)
        {log("FAILED bounded depth "+hero.transform.position);Application.Quit(1);yield break;}
        hero.TestPose(0,0,true,Vector2.zero,false);hero.TestSide=true;hero.TestAngle=115;hero.TestRange=4.5f;hero.TestAim=1.0f;for(int i=0;i<10;i++)yield return null;
        var view=hero.View.GetComponent<PeakUnderwaterView>();
        if(!view||!view.UnderwaterRendering){log("FAILED actual underwater camera");Application.Quit(1);yield break;}
        yield return shot("93b_underwater");hero.TestSide=false;
        hero.TestPose(0,0,false,Vector2.zero,false);
        for(int i=0;i<150;i++){yield return null;if(water.InWater&&!water.Submerged&&Mathf.Abs(hero.transform.position.y-(PeakWaterMovement.Surface-1.15f))<.5f)break;}
        if(!water.InWater||water.Submerged){log("FAILED surface buoyancy "+hero.transform.position);Application.Quit(1);yield break;}
        Vector3 start=hero.transform.position;hero.TestPose(0,0,false,Vector2.up,false);for(int i=0;i<43;i++)yield return null;
        if(!water.InWater||Vector3.Distance(start,hero.transform.position)<2){log("FAILED surface swimming");Application.Quit(1);yield break;}
        yield return shot("93c_surface_swim");
        hero.TestPose(0,-65,true,Vector2.up,false);for(int i=0;i<90&&water.InWater;i++)yield return null;
        if(water.InWater){log("FAILED water exit");Application.Quit(1);yield break;}
        log("water entry splash, submerged motion/camera, buoyancy, surface swim and exit OK");
        // Actual released/damaged boat in the authored checked river path.
        if(!transport.TestCarrier("Boat",out var boat,out var hull,out var point)){log("FAILED actual boat actor");Application.Quit(1);yield break;}
        game.Travel(point+Vector3.up*5+Vector3.back*3);hero.TestPose(0,18,true,Vector2.zero,false);
        for(int i=0;i<60&&!boat.gameObject.activeSelf;i++)yield return null;
        if(!boat.gameObject.activeSelf||!hero.TestHold(boat)||!boat.IsHeld){log("FAILED boat lift integration");Application.Quit(1);yield break;}
        for(int i=0;i<45&&hero.HeldWorld==boat&&!boat.CarryAttached;i++)yield return null;
        if(hero.HeldWorld!=boat||!boat.CarryAttached){log("FAILED actual waterline boat carry acquisition");Application.Quit(1);yield break;}
        yield return shot("94a_held_boat");
        Vector3 release=hero.transform.position+Vector3.forward*3;release.y=PeakWaterMovement.Surface+.35f;
        if(!hero.ReleaseHeldAt(boat,release)||!boat.Detached||boat.IsHeld){log("FAILED released boat");Application.Quit(1);yield break;}
        for(int i=0;i<10;i++)yield return null;boat.Impact(500,Vector3.forward);for(int i=0;i<12;i++)yield return null;
        if(!hull.IsWreck||!hull.WreckVisible){log("FAILED boat wreck variant");Application.Quit(1);yield break;}
        yield return shot("94b_boat_wreck");
        var rail=transport.TestRail();if(!rail){log("FAILED checked railway portion");Application.Quit(1);yield break;}
        game.Travel(rail.transform.position+Vector3.up*5-rail.transform.forward*8);hero.TestPose(Mathf.Atan2(rail.transform.forward.x,rail.transform.forward.z)*Mathf.Rad2Deg,18,true,Vector2.zero,false);
        for(int i=0;i<18;i++)yield return null;
        var railCollider=rail.GetComponent<BoxCollider>();if(!rail.gameObject.activeSelf||!railCollider.enabled){log("FAILED rail near collision");Application.Quit(1);yield break;}
        rail.Hit(250);if(!rail.Broken||railCollider.enabled||transport.BrokenRailCount<1||!transport.TestRailStops(rail)){log("FAILED localized railway gap");Application.Quit(1);yield break;}
        yield return shot("95_rail_gap");log("actual boat hold and release, wreck mesh and localized railway damage OK");
        if(!transport.TestCarrier("Balloon",out var balloon,out var fabric,out var balloonPoint)){log("FAILED moving balloon");Application.Quit(1);yield break;}
        game.Travel(balloonPoint+Vector3.back*63+Vector3.up*12);hero.TestPose(0,-2,true,Vector2.zero,false);for(int i=0;i<18;i++)yield return null;
        if(!balloon.gameObject.activeSelf){log("FAILED visible balloon route");Application.Quit(1);yield break;}
        yield return shot("96a_balloon");balloon.Impact(500,Vector3.forward);for(int i=0;i<15;i++)yield return null;
        if(!fabric.IsWreck||!fabric.WreckVisible){log("FAILED damaged balloon geometry");Application.Quit(1);yield break;}yield return shot("96b_balloon_wreck");
        game.Travel(PeakLivingLandmarks.WheelSite+new Vector3(0,19,-58));hero.TestPose(0,-2,true,Vector2.zero,false);
        for(int i=0;i<18;i++)yield return null;float angle=landmarks.WheelAngle;for(int i=0;i<18;i++)yield return null;
        if(!landmarks.WheelActive||Mathf.Abs(Mathf.DeltaAngle(angle,landmarks.WheelAngle))<1||landmarks.NightLightsActive){log("FAILED animated observation wheel");Application.Quit(1);yield break;}
        yield return shot("97a_wheel_day");game.SetNight(true);for(int i=0;i<22;i++)yield return null;
        if(!landmarks.NightLightsActive){log("FAILED observation wheel lighting");Application.Quit(1);yield break;}yield return shot("97b_wheel_night");game.SetNight(false);
        game.Travel(PeakLivingLandmarks.HospitalEntrance+Vector3.forward*1.7f);hero.TestPose(180,0,false,Vector2.zero,false);for(int i=0;i<15;i++)yield return null;
        if(!landmarks.HospitalActive){log("FAILED medical pavilion");Application.Quit(1);yield break;}yield return shot("98a_hospital_entry");
        hero.TestPose(180,0,false,Vector2.up,false);
        for(int i=0;i<55&&!landmarks.IsInsideHospital;i++)yield return null;
        if(!landmarks.IsInsideHospital){log("FAILED walking through actual open medical pavilion entrance "+hero.transform.position);Application.Quit(1);yield break;}
        for(int i=0;i<14;i++)yield return null;hero.TestPose(180,0,false,Vector2.zero,false);for(int i=0;i<8;i++)yield return null;
        yield return shot("98b_hospital_interior");
        log("moving balloon/wreck, animated lit wheel and walkable medical pavilion OK");
    }
}
#endif
