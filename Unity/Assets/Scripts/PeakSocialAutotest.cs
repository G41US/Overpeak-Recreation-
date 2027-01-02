#if PEAK_AUTOTEST
using System;
using System.Collections;
using System.IO;
using UnityEngine;

// Actual recovered hero + civilian and real context touch path, grounded city geometry.
// No mocked transforms: assertions use visible rig joints and production IK results.
public static class PeakSocialAutotest
{
    public static IEnumerator Run(CityGame game,PeakPlayer hero,Func<string,IEnumerator> shot,Action<string> log,string dir)
    {
        bool Fail(string reason){log("FAILED paired social "+reason);Application.Quit(1);return false;}
        Vector3 road=hero.transform.position;float best=float.MaxValue;
        foreach(var lane in game.Life.lanes){
            var p=(lane.a+lane.b)*.5f;float d=p.sqrMagnitude;
            if(p.y>.5f||d>=best||Physics.CheckSphere(p+Vector3.up*1.15f,.7f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
            road=p;best=d;
        }
        game.Travel(road+Vector3.up*.30f);hero.TestPose(25,4,false,Vector2.zero,false);hero.TestSide=false;
        var body=hero.GetComponent<CharacterController>();var social=hero.Social;
        for(int i=0;i<90&&(!body.isGrounded||hero.Speed>1);i++)yield return null;
        if(!social||!body.isGrounded){Fail("grounded start");yield break;}
        Vector3 at=hero.transform.position;Vector3 p0=Vector3.zero;bool found=false;
        for(int i=0;i<12;i++){
            var pt=at+Quaternion.Euler(0,i*30,0)*Vector3.forward*1.25f;
            if(!Physics.Raycast(pt+Vector3.up*1.5f,Vector3.down,out var ground,3,Physics.DefaultRaycastLayers&~(1<<4),QueryTriggerInteraction.Ignore))continue;
            pt.y=ground.point.y+.08f;
            if(Mathf.Abs(pt.y-at.y)>.30f||Physics.CheckSphere(pt+Vector3.up*.9f,.37f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
            p0=pt;found=true;break;
        }
        if(!found){Fail("safe sidewalk test placement");yield break;}
        var root=new GameObject("CI recovered paired civilian");root.transform.position=p0;
        var ped=RecoveredPedestrian.TryCreateNamed("Male_01",root.transform,1.74f);
        var capsule=root.AddComponent<CapsuleCollider>();capsule.radius=.28f;capsule.height=1.65f;capsule.center=Vector3.up*.83f;
        var actor=CityInteractable.Attach(root,CityInteractable.Kind.Person,capsule,"Civilian");
        Physics.SyncTransforms();
        bool CleanupFail(string s){social.Cancel();UnityEngine.Object.Destroy(root);return Fail(s);}
        if(!ped||!ped.UsingOriginalGait){CleanupFail("recovered rig");yield break;}
        var face=ped.GetComponent<PedestrianFaceDriver>();
        if(!face||!face.HasOriginalShapes||!face.TestOriginalGeometry()||Resources.LoadAll<TextAsset>("PedestrianFaces").Length!=11){CleanupFail("eleven authored original face shapes");yield break;}
        var modes=new[]{PeakSocialInteractions.Gesture.Handshake,PeakSocialInteractions.Gesture.HighFive,PeakSocialInteractions.Gesture.Hug};
        var pads=new[]{PeakPlayer.Pad.SocialHandshake,PeakPlayer.Pad.SocialHighFive,PeakPlayer.Pad.SocialHug};
        int[] asrc={1737,1749,1751},bsrc={1738,1750,1752};
        int initial=social.Completed;
        for(int g=0;g<3;g++)
        {
            for(int i=0;i<65&&social.Candidate!=actor;i++)yield return null;
            var pad=hero.PadRect(pads[g]);
            if(social.Candidate!=actor||pad.width<12){CleanupFail("visible eligible gesture pad "+g+" available="+social.Available);yield break;}
            hero.TestSocialPointer(pad.center);yield return null;
            if(social.Target!=actor||!actor.Reserved||social.HeroSource!=asrc[g]||social.CivilianSource!=bsrc[g]||!ped.SocialPoseActive)
            {CleanupFail("source pair or real touch selection "+g);yield break;}
            bool contact=false;
            for(int i=0;i<340&&social.Active;i++){
                yield return null;
                if(social.ContactWeight>.98f&&social.ContactError<(g==2?.26f:.18f)){contact=true;break;}
            }
            if(!contact){CleanupFail("visible hand contact "+g+" error="+social.ContactError+" phase="+social.Phase);yield break;}
            hero.TestSide=true;hero.TestAngle=95;hero.TestRange=3.8f;hero.TestAim=1.05f;
            yield return shot(g==0?"86_social_handshake":g==1?"87_social_highfive":"88_social_hug");
            hero.TestSide=false;
            if(g==0){
                for(int i=0;i<300&&social.Active;i++)yield return null;
                if(social.Active||actor.Reserved||ped.SocialPoseActive||social.Completed!=initial+1||ped.CurrentActionSource!=1779)
                {CleanupFail("natural completion, original cheer and reservation release");yield break;}
                for(int i=0;i<24&&face.ActualSmile<50;i++)yield return null;
                if(!face.FaceLive||face.CurrentMood!=PedestrianFaceDriver.Mood.Happy||face.ActualSmile<50||face.TestSmileDeformation()<.0007f||PedestrianFaceDriver.ActiveCount>PedestrianFaceDriver.LeaseLimit){CleanupFail("actual original smile deformation and face budget");yield break;}
                CaptureFace(hero,actor,face,dir,"89a_civilian_smile");
                ped.StopAction();
            }else{
                // Normal movement is the cancellation input; do not invoke Cancel directly.
                hero.TestPose(hero.LookYaw,0,false,Vector2.right,false);yield return null;
                hero.TestPose(hero.LookYaw,0,false,Vector2.zero,false);
                if(social.Active||actor.Reserved||ped.SocialPoseActive||ped.MovementScale<.99f)
                {CleanupFail("movement cancellation and walking release "+g);yield break;}
            }
        }
        for(int i=0;i<45&&social.Candidate!=actor;i++)yield return null;
        var oldPad=hero.PadRect(PeakPlayer.Pad.SocialHandshake);
        // Holding a real city prop suppresses context independently of flight.
        var prop=GameObject.CreatePrimitive(PrimitiveType.Cube);prop.transform.position=hero.transform.position+Vector3.right*2;
        var held=CityInteractable.Attach(prop,CityInteractable.Kind.Prop,prop.GetComponent<Collider>(),"CI held prop");
        if(!hero.TestHold(held)){UnityEngine.Object.Destroy(prop);CleanupFail("hold setup");yield break;}
        hero.TestSocialPointer(oldPad.center);yield return null;
        if(social.Active||hero.PadRect(PeakPlayer.Pad.SocialHandshake).width>1){hero.ReleaseHeldAt(held,prop.transform.position);UnityEngine.Object.Destroy(prop);CleanupFail("held actor greeting not disabled");yield break;}
        hero.ReleaseHeldAt(held,prop.transform.position);UnityEngine.Object.Destroy(prop);
        for(int i=0;i<90&&social.Candidate!=actor;i++)yield return null;
        oldPad=hero.PadRect(PeakPlayer.Pad.SocialHandshake);
        actor.Reserved=true;hero.TestSocialPointer(oldPad.center);yield return null;
        if(social.Active){CleanupFail("reserved actor incorrectly selectable");yield break;}
        actor.Reserved=false;actor.Scare(4);hero.TestSocialPointer(oldPad.center);yield return null;
        if(social.Active){CleanupFail("fear must prevent greeting");yield break;}
        // Turn a real actor slightly off-center: mesh eye morphs must pick up
        // the remaining gaze angle while the original fear reaction is active.
        root.transform.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(hero.transform.position-root.transform.position,Vector3.up).normalized)*Quaternion.Euler(0,28,0);
        for(int i=0;i<30&&(face.ActualFear<40||face.ActualEyeTurn<15);i++)yield return null;
        if(!face.FaceLive||face.CurrentMood!=PedestrianFaceDriver.Mood.Afraid||face.ActualFear<40||face.ActualEyeTurn<15){CleanupFail("fear or eye contact morph");yield break;}
        CaptureFace(hero,actor,face,dir,"89b_civilian_fear_gaze");
        bool blink=false;for(int i=0;i<190;i++){yield return null;if(face.ActualBlink>40){blink=true;break;}}
        if(!blink){CleanupFail("original blink morph");yield break;}
        if(!actor.TryHold()){CleanupFail("face hold suspension setup");yield break;}
        yield return null;
        if(!face.TestNeutral()||face.FaceLive){CleanupFail("held civilian facial reset");yield break;}
        actor.ResetForPool();root.SetActive(false);
        if(!face.TestNeutral()||PedestrianFaceDriver.ActiveCount>PedestrianFaceDriver.LeaseLimit){CleanupFail("pooled face reset");yield break;}
        hero.TestPose(25,4,true,Vector2.zero,false);hero.TestSocialPointer(oldPad.center);yield return null;
        if(social.Active||hero.PadRect(PeakPlayer.Pad.SocialHandshake).width>1){CleanupFail("airborne greeting not disabled");yield break;}
        UnityEngine.Object.Destroy(root);
        log("original paired handshake, high five, hug contact, civilian cheer and interruption OK");
        log("original eleven facial blendshapes, smile deformation, fear, gaze, blink and held/pool reset OK");
    }
    static void CaptureFace(PeakPlayer hero,CityInteractable actor,PedestrianFaceDriver face,string dir,string name)
    {
        var cam=hero.View;var position=cam.transform.position;var rotation=cam.transform.rotation;var fov=cam.fieldOfView;
        var original=cam.targetTexture;var prior=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);Texture2D image=null;
        try{
            var at=face.TestFacePoint;var from=at+actor.transform.forward*.88f+actor.transform.right*.62f;
            cam.transform.SetPositionAndRotation(from,Quaternion.LookRotation(at-from));cam.fieldOfView=36;
            cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
            image=new Texture2D(1280,720,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply();
            File.WriteAllBytes(Path.Combine(dir,name+".png"),image.EncodeToPNG());
        }finally{if(image)UnityEngine.Object.Destroy(image);cam.targetTexture=original;RenderTexture.active=prior;cam.fieldOfView=fov;cam.transform.SetPositionAndRotation(position,rotation);RenderTexture.ReleaseTemporary(rt);}
    }
}
#endif
