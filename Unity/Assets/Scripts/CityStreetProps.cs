using System.Collections.Generic;
using UnityEngine;

// Bounded set of nearby breakable, liftable props, without mutating streamed NYC meshes.
public sealed class CityStreetProps : MonoBehaviour
{
    readonly List<CityInteractable> props=new List<CityInteractable>();
    Material steel,orange,wood,blue;CityLife life;PeakPlayer hero;float nextCheck;int quality=2;
    public void Begin(CityLife l,PeakPlayer p)
    {
        life=l;hero=p;var shader=Shader.Find("Standard");
        if(!shader)return;
        steel=new Material(shader){color=new Color(.29f,.32f,.34f)};
        orange=new Material(shader){color=new Color(.95f,.38f,.08f)};
        wood=new Material(shader){color=new Color(.41f,.25f,.14f)};
        blue=new Material(shader){color=new Color(.10f,.26f,.46f)};
        var originals=Resources.LoadAll<GameObject>("Environment/RecoveredProps");
        for(int i=0;i<20;i++)
        {
            var root=new GameObject("Interactive street prop");root.transform.SetParent(transform,false);
            void Part(PrimitiveType shape,Vector3 at,Vector3 scale,Material mat)
            {
                var child=GameObject.CreatePrimitive(shape);child.transform.SetParent(root.transform,false);child.transform.localPosition=at;child.transform.localScale=scale;
                child.GetComponent<MeshRenderer>().sharedMaterial=mat;var c=child.GetComponent<Collider>();if(c)c.enabled=false;
            }
            string name;Vector3 size,center;
            switch(i%4)
            {
                case 0: name="Traffic marker";size=new Vector3(.5f,.7f,.5f);center=Vector3.up*.35f;Part(PrimitiveType.Cube,new Vector3(0,.04f,0),new Vector3(.5f,.08f,.5f),steel);Part(PrimitiveType.Cylinder,new Vector3(0,.36f,0),new Vector3(.18f,.32f,.18f),orange);Part(PrimitiveType.Cylinder,new Vector3(0,.43f,0),new Vector3(.20f,.03f,.20f),steel);break;
                case 1: name="Bollard";size=new Vector3(.28f,1.1f,.28f);center=Vector3.up*.55f;Part(PrimitiveType.Cylinder,center,new Vector3(.28f,.55f,.28f),steel);Part(PrimitiveType.Cylinder,new Vector3(0,.93f,0),new Vector3(.30f,.05f,.30f),orange);break;
                case 2: name="Mailbox";size=new Vector3(.7f,1.1f,.55f);center=Vector3.up*.55f;Part(PrimitiveType.Cube,new Vector3(0,.7f,0),new Vector3(.7f,.7f,.55f),blue);Part(PrimitiveType.Cube,new Vector3(0,.25f,0),new Vector3(.48f,.5f,.42f),steel);break;
                default:name="Bench";size=new Vector3(1.5f,.9f,.6f);center=Vector3.up*.45f;Part(PrimitiveType.Cube,new Vector3(0,.47f,0),new Vector3(1.5f,.13f,.57f),wood);Part(PrimitiveType.Cube,new Vector3(0,.78f,-.23f),new Vector3(1.5f,.32f,.1f),wood);for(int x=-1;x<=1;x+=2)Part(PrimitiveType.Cube,new Vector3(x*.60f,.22f,0),new Vector3(.12f,.44f,.46f),steel);break;
            }
            // Use the recovered original .72 model where available; fallback primitives remain safe.
            string wanted=new[]{"Original_SingleCone","Original_GasPump","Original_MailBox","Original_Bench"}[i%4];
            GameObject prefab=null;foreach(var candidate in originals)if(candidate.name==wanted){prefab=candidate;break;}
            if(prefab)
            {
                for(int c=root.transform.childCount-1;c>=0;c--){var child=root.transform.GetChild(c).gameObject;child.SetActive(false);Destroy(child);}
                var model=Instantiate(prefab,root.transform,false);var renderers=model.GetComponentsInChildren<Renderer>();if(renderers.Length>0)
                {
                    var b=renderers[0].bounds;foreach(var renderer in renderers)b.Encapsulate(renderer.bounds);
                    float k=Mathf.Clamp(size.y/Mathf.Max(.05f,b.size.y),.25f,2.5f);model.transform.localScale*=k;model.transform.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z)*k;
                    size=b.size*k;center=Vector3.up*size.y*.5f;name=prefab.name.Replace("Original_","");
                }
                foreach(var c in model.GetComponentsInChildren<Collider>(true))c.enabled=false;
            }
            var col=root.AddComponent<BoxCollider>();col.size=size;col.center=center;
            var actor=CityInteractable.Attach(root,CityInteractable.Kind.Prop,col,name);
            props.Add(actor);root.SetActive(false);
        }
    }
    public void SetQuality(int q){quality=q;}
    public CityInteractable TargetNear(Vector3 at,float min,float max)
    {
        CityInteractable best=null;float dmax=max*max;
        foreach(var a in props){if(!a.isActiveAndEnabled||a.Detached||a.Reserved)continue;float d=(a.transform.position-at).sqrMagnitude;if(d<dmax&&d>min*min){dmax=d;best=a;}}
        return best;
    }
    void Update()
    {
        if(!hero||!life||Time.time<nextCheck||Time.deltaTime<=0)return;nextCheck=Time.time+.7f;
        int budget=quality==0?7:quality==1?12:20,active=0;
        foreach(var prop in props)
        {
            if(prop.Reserved||prop.IsHeld){active++;continue;}
            if(prop.Detached){if(!prop.CanRecycle){active++;continue;}prop.ResetForPool();prop.gameObject.SetActive(false);}
            if(prop.gameObject.activeSelf && (prop.transform.position-hero.transform.position).sqrMagnitude<90*90 && active<budget){active++;continue;}
            prop.gameObject.SetActive(false);
            if(hero.transform.position.y>50||active>=budget||life.lanes.Count==0)continue;
            for(int attempt=0;attempt<24;attempt++)
            {
                var lane=life.lanes[Random.Range(0,life.lanes.Count)];
                var dir=(lane.b-lane.a).normalized; if(Mathf.Abs(lane.b.y-lane.a.y)>.4f||lane.a.y>2||dir.sqrMagnitude<.5f)continue;
                var pos=Vector3.Lerp(lane.a,lane.b,Random.Range(.2f,.8f))+Vector3.Cross(Vector3.up,dir)*(lane.width*.5f+1.2f)*(Random.value>.5f?1:-1);
                float distance=(pos-hero.transform.position).sqrMagnitude;if(distance<15*15||distance>80*80||Physics.CheckSphere(pos+Vector3.up*.6f,.55f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                if(!Physics.Raycast(pos+Vector3.up*3,Vector3.down,out var ground,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                if(Vector3.Dot(ground.normal,Vector3.up)<.7f)continue;
                prop.transform.SetPositionAndRotation(ground.point+Vector3.up*.02f,Quaternion.LookRotation(dir));prop.gameObject.SetActive(true);active++;break;
            }
        }
    }
    void OnDestroy(){if(steel)Destroy(steel);if(orange)Destroy(orange);if(wood)Destroy(wood);if(blue)Destroy(blue);}
}
