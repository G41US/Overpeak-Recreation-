using System;
using UnityEngine;
using UnityEngine.Rendering;

// One still per equipped suit. The menu never repositions or samples the active
// player, never changes city lighting, and does not create a second game actor.
public sealed class PeakSkylinePortrait : IDisposable
{
    const int Layer=31, Width=640,Height=768;
    [Serializable] sealed class Pose { public float[] rotations,positions,normals,weights;public int[] bones; }
    Pose pose;
    RenderTexture portrait;
    int renderedSuit=-1;
    public bool Ready=>renderedSuit>=0&&portrait&&portrait.IsCreated();
    public void Invalidate(){renderedSuit=-1;}
    static Quaternion Q(float[] values,int i)=>new Quaternion(values[i],values[i+1],values[i+2],values[i+3]).normalized;
    static Vector3 V(float[] values,int i)=>new Vector3(values[i],values[i+1],values[i+2]);
    public Texture Capture(PeakPlayer player)
    {
        if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return null;
        int suit=PeakProgression.EquippedSuit;
        if(Ready&&suit==renderedSuit)return portrait;
        var source=player.transform.Find("Recovered OverPeak 0.72 hero");
        var capeSource=player.transform.Find("Recovered flowing cape");
        if(!source||!capeSource)return null;
        if(pose==null)
        {
            var asset=Resources.Load<TextAsset>("UI/SkylinePose");
            if(!asset)return null;
            pose=JsonUtility.FromJson<Pose>(asset.text);
            if(pose.rotations.Length!=264)return null;
        }
        GameObject stage=null;Mesh capeMesh=null;
        try
        {
            stage=new GameObject("Isolated skyline portrait stage");
            stage.transform.position=new Vector3(0,-1500,0);
            var clone=UnityEngine.Object.Instantiate(source.gameObject,stage.transform,false);
            clone.transform.localPosition=Vector3.zero;clone.transform.localRotation=Quaternion.Euler(0,-35,0);
            // Existing player renderer only contains the rig, with original skin
            // meshes/materials shared; no gameplay MonoBehaviour is cloned.
            var skins=clone.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if(skins.Length==0||skins[0].bones.Length!=65)throw new InvalidOperationException("Unexpected skyline rig");
            var bones=skins[0].bones;
            for(int i=0;i<bones.Length;i++)bones[i].localRotation=Q(pose.rotations,i*4);
            clone.transform.localRotation*=Q(pose.rotations,260);
            foreach(var skin in skins){skin.updateWhenOffscreen=true;skin.shadowCastingMode=ShadowCastingMode.Off;skin.receiveShadows=false;}
            // The live cape is cloth-deformed in the player's frame. Use the source
            // rest vertices, original skin weights and matching bind matrices instead.
            if(capeSource.GetComponent<MeshRenderer>().enabled)
            {
            var cape=new GameObject("Original cape, idle pose");
            cape.transform.SetParent(clone.transform,false);
            var skinCape=cape.AddComponent<SkinnedMeshRenderer>();skinCape.sharedMaterials=capeSource.GetComponent<MeshRenderer>().sharedMaterials;
            capeMesh=UnityEngine.Object.Instantiate(capeSource.GetComponent<MeshFilter>().sharedMesh);
            int count=capeMesh.vertexCount;
            if(pose.positions.Length!=count*3||pose.normals.Length!=count*3||pose.weights.Length!=count*4||pose.bones.Length!=count*4)throw new InvalidOperationException("Unexpected skyline cape data");
            var vertices=new Vector3[count];var normals=new Vector3[count];var weights=new BoneWeight[count];
            for(int i=0;i<count;i++)
            {
                vertices[i]=V(pose.positions,i*3);normals[i]=V(pose.normals,i*3);
                int k=i*4;float sum=Mathf.Max(.0001f,pose.weights[k]+pose.weights[k+1]+pose.weights[k+2]+pose.weights[k+3]);
                weights[i]=new BoneWeight{boneIndex0=pose.bones[k],boneIndex1=pose.bones[k+1],boneIndex2=pose.bones[k+2],boneIndex3=pose.bones[k+3],weight0=pose.weights[k]/sum,weight1=pose.weights[k+1]/sum,weight2=pose.weights[k+2]/sum,weight3=pose.weights[k+3]/sum};
            }
            capeMesh.vertices=vertices;capeMesh.normals=normals;capeMesh.boneWeights=weights;capeMesh.bindposes=skins[0].sharedMesh.bindposes;capeMesh.RecalculateBounds();
            skinCape.bones=bones;skinCape.rootBone=bones[0];skinCape.sharedMesh=capeMesh;skinCape.localBounds=new Bounds(Vector3.up,Vector3.one*5);skinCape.updateWhenOffscreen=true;skinCape.shadowCastingMode=ShadowCastingMode.Off;skinCape.receiveShadows=false;
            }
            foreach(var t in stage.GetComponentsInChildren<Transform>(true))t.gameObject.layer=Layer;
            var cameraObject=new GameObject("Portrait camera",typeof(Camera));
            cameraObject.transform.SetParent(stage.transform,false);cameraObject.layer=Layer;
            var camera=cameraObject.GetComponent<Camera>();camera.enabled=false;camera.cullingMask=1<<Layer;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
            camera.orthographic=true;camera.orthographicSize=1.06f;camera.aspect=Width/(float)Height;camera.nearClipPlane=.03f;camera.farClipPlane=12;camera.allowHDR=false;camera.allowMSAA=false;
            camera.transform.localPosition=new Vector3(.38f,.95f,-4.2f);camera.transform.localRotation=Quaternion.identity;
            AddLight(stage.transform,new Vector3(28,-25,0),new Color(.56f,.75f,1),1.45f);
            AddLight(stage.transform,new Vector3(13,145,0),new Color(1,.62f,.36f),1.1f);
            AddLight(stage.transform,new Vector3(40,42,0),new Color(.70f,.8f,1),.48f);
            if(!portrait||!portrait.IsCreated()){if(portrait)UnityEngine.Object.Destroy(portrait);portrait=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32){name="Skyline hero portrait",antiAliasing=1,filterMode=FilterMode.Bilinear};portrait.Create();}
            camera.targetTexture=portrait;camera.Render();camera.targetTexture=null;renderedSuit=suit;
            Debug.Log("PeakSkyline: recovered 65-bone hero rendered in isolated idle portrait");
            return portrait;
        }
        catch(Exception e){renderedSuit=-1;Debug.LogWarning("PeakSkyline: portrait unavailable: "+e.Message);return null;}
        finally{if(stage){stage.SetActive(false);UnityEngine.Object.Destroy(stage);}if(capeMesh)UnityEngine.Object.Destroy(capeMesh);}
    }
    static void AddLight(Transform parent,Vector3 euler,Color colour,float intensity)
    {
        var go=new GameObject("Portrait light",typeof(Light));go.transform.SetParent(parent,false);go.layer=Layer;go.transform.localRotation=Quaternion.Euler(euler);
        var light=go.GetComponent<Light>();light.type=LightType.Directional;light.color=colour;light.intensity=intensity;light.cullingMask=1<<Layer;light.shadows=LightShadows.None;light.renderMode=LightRenderMode.ForcePixel;
    }
#if PEAK_AUTOTEST
    // Validate transparent background and actual nonempty silhouette, once in CI.
    public bool TestPixels()
    {
        if(!Ready)return false;
        var previous=RenderTexture.active;Texture2D readback=null;
        try
        {
            RenderTexture.active=portrait;readback=new Texture2D(Width,Height,TextureFormat.RGBA32,false);readback.ReadPixels(new Rect(0,0,Width,Height),0,0);readback.Apply(false);
            var pixels=readback.GetPixels32();int visible=0,transparent=0;
            for(int i=0;i<pixels.Length;i+=7){if(pixels[i].a>=192)visible++;else if(pixels[i].a<=16)transparent++;}
            Debug.Log("PeakSkyline: portrait pixels visible="+visible+" transparent="+transparent);
            return visible>pixels.Length/140&&transparent>pixels.Length/28;
        }
        finally{RenderTexture.active=previous;if(readback)UnityEngine.Object.Destroy(readback);}
    }
#endif
    public void Dispose(){if(portrait){portrait.Release();UnityEngine.Object.Destroy(portrait);}portrait=null;renderedSuit=-1;}
}

// Mouse, keyboard navigation and touch give a real crimson selection affordance.
public sealed class PeakSkylineSelection : MonoBehaviour,UnityEngine.EventSystems.IPointerEnterHandler,UnityEngine.EventSystems.IPointerExitHandler,UnityEngine.EventSystems.ISelectHandler,UnityEngine.EventSystems.IDeselectHandler
{
    UnityEngine.UI.Image back,accent;
    bool initial,hover,focused;
    public void Initialize(UnityEngine.UI.Image background,UnityEngine.UI.Image marker,bool selected){back=background;accent=marker;initial=selected;Refresh();}
    void Refresh(){if(!back||!accent)return;bool on=initial||hover||focused;back.color=on?new Color(.10f,.22f,.42f,.87f):new Color(.05f,.09f,.16f,.02f);accent.color=on?new Color(.97f,.075f,.16f,1):Color.clear;}
    void ClearInitial(){foreach(var item in transform.parent.GetComponentsInChildren<PeakSkylineSelection>()){item.initial=false;item.Refresh();}}
    public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e){ClearInitial();hover=true;Refresh();}
    public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e){hover=false;Refresh();}
    public void OnSelect(UnityEngine.EventSystems.BaseEventData e){ClearInitial();focused=true;Refresh();}
    public void OnDeselect(UnityEngine.EventSystems.BaseEventData e){focused=false;Refresh();}
}
