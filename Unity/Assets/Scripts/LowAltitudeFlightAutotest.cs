#if PEAK_AUTOTEST
using System;
using System.Collections;
using UnityEngine;

// The presentation matrix uses normal flight input through PeakPlayer and
// real resident NYC geometry. No synthetic surface plane or fake emit events.
public static class LowAltitudeFlightAutotest
{
    public static IEnumerator Run(CityGame game,PeakPlayer hero,Func<string,IEnumerator> shot,Action<string> log)
    {
        var fx=hero.GetComponent<LowAltitudeFlightEffects>();
        if(!fx||!LowAltitudeFlightEffects.PolicySelfTest()){log("FAILED low-flight wake setup and policy");Application.Quit(1);yield break;}
        game.Travel(new Vector3(0,3,0));hero.TestPose(0,0,true,Vector2.zero,false);
        hero.TestSide=false;for(int i=0;i<16;i++)yield return null;
        const int scenery=Physics.DefaultRaycastLayers&~(1<<4);
        Vector3 street=default,streetDirection=default,facade=default,facadeDirection=default;float bestStreet=float.MaxValue,bestWall=float.MaxValue;
        foreach(var lane in game.Life.lanes)
        {
            Vector3 delta=Vector3.ProjectOnPlane(lane.b-lane.a,Vector3.up);
            if(delta.magnitude<55||Mathf.Abs(lane.a.y)>.5f||Mathf.Abs(lane.b.y)>.5f)continue;
            Vector3 forward=delta.normalized,side=Vector3.Cross(Vector3.up,forward);
            Vector3 start=lane.a+forward*4+Vector3.up*2.4f;
            if(start.sqrMagnitude>700*700)continue;
            for(int s=-2;s<=2;s++){
                Vector3 p=start+side*s*(lane.width*.25f+.45f);
                float score=p.sqrMagnitude;
                if(Physics.CheckSphere(p+Vector3.up*.8f,.65f,scenery,QueryTriggerInteraction.Ignore)||
                    Physics.SphereCast(p+Vector3.up*.8f,.6f,forward,out _,40,scenery,QueryTriggerInteraction.Ignore))continue;
                var initial=fx.TestProbe(p,forward,32);
                var middle=fx.TestProbe(p+forward*20,forward,32);
                if(initial.kind==LowAltitudeFlightEffects.WakeSurface.Street&&middle.kind==initial.kind&&initial.surface>.10f&&middle.surface>.10f&&score<bestStreet)
                {bestStreet=score;street=p;streetDirection=forward;}
                if(initial.wall>.12f&&middle.wall>.12f&&score<bestWall)
                {bestWall=score;facade=p;facadeDirection=forward;}
            }
        }
        if(bestStreet==float.MaxValue||bestWall==float.MaxValue){log("FAILED no clear actual NYC street/facade for low-flight test street="+bestStreet+" wall="+bestWall);Application.Quit(1);yield break;}
        float Yaw(Vector3 d)=>Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
        IEnumerator Fly(Vector3 p,Vector3 d,Func<bool> visible)
        {
            game.Travel(p);hero.TestPose(Yaw(d),0,true,Vector2.up,false);hero.TestSide=false;
            for(int i=0;i<65;i++){yield return null;if(visible())yield break;}
        }
        int streets=fx.StreetBursts;
        yield return Fly(street,streetDirection,()=>fx.SurfaceParticles>=6&&fx.StreetBursts>streets&&fx.ActiveSurface==LowAltitudeFlightEffects.WakeSurface.Street);
        if(fx.ActiveSurface!=LowAltitudeFlightEffects.WakeSurface.Street||fx.StreetBursts<=streets||fx.SurfaceParticles<2||fx.SurfaceParticles>LowAltitudeFlightEffects.SurfaceLimit(game.City.Quality)){
            log("FAILED real street flight dust speed="+hero.Speed+" particles="+fx.SurfaceParticles+" strength="+fx.SurfaceStrength+" from="+street+" at="+hero.transform.position);Application.Quit(1);yield break;}
        yield return shot("79a_low_street_dust");
        int walls=fx.WallBursts;
        yield return Fly(facade,facadeDirection,()=>fx.WallParticles>=3&&fx.WallBursts>walls&&fx.WallStrength>0);
        if(fx.WallBursts<=walls||fx.WallParticles==0||fx.WallParticles>LowAltitudeFlightEffects.WallLimit(game.City.Quality)||fx.EnvironmentalWind<=0){
            log("FAILED real building fly-by wind pos="+hero.transform.position+" candidate="+facade+" strength="+fx.WallStrength+" particles="+fx.WallParticles);Application.Quit(1);yield break;}
        yield return shot("79b_facade_wind");
        // The Hudson route samples are already validated against actual NYC
        // backdrop land triangles by Tools/nyc/build_transport_routes.py.
        var river=new Vector3(-2818,2.15f,-2390);var riverDirection=new Vector3(.051f,0,1).normalized;
        game.Travel(river);hero.TestPose(0,0,true,Vector2.zero,false);for(int i=0;i<12;i++)yield return null;
        var waterProbe=fx.TestProbe(river,riverDirection,32);
        if(waterProbe.kind!=LowAltitudeFlightEffects.WakeSurface.Water||waterProbe.surface<=.10f){
            log("FAILED actual Hudson river detection "+waterProbe.kind+" strength="+waterProbe.surface);Application.Quit(1);yield break;}
        int water=fx.WaterBursts;
        yield return Fly(river,riverDirection,()=>fx.SurfaceParticles>=10&&fx.WaterBursts>water&&fx.ActiveSurface==LowAltitudeFlightEffects.WakeSurface.Water);
        if(fx.ActiveSurface!=LowAltitudeFlightEffects.WakeSurface.Water||fx.WaterBursts<=water||fx.SurfaceParticles<2||fx.SurfaceParticles>LowAltitudeFlightEffects.SurfaceLimit(game.City.Quality)){
            log("FAILED actual Hudson water spray speed="+hero.Speed+" particles="+fx.SurfaceParticles+" strength="+fx.SurfaceStrength);Application.Quit(1);yield break;}
        yield return shot("79c_hudson_water_spray");
        // Teleport away and verify the real pools and gating, not merely policy.
        game.Travel(river+Vector3.up*250);hero.TestPose(0,0,true,Vector2.up,true);water=fx.WaterBursts;walls=fx.WallBursts;streets=fx.StreetBursts;
        for(int i=0;i<30;i++)yield return null;
        if(fx.SurfaceParticles!=0||fx.WallParticles!=0||fx.EnvironmentalWind>0||fx.WaterBursts!=water||fx.WallBursts!=walls||fx.StreetBursts!=streets){
            log("FAILED high flight low-wake cleanup");Application.Quit(1);yield break;}
        game.Travel(river);hero.TestPose(0,0,true,Vector2.zero,false);for(int i=0;i<30;i++)yield return null;
        if(fx.ActiveSurface!=LowAltitudeFlightEffects.WakeSurface.None||fx.SurfaceParticles!=0||fx.WaterBursts!=water){
            log("FAILED hover emitted environmental wake");Application.Quit(1);yield break;}
        log("real street dust, facade wind and Hudson spray with altitude/hover gates and cleanup OK");
    }
}
#endif
