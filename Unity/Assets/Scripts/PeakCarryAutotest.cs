#if PEAK_AUTOTEST
using System;
using System.Collections;
using UnityEngine;

// Exercises production keyboard/touch pulse path and the actual recovered
// character/contact geometry in playable free roam; no mock physics solver.
public static class PeakCarryAutotest
{
    static CityInteractable Person(Vector3 at)
    {
        var root=new GameObject("Carry test original civilian");root.transform.position=at;
        if(!RecoveredPedestrian.TryCreateNamed("Male_01",root.transform,1.74f)){UnityEngine.Object.Destroy(root);return null;}
        var c=root.AddComponent<CapsuleCollider>();c.height=1.74f;c.radius=.28f;c.center=Vector3.up*.87f;
        return CityInteractable.Attach(root,CityInteractable.Kind.Person,c,"Carry test civilian");
    }
    static CityInteractable Vehicle(Vector3 at,bool truck)
    {
        var root=new GameObject(truck?"Carry test original truck":"Carry test Strada sedan");root.transform.position=at;
        GameObject visual;
        if(truck)
        {
            GameObject prefab=null;foreach(var model in Resources.LoadAll<GameObject>("Environment/RecoveredVehicles"))if(model.name=="Original_Truck"){prefab=model;break;}
            if(!prefab){UnityEngine.Object.Destroy(root);return null;}
            visual=UnityEngine.Object.Instantiate(prefab,root.transform,false);
            foreach(var col in visual.GetComponentsInChildren<Collider>())col.enabled=false;
        }
        else visual=StradaTrafficVisual.Create(3,root.transform,2,true,out _);
        if(!visual){UnityEngine.Object.Destroy(root);return null;}
        var renderers=visual.GetComponentsInChildren<Renderer>();if(renderers.Length==0){UnityEngine.Object.Destroy(root);return null;}
        var b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);
        float scale=(truck?8.2f:4.5f)/Mathf.Max(.1f,b.size.z);visual.transform.localScale*=scale;
        visual.transform.localPosition-=new Vector3(b.center.x-root.transform.position.x,b.min.y-root.transform.position.y,b.center.z-root.transform.position.z)*scale;
        var c=root.AddComponent<BoxCollider>();c.size=b.size*scale*.94f;c.center=Vector3.up*(b.size.y*scale*.5f);
        return CityInteractable.Attach(root,CityInteractable.Kind.Vehicle,c,truck?"Carry test truck":"Carry test sedan");
    }
    static void Fail(Action<string> log,string reason){log("FAILED physical carry: "+reason);Application.Quit(1);}
    public static IEnumerator Run(CityGame game,PeakPlayer hero,Func<string,IEnumerator> shot,Action<string> log)
    {
        var rig=hero.GetComponent<RecoveredFlightHero>();
        if(!rig||!rig.HasCarryHands){Fail(log,"recovered hands missing");yield break;}
        int signature=(int)PeakPowerLoadout.SelectedSignature;PeakPowerLoadout.SetSignature(0);
        game.Travel(new Vector3(-1900,650,-5200));hero.TestSide=false;hero.TestPose(0,0,true,Vector2.zero,false);
        for(int i=0;i<24;i++)yield return null;
        var npc=Person(hero.transform.position+Vector3.forward*3.1f+Vector3.up*.7f);
        if(!npc){Fail(log,"original civilian model");yield break;}
        Physics.SyncTransforms();hero.TestCarryPress();
        for(int i=0;i<25;i++)yield return null;
        if(hero.HeldWorld!=npc||!npc.CarryAttached||!npc.CarryReactionActive||npc.CarryReactionSource!=1768||rig.CarryGripError>.25f)
        {Fail(log,"close-range pulse/paired carry source or grip error "+rig.CarryGripError);yield break;}
        hero.TestPose(0,0,true,Vector2.up,false);for(int i=0;i<48;i++)yield return null;
        if(hero.HeldWorld!=npc||Vector3.Distance(npc.CarryWorldCenter,hero.transform.position)>2.8f||rig.CarryGripError>.25f)
        {Fail(log,"airborne person followed camera rather than wrists");yield break;}
        hero.TestPose(0,0,true,Vector2.zero,false);hero.TestSide=true;hero.TestAngle=54;hero.TestAim=1.25f;hero.TestRange=5.8f;yield return null;
        yield return shot("93_person_carry_flight");hero.TestSide=false;
        if(!hero.ReleaseHeldAt(npc,hero.transform.position+Vector3.right*2)||npc.IsHeld||npc.CarryReactionActive){Fail(log,"release reaction cleanup");yield break;}
        UnityEngine.Object.Destroy(npc.gameObject);yield return null;

        var sedan=Vehicle(hero.transform.position+Vector3.forward*5f+Vector3.up*.8f,false);
        if(!sedan||!hero.TestHold(sedan)){Fail(log,"actual Strada vehicle lift");yield break;}
        for(int i=0;i<40;i++)yield return null;
        float sedanMass=sedan.CarryMass,sedanSpeed=sedan.ThrowSpeed,sedanWindup=sedan.LiftWindup;
        if(hero.HeldWorld!=sedan||!sedan.CarryAttached||rig.CarryGripError>.23f||sedan.CarryWorldCenter.y<hero.transform.position.y+1.7f)
        {Fail(log,"vehicle underside hand alignment "+rig.CarryGripError);yield break;}
        hero.TestSide=true;hero.TestAim=2;hero.TestAngle=56;hero.TestRange=8;yield return null;yield return shot("94_vehicle_lift");hero.TestSide=false;
        hero.TestCarryPress();yield return null;if(!sedan.IsHeld){Fail(log,"throw skipped windup");yield break;}
        for(int i=0;i<30;i++)yield return null;
        if(hero.Holding||sedan.IsHeld||!sedan.Detached||sedan.Speed<8){Fail(log,"vehicle physical throw");yield break;}
        UnityEngine.Object.Destroy(sedan.gameObject);yield return null;

        var truck=Vehicle(hero.transform.position+Vector3.forward*6f+Vector3.up*.8f,true);
        if(!truck||!hero.TestHold(truck)){Fail(log,"actual truck lift");yield break;}
        for(int i=0;i<47;i++)yield return null;
        if(hero.HeldWorld!=truck||!truck.CarryAttached||!truck.HeavyCarry||truck.CarryMass<=sedanMass*1.8f||truck.ThrowSpeed>=sedanSpeed||truck.LiftWindup<=sedanWindup||rig.CarryGripError>.25f)
        {Fail(log,"weight-aware truck support");yield break;}
        hero.TestSide=true;hero.TestAim=2.45f;hero.TestAngle=57;hero.TestRange=11.5f;yield return null;yield return shot("95_heavy_truck_lift");hero.TestSide=false;
        hero.ReleaseHeldAt(truck,hero.transform.position+Vector3.forward*10);UnityEngine.Object.Destroy(truck.gameObject);yield return null;

        // Actual ground contact and a second pulse place a carried civilian
        // upright (rather than triggering the throw or dropping from height).
        game.Travel(new Vector3(0,2,0));hero.TestPose(0,0,false,Vector2.zero,false);
        for(int i=0;i<45;i++)yield return null;
        Vector3 ground=hero.transform.position;
        if(game.Life.SafeSpot(ground,out Vector3 safe)){game.Travel(safe+Vector3.up*.15f);hero.TestPose(0,0,false,Vector2.zero,false);}
        for(int i=0;i<20;i++)yield return null;
        var civilian=Person(hero.transform.position+hero.transform.right*1.1f);
        if(!civilian||!hero.TestHold(civilian)){Fail(log,"ground grab");yield break;}
        for(int i=0;i<32;i++)yield return null;
        if(!civilian.IsHeld||!civilian.CarryAttached){Fail(log,"ground carry obstruction");yield break;}
        hero.TestCarryPress();for(int i=0;i<10;i++)yield return null;
        if(hero.Holding||civilian.IsHeld||civilian.CarryReactionActive||Vector3.Dot(civilian.transform.up,Vector3.up)<.9f)
        {Fail(log,"safe upright set-down");yield break;}
        hero.TestSide=true;hero.TestAim=.9f;hero.TestRange=5.5f;hero.TestAngle=82;yield return null;yield return shot("96_person_safe_setdown");hero.TestSide=false;
        UnityEngine.Object.Destroy(civilian.gameObject);
        PeakPowerLoadout.SetSignature(signature);
        log("actual hero hand-aligned civilian carry, original paired poses, weight-aware vehicle lift and throw, safe set-down OK");
    }
}
#endif
