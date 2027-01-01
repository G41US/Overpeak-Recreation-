using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Pad=PeakPlayer.Pad;

// Everything drawn on the screen: status, minimap, touch buttons and the menu pages.
public sealed class GameHud : MonoBehaviour
{
    static readonly Color Glass=new Color(.07f,.09f,.13f,.62f),Card=new Color(.11f,.12f,.15f,.97f),RowTint=new Color(1,1,1,.07f),Dim=new Color(1,1,1,.6f);
    static readonly Color Blue=new Color(.04f,.52f,1),Green=new Color(.19f,.82f,.35f),Orange=new Color(1,.62f,.04f),Red=new Color(1,.27f,.23f),Purple=new Color(.75f,.35f,.95f),Gray=new Color(.55f,.55f,.58f);

    CityGame game; UpdateCheck updates; Font medium,bold; Sprite round,disc;
    RectTransform screen,safe,play,page,loading,bar; Text loadingText,status,speed,street,toast,incidentText; Image shield; CanvasGroup controls; RoadMap radar; RectTransform radarRoot,heroArrow,radarDrone,radarPin,radarIncident;
    RectTransform droneMark,pinMark,incidentMark; Text droneText,pinText,incidentDistance; Image droneHealth; RectTransform stickBase,stick; Image reticle; Texture2D stickRing;
    readonly Dictionary<Pad,(RectTransform root,Image back,RawImage icon)> pads=new Dictionary<Pad,(RectTransform,Image,RawImage)>();
    readonly Dictionary<string,Texture2D> icons=new Dictionary<string,Texture2D>(); string current=""; float toastUntil,nextText; float mapZoom=6; Rect safeArea; RectTransform dot;

    // ---- building blocks
    static Sprite Shape(int size,int radius)
    {
        var t=new Texture2D(size,size,TextureFormat.RGBA32,false);var px=new Color32[size*size];float c=(size-1)*.5f,inner=size*.5f-radius;
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){float dx=Mathf.Max(0,Mathf.Abs(x-c)-inner),dy=Mathf.Max(0,Mathf.Abs(y-c)-inner);px[y*size+x]=new Color32(255,255,255,(byte)(Mathf.Clamp01(radius-Mathf.Sqrt(dx*dx+dy*dy))*255));}
        t.SetPixels32(px);t.Apply(false,true);return Sprite.Create(t,new Rect(0,0,size,size),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,Vector4.one*(radius<size/2?radius:0));
    }
    RectTransform Box(string name,Transform parent,Vector2 anchor,Vector2 pivot,Vector2 at,Vector2 size)
    {
        var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();r.SetParent(parent,false);r.anchorMin=r.anchorMax=anchor;r.pivot=pivot;r.anchoredPosition=at;r.sizeDelta=size;return r;
    }
    RectTransform Fill(string name,Transform parent)
    {
        var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();r.SetParent(parent,false);r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;return r;
    }
    Image Paint(RectTransform r,Color c,Sprite s=null,bool touch=false){var i=r.gameObject.AddComponent<Image>();i.color=c;i.sprite=s;if(s==round)i.type=Image.Type.Sliced;i.raycastTarget=touch;return i;}
    Text Write(Transform parent,string text,int size,Color c,TextAnchor align,bool strong=false)
    {
        var r=Fill("Text",parent);var t=r.gameObject.AddComponent<Text>();t.font=strong?bold:medium;t.fontSize=size;t.color=c;t.alignment=align;t.text=text;t.raycastTarget=false;t.horizontalOverflow=HorizontalWrapMode.Wrap;t.verticalOverflow=VerticalWrapMode.Truncate;return t;
    }
    RawImage Icon(Transform parent,string name,float size,Color c)
    {
        if(!icons.TryGetValue(name,out var tex))icons[name]=tex=Resources.Load<Texture2D>("UI/"+name);
        var i=Box(name,parent,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*size).gameObject.AddComponent<RawImage>();i.texture=tex;i.color=c;i.raycastTarget=false;return i;
    }
    static void Tap(RectTransform r,Action a){var b=r.gameObject.AddComponent<Button>();b.onClick.AddListener(()=>a());}

    Texture2D OriginalControl(string name)
    {
        string key="original:"+name;
        if(!icons.TryGetValue(key,out var texture))icons[key]=texture=Resources.Load<Texture2D>("RecoveredFlight/Controls/"+name);
        if(!texture)throw new InvalidOperationException("Missing original control sprite "+name);
        return texture;
    }
    static RawImage DrawTexture(RectTransform r,Texture texture)
    {
        var image=r.gameObject.AddComponent<RawImage>();image.texture=texture;image.raycastTarget=false;return image;
    }
    static Texture2D StickRing()
    {
        const int size=150;var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);
        var c=new Vector2((size-1)*.5f,(size-1)*.5f);var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            float d=(new Vector2(x,y)-c).magnitude;
            float outer=Mathf.Clamp01(1.35f-Mathf.Abs(d-73)),inner=Mathf.Clamp01(.85f-Mathf.Abs(d-54));
            if(outer>0||inner>0)pixels[y*size+x]=new Color32(255,255,255,(byte)(Mathf.Max(outer*.325f,inner*.27f)*255));
            else if(d<74)pixels[y*size+x]=new Color32(0,0,0,34);
        }
        texture.SetPixels32(pixels);texture.Apply(false,true);return texture;
    }
    public void Begin(CityGame g)
    {
        game=g;medium=Resources.Load<Font>("UI/Medium");bold=Resources.Load<Font>("UI/Bold");round=Shape(64,22);disc=Shape(128,64);updates=gameObject.AddComponent<UpdateCheck>();updates.Changed+=()=>{if(current=="updates")OpenUpdates();};
        new GameObject("Touch events",typeof(EventSystem),typeof(StandaloneInputModule)).transform.SetParent(transform);
        // Touch pads use real pixels, because PeakPlayer reads the fingers in pixels.
        var pixels=new GameObject("Controls",typeof(Canvas),typeof(CanvasGroup)).GetComponent<Canvas>();pixels.transform.SetParent(transform);pixels.renderMode=RenderMode.ScreenSpaceOverlay;pixels.sortingOrder=1;controls=pixels.GetComponent<CanvasGroup>();controls.blocksRaycasts=false;controls.alpha=0;
        RectTransform Spot(string n){var r=Box(n,pixels.transform,Vector2.zero,Vector2.one*.5f,Vector2.zero,Vector2.one);return r;}
        stickBase=Spot("Stick area");stickRing=StickRing();DrawTexture(stickBase,stickRing);stick=Spot("Stick");DrawTexture(stick,OriginalControl("Knob"));
        foreach(var p in new[]{Pad.Fly,Pad.Boost,Pad.Punch,Pad.Beam,Pad.Pulse}){var r=Spot(p.ToString());var back=Paint(r,Color.clear,disc);var icon=DrawTexture(Box("Original icon",r,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*10),OriginalControl("Button_Attack"));pads[p]=(r,back,icon);}
        var canvas=new GameObject("Screen",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster)).GetComponent<Canvas>();canvas.transform.SetParent(transform);canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=2;
        var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,720);scaler.matchWidthOrHeight=1;
        screen=(RectTransform)canvas.transform;
        safe=Fill("Safe area",screen);play=Fill("Playing",safe);BuildStatus();play.gameObject.SetActive(false);
        loading=Fill("Loading",screen);Paint(loading,new Color(.05f,.07f,.11f));
        Write(Box("Title",loading,new Vector2(.5f,.58f),Vector2.one*.5f,Vector2.zero,new Vector2(900,110)),"PEAK",84,Color.white,TextAnchor.MiddleCenter,true);
        loadingText=Write(Box("Progress",loading,new Vector2(.5f,.40f),Vector2.one*.5f,Vector2.zero,new Vector2(900,90)),"",24,Dim,TextAnchor.MiddleCenter);
        var track=Box("Track",loading,new Vector2(.5f,.32f),Vector2.one*.5f,Vector2.zero,new Vector2(360,8));Paint(track,new Color(1,1,1,.15f));bar=Box("Bar",track,new Vector2(0,.5f),new Vector2(0,.5f),Vector2.zero,new Vector2(0,8));Paint(bar,Color.white);
    }
    public void Loading(string text,float done){loadingText.text=text;bar.sizeDelta=new Vector2(360*Mathf.Clamp01(done),8);}
    public void Play()
    {
        Destroy(loading.gameObject);play.gameObject.SetActive(true);controls.alpha=1;radar.game=game;game.Patrol.Said+=Say;if(game.Missions)game.Missions.Said+=Say;StartCoroutine(updates.Check());
    }
    public void Say(string text){toast.text=text;toastUntil=Time.unscaledTime+4;}

    void BuildStatus()
    {
        // top left: minimap with the street below it
        radarRoot=Box("Minimap",play,new Vector2(0,1),new Vector2(0,1),new Vector2(20,-18),new Vector2(148,148));Paint(radarRoot,new Color(.10f,.14f,.19f,.92f),disc,true);radarRoot.gameObject.AddComponent<Mask>();Tap(radarRoot,OpenMap);
        radar=Fill("Roads",radarRoot).gameObject.AddComponent<RoadMap>();radar.color=new Color(.62f,.70f,.78f);radar.raycastTarget=false;
        radarPin=Box("Waypoint",radarRoot,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*14);Paint(radarPin,Green,disc);
        radarDrone=Box("Drone",radarRoot,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*12);Paint(radarDrone,Red,disc);
        radarIncident=Box("Incident",radarRoot,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*13);Paint(radarIncident,Orange,disc);
        heroArrow=Icon(radarRoot,"arrow",24,Color.white).rectTransform;
        var sign=Box("Street",play,new Vector2(0,1),new Vector2(0,1),new Vector2(20,-174),new Vector2(190,32));Paint(sign,new Color(.03f,.42f,.24f,.95f),round);street=Write(sign,"",17,Color.white,TextAnchor.MiddleCenter,true);street.resizeTextForBestFit=true;street.resizeTextMinSize=11;street.resizeTextMaxSize=17;
        // top middle: patrol and shield
        var pill=Box("Patrol",play,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-18),new Vector2(430,58));Paint(pill,Glass,round);
        status=Write(pill,"",19,Color.white,TextAnchor.UpperCenter,true);status.rectTransform.offsetMax=new Vector2(0,-9);
        var track=Box("Shield",pill,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,11),new Vector2(390,7));Paint(track,new Color(1,1,1,.16f));
        shield=Paint(Box("Level",track,new Vector2(0,.5f),new Vector2(0,.5f),Vector2.zero,new Vector2(390,7)),Green);
        speed=Write(Box("Speed",play,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-80),new Vector2(430,26)),"",17,new Color(1,1,1,.85f),TextAnchor.MiddleCenter);Shade(speed);
        toast=Write(Box("Message",play,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-151),new Vector2(700,40)),"",25,Color.white,TextAnchor.MiddleCenter,true);Shade(toast);
        incidentText=Write(Box("Incident instruction",play,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-110),new Vector2(700,36)),"",18,new Color(1,.8f,.35f),TextAnchor.MiddleCenter,true);Shade(incidentText);
        // top right: pause
        var pause=Box("Pause",play,Vector2.one,Vector2.one,new Vector2(-20,-18),new Vector2(62,62));Paint(pause,Glass,disc,true);Icon(pause,"pause",30,Color.white);Tap(pause,OpenPause);
        dot=Box("Update ready",pause,Vector2.one,Vector2.one,new Vector2(-2,-2),new Vector2(16,16));Paint(dot,Red,disc);dot.gameObject.SetActive(false);
        reticle=Paint(Box("Aim",screen,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*8),Color.white,disc);
        droneMark=Box("Drone mark",screen,Vector2.zero,Vector2.one*.5f,Vector2.zero,new Vector2(96,34));Paint(droneMark,new Color(.62f,.07f,.05f,.85f),round);droneText=Write(droneMark,"",16,Color.white,TextAnchor.MiddleCenter,true);droneHealth=Paint(Box("Health",droneMark,Vector2.zero,new Vector2(0,1),new Vector2(6,-3),new Vector2(84,5)),Red);
        pinMark=Box("Waypoint mark",screen,Vector2.zero,Vector2.one*.5f,Vector2.zero,new Vector2(96,34));Paint(pinMark,new Color(.05f,.5f,.2f,.9f),round);pinText=Write(pinMark,"",16,Color.white,TextAnchor.MiddleCenter,true);
        incidentMark=Box("Incident mark",screen,Vector2.zero,Vector2.one*.5f,Vector2.zero,new Vector2(96,34));Paint(incidentMark,new Color(.75f,.36f,.04f,.92f),round);incidentDistance=Write(incidentMark,"",16,Color.white,TextAnchor.MiddleCenter,true);
        Write(Box("Map credit",play,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,4),new Vector2(460,18)),"NYC Open Data · © OpenStreetMap · Overture Maps",11,new Color(1,1,1,.55f),TextAnchor.MiddleCenter);
    }
    static void Shade(Graphic g){var s=g.gameObject.AddComponent<Shadow>();s.effectColor=new Color(0,0,0,.7f);s.effectDistance=new Vector2(1.5f,-1.5f);}

    void LateUpdate()
    {
        var area=Screen.safeArea;
        if(area!=safeArea&&Screen.width>0){safeArea=area;safe.anchorMin=new Vector2(area.xMin/Screen.width,area.yMin/Screen.height);safe.anchorMax=new Vector2(area.xMax/Screen.width,area.yMax/Screen.height);}
        if(!game.Ready)return;
        if(Input.GetKeyDown(KeyCode.Escape)){if(page)Close();else OpenPause();}
        bool playing=!page;if(reticle.gameObject.activeSelf!=playing){reticle.gameObject.SetActive(playing);controls.alpha=playing?1:0;play.gameObject.SetActive(playing);}
        if(!playing){droneMark.gameObject.SetActive(false);pinMark.gameObject.SetActive(false);incidentMark.gameObject.SetActive(false);return;}
        var p=game.Player;reticle.color=Time.time<p.HitFlash?Orange:new Color(1,1,1,.8f);DrawControls(p);
        var drone=game.Patrol.Drone;Mark(droneMark,droneText,drone?drone.transform.position:(Vector3?)null);if(drone)droneHealth.rectTransform.sizeDelta=new Vector2(84*Mathf.Clamp01(game.Patrol.DroneHealth),5);
        Mark(pinMark,pinText,game.Waypoint.HasValue?game.Waypoint.Value+Vector3.up*12:(Vector3?)null);
        heroArrow.localRotation=Quaternion.Euler(0,0,45-p.Yaw); // the drawing points to the north-west
        Radar(radarDrone,drone?drone.transform.position:(Vector3?)null);Radar(radarPin,game.Waypoint);
        var mission=game.Missions;Mark(incidentMark,incidentDistance,mission?mission.Marker:null);Radar(radarIncident,mission?mission.Marker:null);
        incidentText.text=mission&&mission.Active?mission.Instruction:(p.Holding?"Lift again to release":"");
        toast.color=new Color(1,1,1,Mathf.Clamp01((toastUntil-Time.unscaledTime)*2));
        if(Time.unscaledTime<nextText)return;nextText=Time.unscaledTime+.2f;
        var patrol=game.Patrol;status.text="Patrol "+patrol.Level+"   Drone "+Mathf.Min(3,patrol.Cleared+1)+" of 3   Rep "+patrol.Reputation;
        shield.rectTransform.sizeDelta=new Vector2(390*patrol.Shield/100f,7);shield.color=Time.time<patrol.Flash+.2f?Red:patrol.Shield>35?Green:Orange;
        speed.text=Mathf.RoundToInt(p.Speed*3.6f)+" km/h    "+Mathf.RoundToInt(p.transform.position.y)+" m";
        string name=p.transform.position.y<160?game.City.StreetName(p.transform.position):"";street.text=name;street.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(name));
        dot.gameObject.SetActive(updates.Available!=null);radar.SetVerticesDirty();
    }
    void DrawControls(PeakPlayer p)
    {
        float u=p.Unit/60;if(u<=0)return;
        Vector2 Px(Rect r)=>new Vector2(r.center.x,Screen.height-r.center.y);
        var c=Px(p.PadRect(Pad.Walk));stickBase.anchoredPosition=c;stickBase.sizeDelta=Vector2.one*150*u;stick.anchoredPosition=c+p.StickVisual*65*u;stick.sizeDelta=Vector2.one*64*u;
        foreach(var pair in pads)
        {
            var r=p.PadRect(pair.Key);var (root,back,icon)=pair.Value;bool on=r.width>1;if(root.gameObject.activeSelf!=on)root.gameObject.SetActive(on);if(!on)continue;
            root.anchoredPosition=Px(r);root.sizeDelta=new Vector2(r.width,r.height);
            string name;Vector2 size,offset=Vector2.zero;
            switch(pair.Key)
            {
                case Pad.Fly:name="Button_Hover";size=new Vector2(62,62);break;
                case Pad.Boost:name="Tutorial_Button_FlightLock";size=new Vector2(40,40);break;
                case Pad.Punch:
                    name=p.Flying?"Button_Boost":"Button_Attack";
                    size=p.Flying?new Vector2(140,132):new Vector2(121.42f,114.2f);
                    offset=p.Flying?new Vector2(-17.3f,15.2f):new Vector2(-12.2f,12.76f);break;
                case Pad.Beam:name="Button_Laser";size=new Vector2(79,79);offset=new Vector2(9.4f,1.1f);break;
                default:name="Button_Force";size=new Vector2(80,80);offset=new Vector2(-.6f,11.5f);break;
            }
            icon.texture=OriginalControl(name);icon.rectTransform.sizeDelta=size*u;icon.rectTransform.anchoredPosition=offset*u;
            bool down=p.Pressed(pair.Key);back.color=Color.clear;
            icon.color=down?new Color(1,1,.85f,1):new Color(1,1,1,pair.Key==Pad.Boost?.75f:1);
        }
    }
    // Keeps a mark on the target, or on the edge of the screen when it is out of view.
    void Mark(RectTransform mark,Text text,Vector3? target)
    {
        if(mark.gameObject.activeSelf!=target.HasValue)mark.gameObject.SetActive(target.HasValue);if(!target.HasValue)return;
        var v=game.Player.View.WorldToViewportPoint(target.Value);if(v.z<0){v.x=1-v.x;v.y=.18f;v.x=v.x<.5f?0:1;}
        var size=screen.rect.size;mark.anchoredPosition=new Vector2(Mathf.Clamp(v.x*size.x,size.x*.25f,size.x*.80f),Mathf.Clamp(v.y*size.y+34,size.y*.16f,size.y*.74f));
        float m=Vector3.Distance(target.Value,game.Player.transform.position);text.text=m>=1000?(m/1000).ToString("0.0")+" km":Mathf.RoundToInt(m)+" m";
    }
    void Radar(RectTransform mark,Vector3? target)
    {
        if(mark.gameObject.activeSelf!=target.HasValue)mark.gameObject.SetActive(target.HasValue);if(!target.HasValue)return;
        var d=target.Value-game.Player.transform.position;mark.anchoredPosition=Vector2.ClampMagnitude(new Vector2(d.x,d.z)*RoadMap.Scale,64);
    }

    // ---- menu pages
    RectTransform Page(string id,string title,float width,float height)
    {
        if(page)Destroy(page.gameObject);current=id;Time.timeScale=0;game.Player.ReleaseInput();
        page=Fill("Menu",screen);Paint(page,new Color(.02f,.03f,.05f,.72f),null,true);
        var card=Box("Card",page,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,new Vector2(width,height));Paint(card,Card,round,true);
        Write(Box("Title",card,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-16),new Vector2(width-140,44)),title,26,Color.white,TextAnchor.MiddleCenter,true);
        var close=Box("Close",card,Vector2.one,Vector2.one,new Vector2(-14,-14),new Vector2(48,48));Paint(close,RowTint,disc,true);Icon(close,"close",22,Dim);Tap(close,id=="pause"?(Action)Close:OpenPause);
        return card;
    }
    public void Close(){if(page)Destroy(page.gameObject);page=null;current="";Time.timeScale=1;}
    RectTransform Row(RectTransform card,int index,string icon,Color tint,string title,string value,Action tap)
    {
        var r=Box(title,card,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-76-index*70),new Vector2(card.sizeDelta.x-40,62));Paint(r,RowTint,round,true);
        var tile=Box("Icon",r,new Vector2(0,.5f),new Vector2(0,.5f),new Vector2(13,0),new Vector2(38,38));Paint(tile,tint,round).pixelsPerUnitMultiplier=2.2f;Icon(tile,icon,24,Color.white);
        var t=Write(r,title,21,Color.white,TextAnchor.MiddleLeft);t.rectTransform.offsetMin=new Vector2(66,0);
        if(value!=null){var v=Write(r,value,19,Dim,TextAnchor.MiddleRight);v.rectTransform.offsetMax=new Vector2(tap!=null?-44:-18,0);}
        if(tap!=null){var n=Icon(r,"next",18,new Color(1,1,1,.35f)).rectTransform;n.anchorMin=n.anchorMax=new Vector2(1,.5f);n.anchoredPosition=new Vector2(-22,0);Tap(r,tap);}
        return r;
    }
    public void OpenPause()
    {
        var c=Page("pause","Paused",520,410);
        Row(c,0,"play",Green,"Resume",null,Close);Row(c,1,"map",Orange,"Map",null,OpenMap);
        Row(c,2,"settings",Gray,"Settings",updates.Available!=null?"Update ready":null,OpenSettings);Row(c,3,"home",Blue,"Back to Times Square",null,()=>{Close();game.Travel(game.Player.spawn);});
        Write(Box("Version",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,10),new Vector2(400,24)),"Peak "+Application.version+" | Recovered hero",15,new Color(1,1,1,.4f),TextAnchor.MiddleCenter);
    }
    public void OpenSettings()
    {
        var c=Page("settings","Settings",600,450);
        Row(c,0,"quality",Blue,"Graphics",new[]{"Low","Medium","High"}[game.Quality],()=>{game.SetQuality((game.Quality+1)%3);OpenSettings();});
        bool night=game.Look.Night;Row(c,1,night?"night":"day",night?Purple:Orange,"Time of day",night?"Night":"Day",()=>{game.SetNight(!night);OpenSettings();});
        float look=game.Player.lookSpeed;Row(c,2,"look",Green,"Camera speed",look<.9f?"Slow":look>1.1f?"Fast":"Normal",()=>{game.Player.lookSpeed=look<.9f?1:look>1.1f?.65f:1.45f;PlayerPrefs.SetFloat("peak.look",game.Player.lookSpeed);OpenSettings();});
        var fx=game.Player.GetComponent<FlightEffects>();Row(c,4,"look",Green,"Camera shake",fx&&fx.MotionEffectsStrength>.01f?"On":"Off",()=>{if(fx){fx.MotionEffectsStrength=fx.MotionEffectsStrength>.01f?0:1;PlayerPrefs.SetFloat("peak.cameraShake",fx.MotionEffectsStrength);}OpenSettings();});
        Row(c,3,"download",Red,"Check for updates",updates.Available!=null?"New version":Application.version,()=>{OpenUpdates();StartCoroutine(updates.Check());});
    }
    void OpenUpdates()
    {
        var c=Page("updates","Updates",600,310);
        Row(c,0,"quality",Gray,"Installed",Application.version+" • Recovered hero",null);Row(c,1,"refresh",Blue,updates.Status,updates.Checking?null:"Check again",updates.Checking?(Action)null:()=>StartCoroutine(updates.Check()));
        if(updates.Available!=null)Row(c,2,"download",Green,"Download "+updates.Available,(updates.Bytes/1000000)+" MB",updates.Download);
    }
    public void OpenMap()
    {
        var c=Page("map","Tap the map to set a waypoint",1000,690);const float size=560;
        var r=Box("Map",c,new Vector2(0,0),new Vector2(0,0),new Vector2(30,30),Vector2.one*size);var image=r.gameObject.AddComponent<RawImage>();image.texture=Resources.Load<Texture2D>("NYC/map");
        var a=game.MapArea;Vector2 UV(Vector3 w)=>new Vector2((w.x-a.xMin)/a.width,(w.z-a.yMin)/a.height);float span=1/mapZoom;var me=UV(game.Player.transform.position);
        var view=new Rect(Mathf.Clamp(me.x-span/2,0,1-span),Mathf.Clamp(me.y-span/2,0,1-span),span,span);image.uvRect=view;
        void Dot(Vector3 w,Color color,float s){var uv=(UV(w)-view.position)/span;if(uv.x<0||uv.y<0||uv.x>1||uv.y>1)return;var ring=Box("Mark",r,uv,Vector2.one*.5f,Vector2.zero,Vector2.one*(s+6));Paint(ring,Color.white,disc);Paint(Box("Dot",ring,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*s),color,disc);}
        if(game.Patrol.Drone)Dot(game.Patrol.Drone.transform.position,Red,12);if(game.Missions&&game.Missions.Marker.HasValue)Dot(game.Missions.Marker.Value,Orange,14);if(game.Waypoint.HasValue)Dot(game.Waypoint.Value,Green,16);Dot(game.Player.transform.position,Blue,16);
        var click=r.gameObject.AddComponent<EventTrigger>();var entry=new EventTrigger.Entry{eventID=EventTriggerType.PointerClick};
        entry.callback.AddListener(e=>
        {
            var d=(PointerEventData)e;if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(r,d.position,d.pressEventCamera,out var at))return;
            var uv=view.position+at/size*span;game.Waypoint=new Vector3(a.xMin+uv.x*a.width,0,a.yMin+uv.y*a.height);OpenMap();
        });click.triggers.Add(entry);
        RectTransform Side(int i,string icon,Color tint,string title,Action tap)
        {
            var b=Box(title,c,Vector2.one,Vector2.one,new Vector2(-30,-90-i*76),new Vector2(350,64));Paint(b,RowTint,round,true);var tile=Box("Icon",b,new Vector2(0,.5f),new Vector2(0,.5f),new Vector2(13,0),new Vector2(38,38));Paint(tile,tint,round).pixelsPerUnitMultiplier=2.2f;Icon(tile,icon,24,Color.white);
            var t=Write(b,title,20,Color.white,TextAnchor.MiddleLeft);t.rectTransform.offsetMin=new Vector2(66,0);Tap(b,tap);return b;
        }
        Side(0,"map",Blue,mapZoom>1?"Show the whole city":"Show nearby",()=>{mapZoom=mapZoom>1?1:6;OpenMap();});
        if(game.Waypoint.HasValue)
        {
            var w=game.Waypoint.Value-game.Player.transform.position;w.y=0;Side(1,"pin",Green,"Go: "+(w.magnitude/1000).ToString("0.0")+" km away",Close);Side(2,"close",Gray,"Remove waypoint",()=>{game.Waypoint=null;OpenMap();});
        }
    }
}

// The streets around the hero, north up, drawn from the same lanes the traffic uses.
public sealed class RoadMap : MaskableGraphic
{
    public const float Scale=.22f; // interface units per metre
    public CityGame game;
    protected override void OnPopulateMesh(VertexHelper h)
    {
        h.Clear();if(!game||!game.Player)return;
        var p=game.Player.transform.position;const float reach=84;
        foreach(var l in game.Life.lanes)
        {
            var a=new Vector2(l.a.x-p.x,l.a.z-p.z)*Scale;var b=new Vector2(l.b.x-p.x,l.b.z-p.z)*Scale;
            if(Mathf.Min(a.x,b.x)>reach||Mathf.Max(a.x,b.x)<-reach||Mathf.Min(a.y,b.y)>reach||Mathf.Max(a.y,b.y)<-reach)continue;
            var d=(b-a).normalized;var n=new Vector2(-d.y,d.x)*Mathf.Max(1.2f,l.width*Scale*.5f);int i=h.currentVertCount;if(i>60000)break;
            h.AddVert(a-n,color,Vector2.zero);h.AddVert(a+n,color,Vector2.zero);h.AddVert(b+n,color,Vector2.zero);h.AddVert(b-n,color,Vector2.zero);h.AddTriangle(i,i+1,i+2);h.AddTriangle(i,i+2,i+3);
        }
    }
}
