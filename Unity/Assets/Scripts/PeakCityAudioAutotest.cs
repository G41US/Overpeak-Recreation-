#if PEAK_AUTOTEST
using System;
using System.Collections;
using System.IO;
using UnityEngine;

public static class PeakCityAudioAutotest
{
    static void Fail(Action<string> log,string reason){log("FAILED city audio "+reason);Application.Quit(1);}
    public static IEnumerator Run(CityGame game,PeakPlayer hero,Func<string,IEnumerator> shot,Action<string> log,string directory)
    {
        var foley=PeakFoley.Instance;var city=foley?foley.CityAmbience:null;
        if(!city||city.VoiceCap!=6||foley.VoiceCap+city.VoiceCap!=22||!city.ValidateWaveforms(out var waves))
        {Fail(log,"bounded voices or original PCM waveform");yield break;}
        var street=PeakCityAmbience.Policy(2,0,CityDistricts.Kind.Midtown,FoleySurface.Hard,false,12,10,false);
        var park=PeakCityAmbience.Policy(2,0,CityDistricts.Kind.Park,FoleySurface.Dirt,false,3,4,false);
        var shore=PeakCityAmbience.Policy(2,0,CityDistricts.Kind.Waterfront,FoleySurface.Water,true,3,4,false);
        var high=PeakCityAmbience.Policy(650,0,CityDistricts.Kind.Midtown,FoleySurface.Hard,false,12,10,false);
        var night=PeakCityAmbience.Policy(2,0,CityDistricts.Kind.Midtown,FoleySurface.Hard,false,12,10,true);
        if(street.Street<.25f||street.Crowd<.24f||park.Park<.3f||park.Street>=street.Street||
           shore.Water<.3f||shore.Park>0||street.Park>0||street.Water>0||night.Crowd>=street.Crowd||
           high.Street>0||high.Crowd>0||high.Park>0||high.Water>0||high.AltitudeWind<.15f)
        {Fail(log,"area / night / height policy");yield break;}
        float old=PeakFoley.Volume;
        float timeScale=Time.timeScale;
        try
        {
            PeakFoley.SetVolume(.8f);
            // LowAltitudeFlightAutotest leaves the real Hudson crossing at
            // y=2.15 after its hover gate; assert the real positional water bed.
            for(int i=0;i<45;i++)yield return null;
            if(city.LastMix.Water<.15f||city.LoopVolume(3)<.06f||Vector3.Distance(city.LoopPosition(3),hero.transform.position)>95)
            {Fail(log,"actual waterfront bed mix="+city.LastMix.Water+" volume="+city.LoopVolume(3));yield break;}
            game.Travel(new Vector3(0,1,0));hero.TestPose(25,0,false,Vector2.zero,false);hero.TestSide=false;
            for(int i=0;i<150&&(city.LastScene.traffic<1||city.LastScene.people<1||city.LoopVolume(0)<.012f||city.LoopVolume(1)<.012f);i++)yield return null;
            if(city.LastScene.traffic<1||city.LastScene.people<1||city.LoopVolume(0)<.012f||city.LoopVolume(1)<.012f||
               city.MixedVoices>city.VoiceCap||Vector3.Distance(city.LoopPosition(0),hero.transform.position)>95||
               Vector3.Distance(city.LoopPosition(1),hero.transform.position)>95)
            {Fail(log,"actual resident road and crowd anchors traffic="+city.LastScene.traffic+" people="+city.LastScene.people);yield break;}
            yield return shot("96_living_city_audio_street");
            // Actual nearby event chosen from the living city, not a synthetic
            // emitter positioned on the hero. The reaction remains positional.
            var listener=hero.transform.position;var person=game.Life.TargetNear(CityInteractable.Kind.Person,listener,0,70);
            if(!person){Fail(log,"no resident reaction actor");yield break;}
            if(Vector3.Distance(person.transform.position,listener)>29)
            {
                game.Travel(person.transform.position-hero.transform.forward*2+Vector3.up*.1f);hero.TestPose(25,0,false,Vector2.zero,false);
                for(int i=0;i<10;i++)yield return null;
            }
            for(int i=0;i<195&&person&&(!city.ReactionReady||Time.time<person.FearUntil);i++)yield return null;
            bool Eligible(CityInteractable a)=>a&&a.isActiveAndEnabled&&!a.Detached&&!a.Reserved&&!a.IsHeld&&Vector3.Distance(a.transform.position,hero.transform.position)<36;
            if(!Eligible(person))person=game.Life.TargetNear(CityInteractable.Kind.Person,hero.transform.position,0,32);
            if(!Eligible(person)||!city.ReactionReady||Time.time<person.FearUntil){Fail(log,"no eligible resident reaction actor after wait");yield break;}
            int reactions=city.ReactionEvents;Vector3 at=person.transform.position;
            game.Life.ScareNearby(at,10);
            if(city.ReactionEvents!=reactions+1||Vector3.Distance(city.LastReactionPosition,at)>13)
            {Fail(log,"actual scare reaction event");yield break;}
            game.Life.ScareNearby(at,10);
            if(city.ReactionEvents!=reactions+1){Fail(log,"crowd reaction cooldown");yield break;}
            PeakFoley.SetVolume(0);yield return null;yield return null;
            if(city.MaxVolume>.001f||foley.ActualWindVolume>.001f||
               PeakCityAmbience.NotifyReaction(98765,hero.transform.position,PeakCityAmbience.Reaction.Cheer))
            {Fail(log,"SFX master mute");yield break;}
            PeakFoley.SetVolume(.8f);
            Time.timeScale=0;yield return null;yield return null;
            if(!city.Paused||PeakCityAmbience.NotifyReaction(98766,hero.transform.position,PeakCityAmbience.Reaction.Alarm))
            {Fail(log,"menu pause");yield break;}
            Time.timeScale=timeScale;yield return null;yield return null;
            if(city.Paused){Fail(log,"resume");yield break;}
            foley.ResetFoley();
            if(city.MixedVoices!=0||city.MaxVolume>.001f){Fail(log,"teleport pool cleanup");yield break;}
            game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(25,0,true,Vector2.zero,false);
            for(int i=0;i<60;i++)yield return null;
            if(city.LastMix.AltitudeWind<.15f||foley.AltitudeWindGain<.15f||foley.ActualWindVolume<.09f||
               city.MaxVolume>.004f||city.LastScene.traffic!=0||city.LastScene.people!=0)
            {Fail(log,"actual high-altitude hover wind and muted city beds");yield break;}
            city.WriteSourcePreview(Path.Combine(directory,"97_city_audio_original_source_preview.wav"),foley.OriginalWindSource);
            log("living city positional beds, original PCM, reactions, SFX mute/pause, altitude wind and cleanup OK "+waves);
        }
        finally{Time.timeScale=timeScale;PeakFoley.SetVolume(old);}
    }
}
#endif
