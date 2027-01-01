#if PEAK_AUTOTEST
using System.Collections;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace OverPeak.Sandbox
{
    // Compiled only into the CI test player: visits viewpoints, saves pictures and measures the city loader.
    public sealed partial class SandboxGame
    {
        private static readonly (string name,Vector3 at,float yaw,float pitch,bool fly,bool night)[] TestViews=
        {
            ("01_times_square_street",new Vector3(0,.5f,0),25,-4,false,false),
            ("02_times_square_air",new Vector3(40,70,-150),10,14,true,false),
            ("03_empire_state",new Vector3(-250,230,-1450),150,8,true,false),
            ("04_midtown_from_park",new Vector3(250,170,1900),195,10,true,false),
            ("05_central_park",new Vector3(900,420,900),20,28,true,false),
            ("06_soho_street",new Vector3(-1250,.5f,-3750),30,-6,false,false),
            ("07_downtown",new Vector3(-2100,260,-6700),35,8,true,false),
            ("08_brooklyn_bridge",new Vector3(-250,75,-6250),265,6,true,false),
            ("09_liberty",new Vector3(-4750,70,-7350),215,2,true,false),
            ("10_brooklyn_rows",new Vector3(900,55,-9700),330,18,true,false),
            ("11_queens_houses",new Vector3(11800,45,-4200),60,20,true,false),
            ("12_high_over_manhattan",new Vector3(-900,800,-4200),28,24,true,false),
            ("13_night_midtown",new Vector3(-300,210,-900),60,10,true,true),
            ("14_night_street",new Vector3(0,.5f,0),205,-4,false,true),
        };
        private bool autoTestStarted;
        private void TickAutoTest(){if(!autoTestStarted){autoTestStarted=true;StartCoroutine(AutoTest());}}
        private IEnumerator AutoTest()
        {
            string dir=System.Environment.GetEnvironmentVariable("PEAK_SHOTS")??"shots";Directory.CreateDirectory(dir);
            Time.captureDeltaTime=1/30f;automaticWeather=false;SetWeather(0);ApplyQuality(2);
            foreach(var v in TestViews)
            {
                if(night!=v.night){night=v.night;ApplyTime();}
                if(flying!=v.fly)ToggleFlight();
                yaw=v.yaw;pitch=v.pitch;health=maxHealth;
                var clock=Stopwatch.StartNew();
                Teleport(v.at);if(!v.fly)Teleport(StreetStart());
                long load=clock.ElapsedMilliseconds;
                for(int i=0;i<40;i++)yield return null;
                if(!v.fly)canvas.enabled=true;else canvas.enabled=v.name.StartsWith("02");
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir,v.name+".png"));
                UnityEngine.Debug.Log("PeakTest: "+v.name+" load="+load+"ms at "+hero.position+" street="+city?.StreetName(hero.position)+" cars="+streetCars.FindAll(c=>c.segment>=0).Count+" | "+city?.Stats);
                yield return null;yield return null;
            }
            if(city==null){UnityEngine.Debug.Log("PeakTest: DONE trial");Application.Quit();yield break;}
            night=false;ApplyTime();if(!flying)ToggleFlight();
            Teleport(new Vector3(-2300,160,-7000));yaw=29;pitch=0;hyperFlight=true;sprint=true;touchMove=Vector2.up;
            int soft=0,shot=0;
            for(int i=0;i<900;i++)
            {
                if(i==450)yaw+=180;
                health=maxHealth;
                if(!city.IsSolid(hero.position))soft++;
                if(i%150==149){yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(dir,"20_flight_"+shot+++".png"));UnityEngine.Debug.Log("PeakTest: flight "+i+" at "+hero.position+" speed="+airVelocity.magnitude+" soft="+soft+" worstTick="+worstCityTick+"ms | "+city.Stats);}
                yield return null;
            }
            UnityEngine.Debug.Log("PeakTest: DONE soft="+soft+" worstTick="+worstCityTick+"ms managedMB="+System.GC.GetTotalMemory(false)/1048576);
            Application.Quit();
        }
        private double worstCityTick;
        private void MeasuredCityTick()
        {
            var t=Stopwatch.StartNew();city.Tick(hero.position,cameraRig.position,cameraRig.forward,cityVelocity);
            if(Time.frameCount>60)worstCityTick=System.Math.Max(worstCityTick,t.Elapsed.TotalMilliseconds);
        }
    }
}
#endif
