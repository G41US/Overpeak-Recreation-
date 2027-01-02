using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Municipal-style fictional responder equipment built onto authorized vehicle art.
// Police retains the recovered source cruiser. Ambulance adapts the user's Strada
// Borgo van (a recovered van fallback is retained). The pumper is a handcrafted
// equipment body fitted to the recovered truck cab, not an exact licensed fleet replica.
public sealed class EmergencyVehicleVisual : MonoBehaviour
{
    public enum Service { Police, Ambulance, Fire }
    public Service Kind {get;private set;}
    public string SourceArt {get;private set;}
    public int BodyTriangles {get;private set;}
    public int EquipmentGroups {get;private set;}
    public bool SirenRequested {get;private set;}
    public float FlashStrength {get;private set;}
    public Vector3 ColliderSize {get;private set;}
    public Vector3 ColliderCenter {get;private set;}
    static readonly Color Navy=new Color(.025f,.13f,.30f),White=new Color(.91f,.93f,.94f),Red=new Color(.65f,.035f,.04f),Orange=new Color(1,.36f,.055f),Silver=new Color(.55f,.58f,.60f);
    static readonly Color Dark=new Color(.06f,.065f,.075f),Glass=new Color(.09f,.16f,.21f);
    static Mesh box,cyl,quad;
    readonly List<UnityEngine.Object> owned=new List<UnityEngine.Object>();
    readonly Dictionary<string,Material> mats=new Dictionary<string,Material>();
    readonly Dictionary<string,MeshRenderer> groups=new Dictionary<string,MeshRenderer>();
    readonly Dictionary<string,List<CombineInstance>> parts=new Dictionary<string,List<CombineInstance>>();
    MaterialPropertyBlock block;
    StradaTrafficVisual strada;
    AudioSource siren;
    AudioClip sirenClip;
    Light wash;
    bool wasPaused;
    float seed;
    static readonly Dictionary<char,string[]> glyphs=new Dictionary<char,string[]> {
        {'A',new[]{"01110","10001","10001","11111","10001","10001","10001"}},
        {'B',new[]{"11110","10001","10001","11110","10001","10001","11110"}},
        {'C',new[]{"01111","10000","10000","10000","10000","10000","01111"}},
        {'E',new[]{"11111","10000","10000","11110","10000","10000","11111"}},
        {'F',new[]{"11111","10000","10000","11110","10000","10000","10000"}},
        {'I',new[]{"111","010","010","010","010","010","111"}},
        {'L',new[]{"10000","10000","10000","10000","10000","10000","11111"}},
        {'M',new[]{"10001","11011","10101","10101","10001","10001","10001"}},
        {'N',new[]{"10001","11001","10101","10011","10001","10001","10001"}},
        {'O',new[]{"01110","10001","10001","10001","10001","10001","01110"}},
        {'P',new[]{"11110","10001","10001","11110","10000","10000","10000"}},
        {'R',new[]{"11110","10001","10001","11110","10100","10010","10001"}},
        {'S',new[]{"01111","10000","10000","01110","00001","00001","11110"}},
        {'U',new[]{"10001","10001","10001","10001","10001","10001","01110"}},
        {'0',new[]{"01110","10001","10001","10001","10001","10001","01110"}},
        {'1',new[]{"010","110","010","010","010","010","111"}},
        {'2',new[]{"01110","10001","00001","00010","00100","01000","11111"}},
        {'3',new[]{"11110","00001","00001","01110","00001","00001","11110"}},
        {'4',new[]{"10010","10010","10010","11111","00010","00010","00010"}},
        {'5',new[]{"11111","10000","10000","11110","00001","00001","11110"}},
        {'8',new[]{"01110","10001","10001","01110","10001","10001","01110"}},
        {' ',new[]{"000","000","000","000","000","000","000"}}
    };
    static Mesh BoxMesh()
    {
        if(box)return box;
        var vertices=new List<Vector3>();var triangles=new List<int>();
        void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d){int n=vertices.Count;vertices.AddRange(new[]{a,b,c,d});triangles.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});}
        // Eight clipped corner strips make the body slightly beveled rather than a blunt primitive.
        const float edge=.065f;
        Vector2[] ring={new Vector2(-.5f,-.5f+edge),new Vector2(-.5f,.5f-edge),new Vector2(-.5f+edge,.5f),new Vector2(.5f-edge,.5f),
            new Vector2(.5f,.5f-edge),new Vector2(.5f,-.5f+edge),new Vector2(.5f-edge,-.5f),new Vector2(-.5f+edge,-.5f)};
        for(int i=0;i<8;i++){
            var a=ring[i];var b=ring[(i+1)%8];
            Face(new Vector3(a.x,-.5f,a.y),new Vector3(b.x,-.5f,b.y),new Vector3(b.x,.5f,b.y),new Vector3(a.x,.5f,a.y));
            int n=vertices.Count;vertices.AddRange(new[]{new Vector3(0,.5f,0),new Vector3(a.x,.5f,a.y),new Vector3(b.x,.5f,b.y),
                new Vector3(0,-.5f,0),new Vector3(b.x,-.5f,b.y),new Vector3(a.x,-.5f,a.y)});
            triangles.AddRange(new[]{n,n+1,n+2,n+3,n+4,n+5});
        }
        box=new Mesh{name="Chamfered emergency panels"};box.SetVertices(vertices);box.SetTriangles(triangles,0);box.RecalculateNormals();box.RecalculateBounds();return box;
    }
    static Mesh CylinderMesh()
    {
        if(cyl)return cyl;
        var vertices=new List<Vector3>();var tris=new List<int>();const int n=20;
        for(int i=0;i<n;i++){
            float a=i*2*Mathf.PI/n,b=(i+1)*2*Mathf.PI/n;Vector3 p=new Vector3(Mathf.Cos(a)*.5f,0,Mathf.Sin(a)*.5f),q=new Vector3(Mathf.Cos(b)*.5f,0,Mathf.Sin(b)*.5f);
            int k=vertices.Count;vertices.AddRange(new[]{p+Vector3.down*.5f,p+Vector3.up*.5f,q+Vector3.up*.5f,q+Vector3.down*.5f});
            tris.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});
            k=vertices.Count;vertices.AddRange(new[]{Vector3.up*.5f,q+Vector3.up*.5f,p+Vector3.up*.5f,Vector3.down*.5f,p+Vector3.down*.5f,q+Vector3.down*.5f});
            tris.AddRange(new[]{k,k+1,k+2,k+3,k+4,k+5});
        }
        cyl=new Mesh{name="Emergency circular fittings"};cyl.SetVertices(vertices);cyl.SetTriangles(tris,0);cyl.RecalculateNormals();cyl.RecalculateBounds();return cyl;
    }
    static Mesh QuadMesh()
    {
        if(quad)return quad;
        quad=new Mesh{name="Side livery decal"};quad.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
        quad.triangles=new[]{0,1,2,0,2,3};// LookRotation points the quad toward an outside observer. Its local X is
        // opposite screen-right when seen from that side; flip UV X, not the geometry.
        quad.uv=new[]{Vector2.right,Vector2.zero,Vector2.up,Vector2.one};quad.RecalculateNormals();quad.RecalculateBounds();return quad;
    }
    Material MaterialFor(string key,Color color,float metallic=0,float shine=.35f,bool emission=false)
    {
        if(mats.TryGetValue(key,out var m))return m;
        var sh=Shader.Find("Standard");if(!sh)sh=Shader.Find("Sprites/Default");
        m=new Material(sh){name="Responder "+key,color=color};if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",metallic);
        if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",shine);
        if(emission){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*.06f);}
        mats.Add(key,m);owned.Add(m);return m;
    }
    void Part(string key,Mesh mesh,Vector3 pos,Vector3 scale,Quaternion rotation)
    {
        if(!parts.TryGetValue(key,out var list)){list=new List<CombineInstance>();parts.Add(key,list);}
        list.Add(new CombineInstance{mesh=mesh,transform=Matrix4x4.TRS(pos,rotation,scale)});
    }
    void Box(string key,Vector3 p,Vector3 size)=>Part(key,BoxMesh(),p,size,Quaternion.identity);
    void Box(string key,Vector3 p,Vector3 size,Quaternion rotation)=>Part(key,BoxMesh(),p,size,rotation);
    void Cylinder(string key,Vector3 p,Vector3 size,Quaternion rotation)=>Part(key,CylinderMesh(),p,size,rotation);
    void BuildMaterials()
    {
        MaterialFor("white",White,.16f,.63f);MaterialFor("red",Red,.22f,.55f);MaterialFor("navy",Navy,.12f,.44f);
        MaterialFor("orange",Orange,.02f,.38f);MaterialFor("reflective",new Color(.94f,.9f,.57f),.12f,.58f);
        MaterialFor("silver",Silver,.64f,.6f);MaterialFor("dark",Dark,.08f,.34f);MaterialFor("glass",Glass,.2f,.8f);
        MaterialFor("ledRed",new Color(.55f,.035f,.03f),.15f,.66f,true);
        MaterialFor("ledBlue",new Color(.035f,.18f,.65f),.15f,.66f,true);
        MaterialFor("ledWhite",new Color(.8f,.89f,.98f),.12f,.76f,true);
        MaterialFor("tail",new Color(.42f,.035f,.035f),.12f,.64f,true);
    }
    void Label(string text,Color ink,Vector3 position,Vector3 normal,float width,float height)
    {
        // Pixel glyph artwork is original. No copied department logo or protected decal.
        int count=0;foreach(char c in text)count+=(glyphs.TryGetValue(c,out var chars)?chars[0].Length:3)+1;
        const int scale=6;int w=Mathf.Max(16,count*scale+12),h=56;
        var t=new Texture2D(w,h,TextureFormat.RGBA32,false){name=text+" livery",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        var p=new Color32[w*h];int xStart=6;Color32 color=ink;
        foreach(char c in text)
        {
            if(!glyphs.TryGetValue(c,out var lines)){xStart+=24;continue;}
            for(int row=0;row<7;row++)for(int col=0;col<lines[row].Length;col++)if(lines[row][col]=='1')
                for(int dx=0;dx<scale;dx++)for(int dy=0;dy<scale;dy++)p[(h-1-7-row*scale-dy)*w+xStart+col*scale+dx]=color;
            xStart+=(lines[0].Length+1)*scale;
        }
        t.SetPixels32(p);t.Apply(false,true);owned.Add(t);
        var sh=Shader.Find("Sprites/Default");var m=new Material(sh){name=text+" original decal",mainTexture=t,color=Color.white};owned.Add(m);
        var g=new GameObject("Livery "+text);g.transform.SetParent(transform,false);g.transform.localPosition=position;g.transform.localRotation=Quaternion.LookRotation(normal,Vector3.up);
        g.transform.localScale=new Vector3(width,height,1);g.AddComponent<MeshFilter>().sharedMesh=QuadMesh();var r=g.AddComponent<MeshRenderer>();r.sharedMaterial=m;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
    }
    void Finish()
    {
        foreach(var item in parts)
        {
            var mesh=new Mesh{name=Kind+" "+item.Key+" detail batch",indexFormat=IndexFormat.UInt32};
            mesh.CombineMeshes(item.Value.ToArray(),true,true,false);mesh.RecalculateBounds();owned.Add(mesh);
            var o=new GameObject(item.Key=="ledRed"?"Emergency red emitters":item.Key=="ledBlue"?"Emergency blue emitters":item.Key=="ledWhite"?"Emergency clear emitters":item.Key=="tail"?"Emergency rear lamps":"Equipment "+item.Key);
            o.transform.SetParent(transform,false);o.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=o.AddComponent<MeshRenderer>();r.sharedMaterial=mats[item.Key];r.shadowCastingMode=item.Key.StartsWith("led")||item.Key=="tail"?ShadowCastingMode.Off:ShadowCastingMode.On;r.receiveShadows=true;
            groups[item.Key]=r;BodyTriangles+=(int)mesh.GetIndexCount(0)/3;EquipmentGroups++;
        }
        parts.Clear();
    }
    static Bounds LocalBounds(Transform root,GameObject go)
    {
        Bounds b=new Bounds();bool any=false;
        foreach(var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var rb=r.bounds;for(int i=0;i<8;i++)
            {
                var p=root.InverseTransformPoint(rb.center+Vector3.Scale(rb.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                if(!any){b=new Bounds(p,Vector3.zero);any=true;}else b.Encapsulate(p);
            }
        }
        return b;
    }
    GameObject BaseModel(string model,float length,float width,out Bounds b)
    {
        GameObject obj=null;if(Kind==Service.Ambulance){obj=StradaTrafficVisual.Create(5,transform,4,false,out strada);if(obj)SourceArt="Strada Borgo (MIT), ambulance conversion";}
        if(!obj){var src=Resources.Load<GameObject>("Environment/RecoveredVehicles/"+model);if(src){obj=Instantiate(src,transform,false);SourceArt="Recovered "+model+(Kind==Service.Police?" cruiser":" adaptation");}}
        if(!obj){b=default;return null;}
        foreach(var c in obj.GetComponentsInChildren<Collider>(true))c.enabled=false;
        b=LocalBounds(transform,obj);
        float k=Mathf.Min(length/Mathf.Max(.1f,b.size.z),width/Mathf.Max(.1f,b.size.x));
        obj.transform.localScale*=k;obj.transform.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z)*k;
        b=LocalBounds(transform,obj);return obj;
    }
    public bool Build(Service kind,string source)
    {
        Kind=kind;seed=kind==Service.Police?0:kind==Service.Ambulance?.23f:.47f;block=new MaterialPropertyBlock();BuildMaterials();
        var model=BaseModel(source,kind==Service.Police?5.15f:kind==Service.Ambulance?5.45f:6.15f,kind==Service.Police?2.12f:kind==Service.Ambulance?2.12f:2.42f,out var b);
        if(!model||b.size.sqrMagnitude<.1f)return false;
        float w=b.size.x,l=b.size.z,h=b.size.y;
        if(kind==Service.Police){Cruiser(w,l,h);ColliderSize=new Vector3(w,h+.18f,l);ColliderCenter=Vector3.up*ColliderSize.y*.5f;}
        else if(kind==Service.Ambulance){Ambulance(w,l,h);ColliderSize=new Vector3(Mathf.Max(w,2.15f),2.78f,Mathf.Max(l,5.55f));ColliderCenter=new Vector3(0,ColliderSize.y*.5f,-.24f);}
        else
        {
            model.transform.localPosition+=Vector3.forward*.95f;
            FirePumper(w,l,h);ColliderSize=new Vector3(2.48f,Mathf.Max(h+.22f,3.17f),8.2f);ColliderCenter=new Vector3(0,ColliderSize.y*.5f,-.2f);
        }
        Finish();var actual=LocalBounds(transform,gameObject);ColliderSize=actual.size;ColliderCenter=actual.center;SetupAudio();var lightObj=new GameObject("Local emergency light wash");lightObj.transform.SetParent(transform,false);lightObj.transform.localPosition=new Vector3(0,Mathf.Max(1.85f,h+.1f),0);
        wash=lightObj.AddComponent<Light>();wash.type=LightType.Point;wash.range=7;wash.intensity=1.3f;wash.shadows=LightShadows.None;wash.enabled=false;
        return groups.ContainsKey("ledRed")&&groups.ContainsKey("ledBlue")&&groups.ContainsKey("ledWhite");
    }
    void Bar(float y,float z,float width,bool amber=false)
    {
        Box("dark",new Vector3(0,y-.035f,z),new Vector3(width+.12f,.10f,.34f));
        Box("silver",new Vector3(0,y-.085f,z),new Vector3(width*.82f,.055f,.29f));
        for(int i=0;i<8;i++)
        {
            float x=(i-3.5f)*width/8;
            Box(i<4?"ledRed":amber?"ledWhite":"ledBlue",new Vector3(x,y+.045f,z),new Vector3(width/8*.86f,.09f,.29f));
        }
        Box("ledWhite",new Vector3(0,y+.04f,z+.10f),new Vector3(.19f,.075f,.16f));
    }
    void Signals(float x,float y,float front,float rear)
    {
        // All front and rear emitters sit in continuous physical bumper housings.
        // Keep the lightbar on the roof; no unsupported extra bulbs in front of the hood.
        Box("dark",new Vector3(0,y,front-.055f),new Vector3(x*2+.32f,.23f,.16f));
        Box("silver",new Vector3(0,y-.10f,front-.04f),new Vector3(x*2+.2f,.045f,.13f));
        for(int s=-1;s<=1;s+=2)
        {
            Box(s<0?"ledRed":"ledBlue",new Vector3(s*x,y,front+.025f),new Vector3(.27f,.09f,.05f));
            Box("ledWhite",new Vector3(s*x*.63f,y,front+.025f),new Vector3(.20f,.08f,.05f));
            Box("dark",new Vector3(s*x,y,rear-.01f),new Vector3(.36f,.31f,.11f));
            Box("tail",new Vector3(s*x,y-.05f,rear-.075f),new Vector3(.27f,.10f,.04f));
            Box(s<0?"ledRed":"ledBlue",new Vector3(s*x,y+.07f,rear-.075f),new Vector3(.23f,.075f,.04f));
        }
    }
    void Cruiser(float width,float length,float height)
    {
        float roof=height+.025f;
        Bar(roof,.22f,width*.71f);Signals(width*.31f,.60f,length*.5f-.07f,-length*.5f+.07f);
        // The original police geometry stays intact; a subtle municipal door ID is added only at the body belt.
        for(int s=-1;s<=1;s+=2)Label("POLICE",Navy,new Vector3(s*(width*.48f+.012f),.86f,-.12f),Vector3.right*s,1.45f,.20f);
        Label("POLICE",Navy,new Vector3(0,.70f,-length*.5f-.018f),Vector3.back,.94f,.15f);
    }
    void Ambulance(float width,float length,float height)
    {
        float z=-.95f,bodyW=Mathf.Max(width,2.06f),side=bodyW*.5f;
        // Tall stepped rear medical compartment, cab glazing and detailed Strada wheels remain visible.
        Box("white",new Vector3(0,1.55f,z),new Vector3(bodyW,1.61f,3.08f));
        Box("white",new Vector3(0,2.38f,z+.08f),new Vector3(bodyW*.91f,.24f,2.93f));
        Box("white",new Vector3(0,2.03f,.58f),new Vector3(bodyW*.90f,.65f,.53f),Quaternion.Euler(-17,0,0));
        for(int s=-1;s<=1;s+=2)
        {
            Box("red",new Vector3(s*(side+.009f),1.08f,z),new Vector3(.025f,.25f,2.94f));
            Box("orange",new Vector3(s*(side+.014f),.91f,z),new Vector3(.028f,.07f,2.94f));
            Box("glass",new Vector3(s*(side+.017f),1.88f,z+.49f),new Vector3(.028f,.43f,.63f));
            Box("dark",new Vector3(s*(side+.023f),1.47f,z-.39f),new Vector3(.018f,.055f,.20f));
            Box("silver",new Vector3(s*(side+.035f),.77f,z-.70f),new Vector3(.07f,.07f,.95f));
            for(int j=0;j<4;j++)Box(j%2==0?"ledRed":"ledWhite",new Vector3(s*(side+.035f),2.26f,z-.99f+j*.62f),new Vector3(.07f,.12f,.28f));
            Label("AMBULANCE",Navy,new Vector3(s*(side+.025f),1.50f,z-.36f),Vector3.right*s,1.62f,.24f);
            Label("EMS 12",Navy,new Vector3(s*(side+.024f),1.82f,z-.63f),Vector3.right*s,.74f,.21f);
        }
        float rear=z-1.56f;
        Box("dark",new Vector3(0,1.52f,rear-.012f),new Vector3(.026f,1.35f,.025f));
        for(int s=-1;s<=1;s+=2)
        {
            Box("glass",new Vector3(s*.46f,1.94f,rear-.019f),new Vector3(.57f,.42f,.04f));
            Box("silver",new Vector3(s*.14f,1.45f,rear-.035f),new Vector3(.13f,.052f,.035f));
            for(int j=0;j<5;j++)Box(j%2==0?"orange":"reflective",new Vector3(s*.48f, .83f+j*.104f,rear-.025f),new Vector3(.94f,.077f,.035f),Quaternion.Euler(0,0,s*13));
        }
        Label("EMS",Navy,new Vector3(0,1.49f,rear-.047f),Vector3.back,.72f,.19f);
        Box("silver",new Vector3(0,.56f,rear-.08f),new Vector3(bodyW,.12f,.25f));
        Bar(2.53f,.38f,bodyW*.80f);Signals(.69f,.65f,length*.5f-.055f,rear);
    }
    void FirePumper(float width,float length,float height)
    {
        const float x=1.22f,z=-1.94f,rear=-4.08f;
        Box("dark",new Vector3(0,.58f,z),new Vector3(2.2f,.34f,4.4f));
        Box("red",new Vector3(0,1.83f,z),new Vector3(2.4f,2.06f,4.28f));
        Box("white",new Vector3(0,2.94f,z),new Vector3(2.28f,.18f,4.03f));
        // Rear independent axle, wheel hubs, black fender and silver step tread.
        for(int s=-1;s<=1;s+=2)
        {
            Cylinder("dark",new Vector3(s*1.015f,.50f,-3.10f),new Vector3(1.0f,.36f,1.0f),Quaternion.Euler(0,0,90));
            Cylinder("silver",new Vector3(s*1.222f,.50f,-3.10f),new Vector3(.59f,.085f,.59f),Quaternion.Euler(0,0,90));
            Cylinder("dark",new Vector3(s*1.287f,.50f,-3.10f),new Vector3(.24f,.075f,.24f),Quaternion.Euler(0,0,90));
            Box("dark",new Vector3(s*1.205f,1.0f,-3.10f),new Vector3(.125f,.13f,1.27f));
            Box("silver",new Vector3(s*1.27f,.79f,-.90f),new Vector3(.22f,.10f,1.62f));
            Box("white",new Vector3(s*(x+.012f),2.49f,z),new Vector3(.035f,.20f,4.05f));
            Box("reflective",new Vector3(s*(x+.018f),1.04f,z),new Vector3(.045f,.065f,3.98f));
            for(int panel=0;panel<3;panel++)
            {
                float pz=-.57f-panel*1.10f;
                Box("dark",new Vector3(s*(x+.025f),1.78f,pz),new Vector3(.04f,1.08f,.91f));
                Box("silver",new Vector3(s*(x+.049f),1.78f,pz),new Vector3(.03f,1.00f,.85f));
                for(int row=0;row<10;row++)Box("dark",new Vector3(s*(x+.069f),1.32f+row*.097f,pz),new Vector3(.022f,.014f,.79f));
                Box("dark",new Vector3(s*(x+.073f),1.36f,pz),new Vector3(.045f,.05f,.29f));
            }
            // Pump manifold and hose outlet fittings add visibly different apparatus detail.
            for(int j=0;j<3;j++)Cylinder("dark",new Vector3(s*(x+.07f),1.20f,.18f-j*.24f),new Vector3(.14f,.08f,.14f),Quaternion.Euler(0,0,90));
            for(int j=0;j<2;j++)Box(j==0?"ledRed":"ledWhite",new Vector3(s*(x+.04f),2.71f,-.1f-j*3.48f),new Vector3(.085f,.12f,.31f));
            Label("FIRE RESCUE",Red,new Vector3(s*(x+.043f),2.49f,z),Vector3.right*s,2.23f,.19f);
            Label("41",White,new Vector3(s*(x+.028f),2.75f,-.30f),Vector3.right*s,.48f,.22f);
        }
        // Proper ladder rails/rungs and hose bed, not a smooth recolored truck box.
        for(int k=-1;k<=1;k+=2)Box("silver",new Vector3(k*.37f,3.12f,z),new Vector3(.07f,.075f,3.45f));
        for(int j=0;j<11;j++)Box("silver",new Vector3(0,3.13f,z-1.56f+j*.30f),new Vector3(.78f,.065f,.07f));
        for(int j=0;j<3;j++)Cylinder("dark",new Vector3(.76f,3.08f,z-.75f+j*.48f),new Vector3(.29f,.71f,.29f),Quaternion.Euler(90,0,0));
        Box("silver",new Vector3(0,.72f,rear-.13f),new Vector3(2.43f,.15f,.29f));
        Box("silver",new Vector3(0,1.86f,rear-.019f),new Vector3(1.24f,1.1f,.035f));
        for(int j=0;j<11;j++)Box("dark",new Vector3(0,1.38f+j*.092f,rear-.04f),new Vector3(1.16f,.016f,.023f));
        for(int s=-1;s<=1;s+=2)for(int j=0;j<6;j++)
            Box(j%2==0?"orange":"reflective",new Vector3(s*.82f,.97f+j*.105f,rear-.045f),new Vector3(.68f,.078f,.035f),Quaternion.Euler(0,0,s*18));
        Label("FIRE 41",Red,new Vector3(0,2.51f,rear-.05f),Vector3.back,1.40f,.23f);
        float cabFront=.95f+length*.5f;
        // Give the otherwise very dark recovered cab identifiable rescue-truck
        // door panels, side glass, a bright front fascia and a grille.
        float cabSide=width*.5f,doorZ=cabFront-Mathf.Min(1.25f,length*.28f);
        for(int s=-1;s<=1;s+=2)
        {
            Box("red",new Vector3(s*(cabSide-.02f),height*.43f,doorZ),new Vector3(.12f,height*.34f,1.18f));
            Box("dark",new Vector3(s*(cabSide+.036f),height*.73f,doorZ+.08f),new Vector3(.055f,height*.24f,1.12f));
            Box("glass",new Vector3(s*(cabSide+.065f),height*.74f,doorZ+.08f),new Vector3(.034f,height*.19f,.99f));
            Box("silver",new Vector3(s*(cabSide+.051f),height*.48f,doorZ-.32f),new Vector3(.045f,.055f,.22f));
            Label("FIRE 41",White,new Vector3(s*(cabSide+.051f),height*.43f,doorZ),Vector3.right*s,.88f,.20f);
        }
        Box("red",new Vector3(0,height*.36f,cabFront-.07f),new Vector3(width*.93f,height*.25f,.16f));
        Box("dark",new Vector3(0,height*.38f,cabFront+.02f),new Vector3(width*.62f,height*.20f,.055f));
        for(int j=0;j<5;j++)Box("silver",new Vector3(0,height*(.30f+j*.037f),cabFront+.054f),new Vector3(width*.60f,.036f,.035f));
        Bar(height+.035f,1.40f,1.85f);Bar(3.08f,-3.66f,1.9f);
        Signals(width*.34f,.70f,cabFront-.035f,rear);
    }
    void SetupAudio()
    {
        siren=gameObject.AddComponent<AudioSource>();siren.playOnAwake=false;siren.loop=true;
        siren.spatialBlend=1;siren.rolloffMode=AudioRolloffMode.Linear;siren.minDistance=6;siren.maxDistance=95;
        siren.dopplerLevel=.25f;siren.priority=100;siren.volume=0;
        // Original non-musical continuous alert wail. Periodic analytic phase makes a seamless loop,
        // with a moving sweep, harmonic rasp and distinct slower/lower fire-engine pitch.
        const int hz=16000;float period=Kind==Service.Police?2.5f:Kind==Service.Ambulance?3:4;
        float mean=Kind==Service.Fire?650:850,span=Kind==Service.Fire?260:335;
        var data=new float[Mathf.RoundToInt(hz*period)];
        for(int i=0;i<data.Length;i++)
        {
            float t=i/(float)hz,cycle=2*Mathf.PI*t/period;
            float a=2*Mathf.PI*mean*t+span*period*Mathf.Sin(cycle);
            data[i]=(Mathf.Sin(a)*.57f+Mathf.Sin(a*2)*.17f+Mathf.Sin(a*3)*.09f)*(.90f+.1f*Mathf.Cos(cycle));
        }
        sirenClip=AudioClip.Create("Original "+Kind+" emergency wail",data.Length,1,hz,false);sirenClip.SetData(data,0);owned.Add(sirenClip);siren.clip=sirenClip;
    }
    void Lamp(string id,Color color,float gain)
    {
        if(!groups.TryGetValue(id,out var r)||!r)return;
        block.Clear();block.SetColor("_Color",Color.Lerp(color*.32f,color,Mathf.Clamp01(gain)));
        block.SetColor("_EmissionColor",color*gain*2.4f);r.SetPropertyBlock(block);
    }
    // Alternating modest local flashes, no full-screen effect, lights kept steady when parked at an incident.
    public void SignalsAt(float time,bool moving,float speed,Vector3 listener,int quality,bool brake)
    {
        float f=Mathf.Repeat((time+seed)*1.85f,1),r=Mathf.Clamp01((.50f-f)*8),b=Mathf.Clamp01((f-.50f)*8);
        float quiet=Mathf.Abs(Mathf.Sin(f*Mathf.PI*2));r*=.35f+.65f*quiet;b*=.35f+.65f*quiet;
        var red=new Color(1,.055f,.025f);var blue=Kind==Service.Fire?new Color(1,.24f,.035f):new Color(.04f,.28f,1);
        Lamp("ledRed",red,r);Lamp("ledBlue",blue,b);Lamp("ledWhite",new Color(.7f,.88f,1),moving?Mathf.Max(r,b)*.68f:.2f);
        Lamp("tail",new Color(1,.04f,.025f),brake?1:.28f);FlashStrength=Mathf.Max(r,b);
        // One no-shadow light only near street-level listener, never dozens of point lights.
        float dist=(transform.position-listener).sqrMagnitude;if(wash){wash.enabled=quality>0&&dist<36*36;wash.color=r>b?red:blue;wash.intensity=FlashStrength*1.7f;}
        if(strada!=null)strada.Move(speed,Time.deltaTime,brake);
        SirenRequested=moving&&dist<95*95;if(siren)
        {
            siren.volume=PeakFoley.Volume*.62f;
            if(SirenRequested&&!wasPaused&&!siren.isPlaying)siren.Play();
            if(!SirenRequested&&siren.isPlaying)siren.Stop();
        }
    }
    public void SetPaused(bool pause){if(pause==wasPaused)return;wasPaused=pause;if(siren){if(pause)siren.Pause();else if(SirenRequested)siren.UnPause();}}
    void OnDisable(){SirenRequested=false;if(siren)siren.Stop();if(wash)wash.enabled=false;}
    void OnDestroy(){foreach(var o in owned)if(o)Destroy(o);}
#if PEAK_AUTOTEST
    public bool TestHardware()
    {
        if(Kind==Service.Ambulance&&(string.IsNullOrEmpty(SourceArt)||!SourceArt.StartsWith("Strada Borgo",StringComparison.Ordinal)))return false;
        if(!quad||quad.uv[0].x!=1||quad.uv[1].x!=0)return false;
        if(string.IsNullOrEmpty(SourceArt)||BodyTriangles<120||EquipmentGroups<4||!sirenClip||sirenClip.length<2||sirenClip.channels!=1)return false;
        if(!groups.TryGetValue("ledRed",out var r)||!r||!groups.TryGetValue("ledBlue",out var b)||!b||!groups.ContainsKey("ledWhite"))return false;
        if(!r.GetComponent<MeshFilter>().sharedMesh||!b.GetComponent<MeshFilter>().sharedMesh||ColliderSize.z<4||ColliderSize.x<1.5f)return false;
        // Read real per-renderer emission properties across an alternating cycle.
        var p=new MaterialPropertyBlock();SignalsAt(.06f-seed,false,0,transform.position,0,false);r.GetPropertyBlock(p);float first=p.GetColor("_EmissionColor").r;
        SignalsAt(.37f-seed,false,0,transform.position,0,false);b.GetPropertyBlock(p);float second=p.GetColor("_EmissionColor").maxColorComponent;
        var data=new float[sirenClip.samples];if(!sirenClip.GetData(data,0))return false;double rms=0;float peak=0;foreach(float q in data){rms+=q*q;peak=Mathf.Max(peak,Mathf.Abs(q));}
        return first>.15f&&second>.15f&&peak<.99f&&Math.Sqrt(rms/data.Length)>.1;
    }
#endif
}
