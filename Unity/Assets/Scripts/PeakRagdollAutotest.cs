#if PEAK_AUTOTEST
using System;
using System.Collections;
using UnityEngine;

// Exercises the same CityInteractable.Impact / TryHold / SafeRelease path
// as mobile input, on a real recovered skin and streamed NYC street geometry.
public static class PeakRagdollAutotest
{
    static bool Fail(Action<string> log,string reason)
    {
        log("FAILED articulated civilian "+reason);Application.Quit(1);return false;
    }
    public static IEnumerator Run(CityGame game,PeakPlayer hero,Func<string,IEnumerator> shot,Action<string> log)
    {
        if(!game.Life.SafeSpot(hero.transform.position,out var spot))
        {Fail(log,"no real safe sidewalk");yield break;}
        Vector3 direction=Vector3.zero;
        for(int i=0;i<8;i++)
        {
            Vector3 d=Quaternion.Euler(0,i*45,0)*Vector3.forward;
            if(!Physics.SphereCast(spot+Vector3.up*.75f,.28f,d,out _,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {direction=d;break;}
        }
        if(direction.sqrMagnitude<.5f){Fail(log,"no impact clearance");yield break;}
        var root=new GameObject("CI original jointed pedestrian");
        root.transform.position=spot;root.transform.rotation=Quaternion.LookRotation(direction);
        var recovered=RecoveredPedestrian.TryCreateNamed("Male_01",root.transform,1.75f);
        if(!recovered||!recovered.Ready){UnityEngine.Object.Destroy(root);Fail(log,"original rig missing");yield break;}
        var shape=root.AddComponent<CapsuleCollider>();shape.height=1.65f;shape.radius=.28f;shape.center=Vector3.up*.83f;
        var actor=CityInteractable.Attach(root,CityInteractable.Kind.Person,shape,"Jointed pedestrian test");
        game.Travel(spot-direction*1.9f+Vector3.up*.15f);
        hero.TestPose(Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg,0,false,Vector2.zero,false);
        hero.TestSide=true;hero.TestAngle=75;hero.TestRange=5.6f;hero.TestAim=.8f;
        for(int i=0;i<5;i++)yield return null;
        actor.ResetForPool();
        int before=PeakPedestrianRagdoll.ActiveSlots;
        actor.Impact(23,direction);
        int slot=actor.RagdollSlotId;
        if(!actor.RagdollActive||actor.RagdollJointCount!=10||!actor.RagdollLimitsValid||!actor.Detached||shape.enabled||
            PeakPedestrianRagdoll.ActiveSlots!=before+1||PeakPedestrianRagdoll.AllocatedSlots>PeakPedestrianRagdoll.Capacity||actor.CanRecycle)
        {UnityEngine.Object.Destroy(root);Fail(log,"joint creation, cap or collision state");yield break;}
        var start=actor.RagdollHip;
        for(int i=0;i<16&&actor.RagdollActive;i++)yield return new WaitForFixedUpdate();
        if(!actor.RagdollActive||Vector3.Distance(start,actor.RagdollHip)<.16f||actor.RagdollPoseChange<3)
        {UnityEngine.Object.Destroy(root);Fail(log,"no articulated travel or angular response");yield break;}
        yield return shot("94_civilian_jointed_fall");
        for(int i=0;i<520&&actor.RagdollActive;i++)yield return new WaitForFixedUpdate();
        if(actor.RagdollActive||!actor.RagdollRecovered||!shape.enabled||PeakPedestrianRagdoll.ActiveSlots!=before||
            !actor.Detached||actor.CanRecycle||recovered.CurrentActionSource!=1843)
        {UnityEngine.Object.Destroy(root);Fail(log,"grounded stand recovery active="+actor.RagdollActive+" recovered="+actor.RagdollRecovered+" action="+recovered.CurrentActionSource);yield break;}
        game.Travel(actor.transform.position-direction*1.8f+Vector3.up*.1f);
        hero.TestPose(Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg,0,false,Vector2.zero,false);
        hero.TestSide=true;hero.TestAngle=75;hero.TestRange=5.6f;hero.TestAim=.8f;
        for(int i=0;i<20;i++)yield return null;
        yield return shot("95_civilian_stand_recovery");
        actor.ResetForPool();root.transform.SetPositionAndRotation(spot,Quaternion.LookRotation(direction));
        actor.Impact(23,direction);
        if(!actor.RagdollActive||actor.RagdollSlotId!=slot||!actor.TryHold()||actor.RagdollActive||!actor.IsHeld||PeakPedestrianRagdoll.ActiveSlots!=before)
        {UnityEngine.Object.Destroy(root);Fail(log,"reuse or pickup during ragdoll");yield break;}
        actor.Reserved=true;actor.SafeRelease(spot);
        if(actor.IsHeld||actor.RagdollActive||PeakPedestrianRagdoll.ActiveSlots!=before)
        {UnityEngine.Object.Destroy(root);Fail(log,"reserved rescue safe release");yield break;}
        actor.ResetForPool();
        if(actor.Detached||actor.IsHeld||actor.Reserved||actor.RagdollRecovered||!shape.enabled)
        {UnityEngine.Object.Destroy(root);Fail(log,"pool reset");yield break;}
        UnityEngine.Object.Destroy(root);hero.TestSide=false;
        log("articulated civilian joint limits, bounded pool, impact, original stand and rescue compatibility OK");
    }
}
#endif
