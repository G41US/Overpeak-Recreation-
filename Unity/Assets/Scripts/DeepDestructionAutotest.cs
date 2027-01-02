#if PEAK_AUTOTEST
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using OverPeak.World;

public static class DeepDestructionAutotest
{
    static void Log(string s)=>Debug.Log("PeakTest: "+s);
    static bool Capture(Camera cam,string directory,string file,Vector3 from,Vector3 focus)
    {
        var pose=cam.transform.position;var rotation=cam.transform.rotation;float fov=cam.fieldOfView;var target=cam.targetTexture;var active=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);Texture2D image=null;
        try
        {
            cam.transform.position=from;cam.transform.LookAt(focus);cam.fieldOfView=58;cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
            image=new Texture2D(1280,720,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1280,720),0,0);image.Apply(false);
            File.WriteAllBytes(Path.Combine(directory,file+".png"),image.EncodeToPNG());return true;
        }
        catch(Exception e){Log("destruction screenshot failed "+e.Message);return false;}
        finally {cam.targetTexture=target;RenderTexture.active=active;cam.transform.SetPositionAndRotation(pose,rotation);cam.fieldOfView=fov;if(image)UnityEngine.Object.Destroy(image);RenderTexture.ReleaseTemporary(rt);}
    }
    // Render the actual Ultra shader through CityUpload's real half4 vertex stream
    // in a private test camera. A matching MPB center goes black, unrelated/reset
    // centers remain illuminated. No gameplay camera, shader global or mesh survives.
    static bool TestLampPoolShader()
    {
        var shader=Shader.Find("Peak/CityLampPool");if(!shader||!shader.isSupported)return false;
        Mesh mesh=null;Material material=null;GameObject quad=null,cameraObject=null;RenderTexture rt=null;Texture2D image=null;
        var previous=RenderTexture.active;float night=Shader.GetGlobalFloat("_CityNight"),wet=Shader.GetGlobalFloat("_CityWet");
        try
        {
            Vector3 center=new Vector3(511.8753f,0,-8.1257f),x=Vector3.right,z=Vector3.forward;
            var data=new CityMeshBuffer();data.Plain(new Color32(255,187,104,255));
            data.uv1=CityMesher.LampPoolCenterUV(center);data.Quad(0,center-x-z,center-x+z,center+x+z,center+x-z,CityMeshBuffer.Up);data.Seal();
            mesh=CityUpload.Mesh(data,"Lamp extinction shader test");material=new Material(shader);
            quad=new GameObject("Lamp extinction test quad");quad.layer=30;quad.transform.position=Vector3.up*2000;
            quad.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=quad.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            cameraObject=new GameObject("Lamp extinction test camera");var cam=cameraObject.AddComponent<Camera>();cam.enabled=false;
            cam.cullingMask=1<<30;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;cam.orthographic=true;cam.orthographicSize=1.15f;cam.aspect=1;cam.allowHDR=false;cam.allowMSAA=false;cam.nearClipPlane=.05f;cam.farClipPlane=20;
            Vector3 target=quad.transform.TransformPoint(center);cam.transform.SetPositionAndRotation(target+Vector3.up*4,Quaternion.Euler(90,0,0));
            rt=RenderTexture.GetTemporary(32,32,16,RenderTextureFormat.ARGB32);cam.targetTexture=rt;
            image=new Texture2D(32,32,TextureFormat.RGB24,false);Shader.SetGlobalFloat("_CityNight",1);Shader.SetGlobalFloat("_CityWet",0);
            float Sample()
            {
                cam.Render();RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,32,32),0,0);image.Apply(false);
                return image.GetPixel(16,16).maxColorComponent;
            }
            var values=new Vector4[CityBreakableSection.LampsPerTile];var block=new MaterialPropertyBlock();
            block.SetVectorArray("_BrokenLampCenters",values);renderer.SetPropertyBlock(block);float intact=Sample();
            values[0]=new Vector4(center.x,center.z,1,0);block.SetVectorArray("_BrokenLampCenters",values);renderer.SetPropertyBlock(block);float broken=Sample();
            values[0]=new Vector4(center.x+1,center.z,1,0);block.SetVectorArray("_BrokenLampCenters",values);renderer.SetPropertyBlock(block);float unrelated=Sample();
            Array.Clear(values,0,values.Length);block.SetVectorArray("_BrokenLampCenters",values);renderer.SetPropertyBlock(block);float repaired=Sample();
            Log("lamp pool shader samples "+intact+"/"+broken+"/"+unrelated+"/"+repaired);
            return intact>.045f&&broken<.015f&&unrelated>intact*.8f&&repaired>intact*.8f;
        }
        catch(Exception e){Log("lamp pool shader test "+e.Message);return false;}
        finally
        {
            Shader.SetGlobalFloat("_CityNight",night);Shader.SetGlobalFloat("_CityWet",wet);RenderTexture.active=previous;
            if(cameraObject){cameraObject.GetComponent<Camera>().targetTexture=null;UnityEngine.Object.Destroy(cameraObject);}
            if(rt)RenderTexture.ReleaseTemporary(rt);if(image)UnityEngine.Object.Destroy(image);
            if(quad){quad.SetActive(false);UnityEngine.Object.Destroy(quad);}if(material)UnityEngine.Object.Destroy(material);if(mesh)UnityEngine.Object.Destroy(mesh);
        }
    }
    public static IEnumerator Run(CityGame game,PeakPlayer hero,string directory,Action<bool> result)
    {
        game.Travel(new Vector3(0,8,0));hero.TestPose(0,0,true,Vector2.zero,false);hero.TestSide=false;
        for(int i=0;i<55;i++)yield return null;
        var lamp=game.City.FindBreakable(hero.transform.position,CityBreakableSection.Kind.StreetLamp,650);
        if(!lamp||!lamp.CollisionEnabled||!lamp.LampLit){Log("destruction no live streamed lamp collider/lens");result(false);yield break;}
        if(!game.City.TestLampPoolMask(lamp,false)||!TestLampPoolShader()){Log("destruction intact lamp pool, UV data or actual shader unavailable");result(false);yield break;}
        var lensAt=lamp.LampLight;var foot=lamp.LampFoot;var outward=lamp.SurfaceNormal;var tangent=Vector3.Cross(Vector3.up,outward).normalized;
        var pole=lamp.GetComponent<BoxCollider>();var at=lamp.transform.position;
        Physics.SyncTransforms();
        if(!pole||!pole.Raycast(new Ray(at+outward*.65f,-outward),out var hit,1.3f)){Log("destruction actual pole collider not hit");result(false);yield break;}
        int lampsBefore=game.IncidentFx.LampFractureEvents,glassBefore=game.IncidentFx.GlassShatterEvents;
        lamp.Impact(15,hit.point,-outward);
        if(lamp.DamageStage!=1||lamp.Broken||!lamp.LampLit||!lamp.CollisionEnabled){Log("destruction lamp stage failed");result(false);yield break;}
        for(float until=Time.time+.11f;Time.time<until;)yield return null;
        if(!lamp.Impact(80,hit.point,-outward)||!lamp.Broken||lamp.CollisionEnabled||lamp.LampLit||!CityBreakableSection.IsLampBroken(lensAt)||game.IncidentFx.LampFractureEvents!=lampsBefore+1||game.IncidentFx.GlassShatterEvents<=glassBefore)
        {Log("destruction lamp fracture or extinguish failed");result(false);yield break;}
        foreach(var p in game.City.LampSpots)if((p-lensAt).sqrMagnitude<.005f){Log("destruction broken lamp still in live lighting list");result(false);yield break;}
        if(!game.City.TestLampPoolMask(lamp,true)){Log("destruction broken lamp pool mask failed");result(false);yield break;}
        Log("Ultra lamp pool UV and per-tile extinction OK");
        Physics.SyncTransforms();
        if(pole.enabled||(Physics.Raycast(at+outward*.65f,-outward,out var after,1.3f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)&&after.collider.GetComponentInParent<CityBreakableSection>()==lamp)){Log("destruction lamp collider persisted");result(false);yield break;}
        if(!Capture(hero.View,directory,"26a_destroyed_streetlight",foot-outward*10+tangent*4+Vector3.up*4,foot-outward*3+Vector3.up*.8f)){result(false);yield break;}

        // Use a real runtime Strada visual and its actual bounds, not a fabricated damage mesh.
        game.Travel(new Vector3(-1900,650,-5200));hero.TestPose(0,0,true,Vector2.zero,false);
        var car=new GameObject("Destruction test Strada vehicle");car.transform.position=hero.transform.position+new Vector3(6,12,0);
        var model=StradaTrafficVisual.Create(0,car.transform,1,true,out _);
        if(!model){UnityEngine.Object.Destroy(car);result(false);yield break;}
        var filter=model.GetComponent<MeshFilter>();var original=filter.sharedMesh;var box=car.AddComponent<BoxCollider>();box.center=original.bounds.center;box.size=original.bounds.size;
        var actor=CityInteractable.Attach(car,CityInteractable.Kind.Vehicle,box,"Destruction test Strada");
        int activeBefore=VehiclePanelDamage.ActiveMeshCount;glassBefore=game.IncidentFx.GlassShatterEvents;
        Physics.SyncTransforms();var ray=new Ray(car.transform.TransformPoint(box.center+Vector3.right*(box.size.x*.5f+1)),-car.transform.right);
        if(!box.Raycast(ray,out var contact,2)){Log("destruction vehicle real collider missing");UnityEngine.Object.Destroy(car);result(false);yield break;}
        actor.Impact(38,-car.transform.right,contact.point);
        var damage=car.GetComponent<VehiclePanelDamage>();
        if(!damage||actor.DamageStage!=1||damage.DeformedVertices<=0||filter.sharedMesh==original||VehiclePanelDamage.ActiveMeshCount!=activeBefore+1||VehiclePanelDamage.ActiveMeshCount>VehiclePanelDamage.InstanceBudget)
        {Log("destruction actual panel mesh dent failed");UnityEngine.Object.Destroy(car);result(false);yield break;}
        for(float until=Time.time+.23f;Time.time<until;)yield return null;

        // A real Rigidbody collision (no manual second Impact) hits a static box, drives stage two
        // and emits glass. Test is high above streets so no pedestrians/traffic can interfere.
        var rb=car.GetComponent<Rigidbody>();rb.angularVelocity=Vector3.zero;rb.rotation=Quaternion.identity;
        rb.linearVelocity=Vector3.zero;Physics.SyncTransforms();
        var stop=GameObject.CreatePrimitive(PrimitiveType.Cube);stop.name="Destruction collision test barrier";stop.transform.position=car.transform.position+Vector3.forward*(box.size.z*.5f+1.7f)+Vector3.up*box.center.y;stop.transform.localScale=new Vector3(9,9,.6f);
        Physics.SyncTransforms();rb.linearVelocity=Vector3.forward*29;
        for(int i=0;i<120&&actor.DamageStage<2;i++)yield return null;
        if(actor.DamageStage!=2||actor.IsDamaged||game.IncidentFx.GlassShatterEvents<=glassBefore||game.IncidentFx.ActiveDebrisCount>game.IncidentFx.DebrisCapacity)
        {Log("destruction collision panel/glass stage failed "+actor.DamageStage);UnityEngine.Object.Destroy(stop);UnityEngine.Object.Destroy(car);result(false);yield break;}
        if(!Capture(hero.View,directory,"26b_dented_vehicle",car.transform.position+new Vector3(4,2,4),car.transform.position+Vector3.up*.9f))
        {UnityEngine.Object.Destroy(stop);UnityEngine.Object.Destroy(car);result(false);yield break;}
        UnityEngine.Object.Destroy(stop);
        actor.ResetForPool();
        if(filter.sharedMesh!=original||actor.DamageStage!=0||VehiclePanelDamage.ActiveMeshCount!=activeBefore||!box.enabled)
        {Log("destruction damage pool restore failed");UnityEngine.Object.Destroy(car);result(false);yield break;}
        UnityEngine.Object.Destroy(car);
        // Stress the same existing 24-body pool; typed pieces must not add a second physics budget.
        for(int i=0;i<12;i++)game.IncidentFx.PanelImpact(hero.transform.position+Vector3.up*3,Vector3.forward,true);
        if(game.IncidentFx.DebrisCapacity!=24||game.IncidentFx.ActiveDebrisCount>24){result(false);yield break;}
        Log("deeper destruction verified: independent lamp, mesh dents, physical collision, glass and pool reset");result(true);
    }
}
#endif
