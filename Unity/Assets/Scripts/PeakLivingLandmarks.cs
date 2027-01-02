using System.Collections.Generic;
using UnityEngine;

// Authored installations near two verified clear NYC sites. The original
// 0.72 wheel dimensions and light cycle informed the design; this independent
// rotating steel frame is not the copied vertex-animation texture.
public sealed class PeakLivingLandmarks : MonoBehaviour
{
    public static readonly Vector3 WheelSite=new Vector3(339.07f,.17f,-20284.09f);
    public static readonly Vector3 HospitalSite=new Vector3(664.58f,.17f,-7370.4f);
    public static readonly Vector3 HospitalEntrance=HospitalSite+new Vector3(0,.14f,7.0f);
    public static readonly Vector3 HospitalInside=HospitalSite+new Vector3(0,.14f,0);
    GameObject wheel,hospital,wheelLights;Transform rotor;readonly List<Transform> cabins=new List<Transform>();
    readonly List<Material> materials=new List<Material>();readonly List<Mesh> combined=new List<Mesh>();
    CityGame game;Material steel,red,light,concrete,glass,white,teal,wood,dark;
    float wheelAngle,nextHint;bool inside;
    public bool WheelActive=>wheel&&wheel.activeSelf;
    public float WheelAngle=>wheelAngle;
    public int CabinCount=>cabins.Count;
    public bool NightLightsActive=>wheelLights&&wheelLights.activeInHierarchy;
    public bool HospitalActive=>hospital&&hospital.activeSelf;
    public bool IsInsideHospital=>inside;
    Material Mat(string name,Color color,float metallic=0,float smooth=.24f,bool emission=false)
    {
        var m=new Material(Shader.Find("Standard")){name=name,color=color};
        m.SetFloat("_Metallic",metallic);m.SetFloat("_Glossiness",smooth);
        if(emission){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*1.8f);}
        materials.Add(m);return m;
    }
    public void Begin(CityGame owner)
    {
        game=owner;steel=Mat("Wheel painted steel",new Color(.80f,.83f,.83f),.3f);
        red=Mat("Cabin lacquer",new Color(.77f,.11f,.09f),.17f,.5f);
        light=Mat("Wheel warm lights",new Color(1,.64f,.20f),0,.3f,true);
        concrete=Mat("Concrete foundation",new Color(.43f,.46f,.47f));
        glass=Mat("Blue cabin glass",new Color(.11f,.26f,.36f),.32f,.8f);
        white=Mat("Hospital warm wall",new Color(.85f,.88f,.89f));teal=Mat("Hospital accent",new Color(.08f,.39f,.44f));
        wood=Mat("Reception timber",new Color(.49f,.31f,.19f));dark=Mat("Hospital steel",new Color(.18f,.22f,.25f),.26f);
        BuildWheel();BuildHospital();wheel.SetActive(false);hospital.SetActive(false);
    }
    static Transform Root(string name,Transform parent,Vector3 world)
    {
        var go=new GameObject(name).transform;go.SetParent(parent,false);go.position=world;return go;
    }
    static GameObject Box(Transform parent,string label,Vector3 p,Vector3 size,Material m,bool collision=true)
    {
        var o=GameObject.CreatePrimitive(PrimitiveType.Cube);o.name=label;o.transform.SetParent(parent,false);o.transform.localPosition=p;o.transform.localScale=size;
        o.GetComponent<Renderer>().sharedMaterial=m;var c=o.GetComponent<Collider>();c.enabled=collision;if(!collision)Destroy(c);return o;
    }
    static GameObject Beam(Transform parent,string name,Vector3 a,Vector3 b,float width,Material m,bool collision=false)
    {
        var o=Box(parent,name,(a+b)/2,new Vector3(width,width,(b-a).magnitude),m,collision);
        o.transform.localRotation=Quaternion.LookRotation(b-a,Mathf.Abs(Vector3.Dot((b-a).normalized,Vector3.up))>.98f?Vector3.forward:Vector3.up);return o;
    }
    void Batch(Transform parent,Material mat,List<GameObject> pieces,string name)
    {
        var ci=new CombineInstance[pieces.Count];for(int i=0;i<pieces.Count;i++){var p=pieces[i];ci[i].mesh=p.GetComponent<MeshFilter>().sharedMesh;ci[i].transform=parent.worldToLocalMatrix*p.transform.localToWorldMatrix;p.SetActive(false);Destroy(p);}
        var mesh=new Mesh{name=name};mesh.CombineMeshes(ci,true,true);mesh.RecalculateBounds();combined.Add(mesh);
        var go=new GameObject(name);go.transform.SetParent(parent,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=mat;
    }
    void BuildWheel()
    {
        var root=Root("Coney Island scenic observation wheel",transform,WheelSite);wheel=root.gameObject;
        Box(root,"Wheel platform",new Vector3(0,-.09f,0),new Vector3(46,.20f,11),concrete);
        for(int s=-1;s<=1;s+=2)
        {
            Beam(root,"A frame",new Vector3(-15,0,4*s),new Vector3(0,23,2*s),.78f,steel,true);
            Beam(root,"A frame",new Vector3(15,0,4*s),new Vector3(0,23,2*s),.78f,steel,true);
        }
        var axle=Box(root,"Hub",new Vector3(0,23,0),new Vector3(3,3,6),dark,false);rotor=new GameObject("Rotating wheel").transform;rotor.SetParent(root,false);rotor.localPosition=axle.transform.localPosition;
        const float radius=19.5f;const int count=48;
        var frames=new List<GameObject>();var lights=new List<GameObject>();var lampRoot=new GameObject("Animated rim lights").transform;lampRoot.SetParent(rotor,false);wheelLights=lampRoot.gameObject;
        Vector3 At(float a,float z)=>new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,z);
        for(int side=-1;side<=1;side+=2)
        {
            float z=side*2;
            for(int i=0;i<count;i++)
            {
                float a=i*Mathf.PI*2/count,b=(i+1)*Mathf.PI*2/count;
                frames.Add(Beam(rotor,"Rim",At(a,z),At(b,z),.39f,steel));
                if(i%3==0){frames.Add(Beam(rotor,"Spoke",new Vector3(0,0,z),At(a,z),.24f,steel));lights.Add(Box(lampRoot,"Lamp",At(a,z+side*.23f),Vector3.one*.31f,light,false));}
                if(i%6==0&&side==1)frames.Add(Beam(rotor,"Lateral cross brace",At(a,-2),At(a,2),.25f,steel));
            }
        }
        Batch(rotor,steel,frames,"Batched rim and spokes");Batch(lampRoot,light,lights,"Batched night bulbs");
        for(int i=0;i<16;i++)
        {
            float a=i*Mathf.PI*2/16;var car=new GameObject("Level gondola "+i).transform;car.SetParent(rotor,false);car.localPosition=At(a,0);
            Box(car,"Hanger",new Vector3(0,-.50f,0),new Vector3(.16f,1.2f,.16f),steel,false);
            Box(car,"Cabin floor",new Vector3(0,-2.4f,0),new Vector3(2.4f,.45f,2.7f),red,false);
            Box(car,"Cabin roof",new Vector3(0,-.85f,0),new Vector3(2.5f,.30f,2.8f),red,false);
            Box(car,"Tinted panoramic cabin",new Vector3(0,-1.62f,0),new Vector3(2.16f,1.25f,2.44f),glass,false);
            cabins.Add(car);
        }
    }
    void BuildHospital()
    {
        var root=Root("Brooklyn medical pavilion",transform,HospitalSite);hospital=root.gameObject;
        Box(root,"Accessible floor",new Vector3(0,0,0),new Vector3(14,.20f,12),concrete);
        for(int s=-1;s<=1;s+=2)
        {
            Box(root,"Side wall",new Vector3(s*6.8f,1.8f,0),new Vector3(.30f,3.4f,12),white);
            Box(root,"Entrance wing",new Vector3(s*4.35f,1.8f,5.85f),new Vector3(4.9f,3.4f,.30f),white);
            Box(root,"Lobby front glass",new Vector3(s*4.2f,1.75f,6.03f),new Vector3(3.25f,1.75f,.045f),glass,false);
        }
        Box(root,"Rear wall",new Vector3(0,1.8f,-5.85f),new Vector3(14,3.4f,.30f),white);
        Box(root,"Roof",new Vector3(0,3.58f,0),new Vector3(14.3f,.28f,12.3f),white);
        Box(root,"Entrance canopy",new Vector3(0,3.0f,6.6f),new Vector3(5,.3f,2.7f),teal);
        Box(root,"Hospital cross horizontal",new Vector3(0,3.67f,6.25f),new Vector3(1.25f,.32f,.16f),red,false);
        Box(root,"Hospital cross vertical",new Vector3(0,3.67f,6.25f),new Vector3(.32f,1.25f,.16f),red,false);
        Box(root,"Reception desk",new Vector3(-3,.62f,-1.75f),new Vector3(3.5f,1.04f,1.0f),wood);
        Box(root,"Reception counter",new Vector3(-3,1.18f,-1.75f),new Vector3(3.7f,.16f,1.12f),teal);
        for(int i=0;i<3;i++){Box(root,"Waiting seat",new Vector3(-5.4f,.48f,1.4f+i*1.15f),new Vector3(.85f,.15f,.94f),teal);Box(root,"Seat back",new Vector3(-5.8f,.87f,1.4f+i*1.15f),new Vector3(.13f,.72f,.94f),teal);}
        for(int i=0;i<2;i++)
        {
            float z=-2.4f+i*3.6f;
            Box(root,"Exam bed chassis",new Vector3(4,.48f,z),new Vector3(1.2f,.70f,2.2f),dark);
            Box(root,"Exam mattress",new Vector3(4,.84f,z),new Vector3(1.23f,.23f,2.2f),white);
            Box(root,"Pillow",new Vector3(4,1.0f,z-.70f),new Vector3(.86f,.12f,.44f),teal,false);
        }
        for(int i=-1;i<=1;i++)Box(root,"Ceiling light",new Vector3(i*4,3.39f,0),new Vector3(2.3f,.04f,.32f),light,false);
        Label(root,"MEDICAL PAVILION",new Vector3(0,3.22f,6.79f),.30f);
        Label(root,"RECEPTION",new Vector3(-3,2.25f,-5.65f),.22f);
    }
    static void Label(Transform parent,string text,Vector3 at,float size)
    {
        var go=new GameObject(text);go.transform.SetParent(parent,false);go.transform.localPosition=at;go.transform.localRotation=Quaternion.Euler(0,180,0);
        var t=go.AddComponent<TextMesh>();t.text=text;t.anchor=TextAnchor.MiddleCenter;t.alignment=TextAlignment.Center;t.fontSize=48;t.characterSize=size;t.color=Color.white;
    }
    void Update()
    {
        if(!game||!game.Ready||!game.Player)return;var p=game.Player.transform.position;
        bool w=(p-WheelSite).sqrMagnitude<3000*3000;bool h=(p-HospitalSite).sqrMagnitude<900*900;
        if(wheel.activeSelf!=w)wheel.SetActive(w);if(hospital.activeSelf!=h)hospital.SetActive(h);
        if(w&&Time.deltaTime>0)
        {
            wheelAngle=Mathf.Repeat(wheelAngle+Time.deltaTime*5,360);rotor.localRotation=Quaternion.Euler(0,0,wheelAngle);
            foreach(var cabin in cabins)cabin.localRotation=Quaternion.Euler(0,0,-wheelAngle);
            bool night=game.Look&&game.Look.Night;if(wheelLights.activeSelf!=night)wheelLights.SetActive(night);
        }
        var local=p-HospitalSite;bool now=h&&Mathf.Abs(local.x)<6.6f&&Mathf.Abs(local.z)<5.65f&&local.y>-.2f&&local.y<3.0f;
        if(now&&!inside&&Time.time>nextHint){nextHint=Time.time+4;game.Say("Medical pavilion • open to explore");}
        inside=now;
    }
    void OnDestroy(){foreach(var m in combined)if(m)Destroy(m);foreach(var m in materials)if(m)Destroy(m);}
}
