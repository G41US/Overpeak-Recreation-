using System;
using System.Collections.Generic;
using System.Collections;
using System.IO;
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
    RectTransform screen,safe,play,page,loading,bar; Text loadingText,status,speed,street,toast,incidentText,combatText,wantedText; Image shield,beamMeter; CanvasGroup controls,playOpacity; RoadMap radar; RawImage radarLand; Text radarScale; RectTransform radarRoot,heroArrow,radarDrone,radarPin,radarIncident,radarBearing; float radarMetres=380,radarUnits;
    RectTransform droneMark,pinMark,incidentMark; Text droneText,pinText,incidentDistance; Image droneHealth; RectTransform stickBase,stick; Image reticle,flightLockRing; RawImage stickKnob; Texture2D stickSurface,stickThumb;
    RectTransform stuntPad,stuntHintBox;Image stuntBack;Text stuntTitle,stuntHint;
    readonly RectTransform[] socialPads=new RectTransform[3];readonly Text[] socialLabels=new Text[3];
    static readonly Pad[] SocialPadTypes={Pad.SocialHandshake,Pad.SocialHighFive,Pad.SocialHug};
    readonly Dictionary<Pad,(RectTransform root,Image back,RawImage icon)> pads=new Dictionary<Pad,(RectTransform,Image,RawImage)>();
    readonly Dictionary<string,Texture2D> icons=new Dictionary<string,Texture2D>(); string current=""; float toastUntil,nextText; float mapZoom=8; Vector2 mapCenter; Rect safeArea; RectTransform dot;
    int suitPreview,skillPage,challengePage,photoIndex;bool previewCamera,photoMode,photoCapture;
    float photoYaw=150,photoPitch=10,photoDistance=4.5f;Quaternion photoOriginalRotation;Vector3 photoOriginalPosition;float photoOriginalFov;Texture2D galleryTexture;
    PeakSkylinePortrait skylinePortrait;Texture2D skylineShade;RectTransform skylineSafe,skylineRail;
    static readonly Color MenuInk=new Color(.035f,.055f,.095f,.96f),MenuAccent=new Color(.97f,.075f,.16f,1);
    Vector3 oldViewPosition;Quaternion oldViewRotation;float oldViewFov;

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
        if(!icons.TryGetValue(name,out var texture))icons[name]=texture=Resources.Load<Texture2D>("RecoveredFlight/Controls/"+name);
        if(!texture)throw new InvalidOperationException("Missing original control sprite "+name);
        return texture;
    }
    static RawImage DrawTexture(RectTransform r,Texture texture)
    {
        var image=r.gameObject.AddComponent<RawImage>();image.texture=texture;image.raycastTarget=false;return image;
    }
    // Simple football-style glass control: one translucent circular surface
    // and a clean solid thumb. No concentric trim or baked-in inner ring.
    static Texture2D StickDisc(bool thumb)
    {
        const int size=128;var texture=new Texture2D(size,size,TextureFormat.RGBA32,false)
        {name=thumb?"Peak clean joystick thumb":"Peak single-rim joystick pad",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        var c=new Vector2((size-1)*.5f,(size-1)*.5f);var pixels=new Color32[size*size];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++)
        {
            float d=(new Vector2(x,y)-c).magnitude;
            float coverage=Mathf.Clamp01(62.5f-d);
            if(thumb)pixels[y*size+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(coverage*216));
            else
            {
                // Tone only the outer 1.5 pixels; all interior pixels are identical.
                float rim=Mathf.SmoothStep(0,1,Mathf.InverseLerp(59.8f,61.3f,d));
                var shade=Color32.Lerp(new Color32(20,27,37,36),new Color32(245,249,255,77),rim);
                shade.a=(byte)Mathf.RoundToInt(shade.a*coverage);pixels[y*size+x]=shade;
            }
        }
        texture.SetPixels32(pixels);
#if PEAK_AUTOTEST
        texture.Apply(false,false);
#else
        texture.Apply(false,true);
#endif
        return texture;
    }
#if PEAK_AUTOTEST
    public bool TestCleanJoystickArt(bool locked,bool dwelling)
    {
        if(!stickSurface||!stickThumb||stickBase.GetComponent<RawImage>().texture!=stickSurface||
            stickKnob.texture!=stickThumb||flightLockRing.enabled!=dwelling)return false;
        // Check actual texture radial samples, not a name or a screenshot mock.
        var px=stickSurface.GetPixels32();var knob=stickThumb.GetPixels32();
        Color32 fill=px[64*128+64];if(fill.a<20||fill.a>55||px[0].a!=0||knob[0].a!=0)return false;
        for(int x=64;x<=120;x++)if(px[64*128+x].a!=fill.a||knob[64*128+x].a!=knob[64*128+64].a)return false;
        if(px[64*128+125].a<=fill.a||knob[64*128+64].a<190)return false;
        return locked?stickKnob.color.r>.95f&&stickKnob.color.b<.55f:stickKnob.color.b>.95f;
    }
#endif
    public void Begin(CityGame g)
    {
        game=g;medium=Resources.Load<Font>("UI/Medium");bold=Resources.Load<Font>("UI/Bold");round=Shape(64,22);disc=Shape(128,64);updates=gameObject.AddComponent<UpdateCheck>();updates.Changed+=()=>{if(current=="updates")OpenUpdates();};
        new GameObject("Touch events",typeof(EventSystem),typeof(StandaloneInputModule)).transform.SetParent(transform);
        // Touch pads use real pixels, because PeakPlayer reads the fingers in pixels.
        var pixels=new GameObject("Controls",typeof(Canvas),typeof(CanvasGroup)).GetComponent<Canvas>();pixels.transform.SetParent(transform);pixels.renderMode=RenderMode.ScreenSpaceOverlay;pixels.sortingOrder=1;controls=pixels.GetComponent<CanvasGroup>();controls.blocksRaycasts=false;controls.alpha=0;
        RectTransform Spot(string n){var r=Box(n,pixels.transform,Vector2.zero,Vector2.one*.5f,Vector2.zero,Vector2.one);return r;}
        stickBase=Spot("Stick area");stickSurface=StickDisc(false);DrawTexture(stickBase,stickSurface);
        flightLockRing=Paint(Spot("Flight lock hold progress"),Orange,disc);
        flightLockRing.type=Image.Type.Filled;flightLockRing.fillMethod=Image.FillMethod.Radial360;flightLockRing.fillOrigin=(int)Image.Origin360.Top;flightLockRing.fillClockwise=true;flightLockRing.fillAmount=0;flightLockRing.enabled=false;
        stick=Spot("Stick");stickThumb=StickDisc(true);stickKnob=DrawTexture(stick,stickThumb);
        foreach(var p in new[]{Pad.Fly,Pad.Boost,Pad.Punch,Pad.Beam,Pad.Pulse}){var r=Spot(p.ToString());var back=Paint(r,Color.clear,disc);var icon=DrawTexture(Box("Original icon",r,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*10),OriginalControl("Button_Attack"));pads[p]=(r,back,icon);}
        // Original clean text art only; leave all inherited control textures
        // and the separately draggable joystick latch in their existing places.
        stuntPad=Spot("Air trick");stuntBack=Paint(stuntPad,Glass,disc);
        stuntTitle=Write(stuntPad,"AIR\nTRICK",16,Color.white,TextAnchor.MiddleCenter,true);
        stuntHintBox=Box("Air trick gesture guide",stuntPad,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*10);
        stuntHint=Write(stuntHintBox,"L/R roll   Up climb\nDown dive   Hold brake",10,Color.white,TextAnchor.MiddleCenter);
        stuntPad.gameObject.SetActive(false);
        for(int i=0;i<socialPads.Length;i++){
            socialPads[i]=Spot("Social "+SocialPadTypes[i]);Paint(socialPads[i],Glass,round);
            socialLabels[i]=Write(socialPads[i],i==0?"Handshake":i==1?"High five":"Hug",14,Color.white,TextAnchor.MiddleCenter,true);
            socialPads[i].gameObject.SetActive(false);
        }
        var canvas=new GameObject("Screen",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster)).GetComponent<Canvas>();canvas.transform.SetParent(transform);canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=2;
        var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,720);scaler.matchWidthOrHeight=1;
        screen=(RectTransform)canvas.transform;
        safe=Fill("Safe area",screen);play=Fill("Playing",safe);playOpacity=play.gameObject.AddComponent<CanvasGroup>();BuildStatus();play.gameObject.SetActive(false);
        loading=Fill("Loading",screen);Paint(loading,new Color(.05f,.07f,.11f));
        Write(Box("Title",loading,new Vector2(.5f,.58f),Vector2.one*.5f,Vector2.zero,new Vector2(900,110)),"PEAK",84,Color.white,TextAnchor.MiddleCenter,true);
        loadingText=Write(Box("Progress",loading,new Vector2(.5f,.40f),Vector2.one*.5f,Vector2.zero,new Vector2(900,90)),"",24,Dim,TextAnchor.MiddleCenter);
        var track=Box("Track",loading,new Vector2(.5f,.32f),Vector2.one*.5f,Vector2.zero,new Vector2(360,8));Paint(track,new Color(1,1,1,.15f));bar=Box("Bar",track,new Vector2(0,.5f),new Vector2(0,.5f),Vector2.zero,new Vector2(0,8));Paint(bar,Color.white);
    }
    public void Loading(string text,float done){loadingText.text=text;bar.sizeDelta=new Vector2(360*Mathf.Clamp01(done),8);}
    public void Play()
    {
        Destroy(loading.gameObject);play.gameObject.SetActive(true);controls.alpha=1;radar.game=game;radarLand.texture=Resources.Load<Texture2D>("NYC/map");if(radarLand.texture)radarLand.texture.wrapMode=TextureWrapMode.Clamp;game.Patrol.Said+=Say;if(game.Missions)game.Missions.Said+=Say;StartCoroutine(updates.Check());
    }
    public void Say(string text){toast.text=text;toastUntil=Time.unscaledTime+4;}

    void BuildStatus()
    {
        // top left: minimap with the street below it
        var rim=Box("Map frame",play,new Vector2(0,1),new Vector2(0,1),new Vector2(16,-14),new Vector2(180,180));Paint(rim,new Color(.63f,.74f,.86f,.84f),disc);
        radarRoot=Box("Minimap",rim,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,new Vector2(172,172));Paint(radarRoot,new Color(.038f,.08f,.15f,1),disc,true);radarRoot.gameObject.AddComponent<Mask>();Tap(radarRoot,OpenMap);
        radarLand=Fill("NYC land, parks and water",radarRoot).gameObject.AddComponent<RawImage>();radarLand.raycastTarget=false;radarLand.color=Color.white;
        radar=Fill("Live roads",radarRoot).gameObject.AddComponent<RoadMap>();radar.color=new Color(.58f,.68f,.80f);radar.raycastTarget=false;
        radarBearing=Box("Waypoint direction (straight line)",radarRoot,Vector2.one*.5f,new Vector2(.5f,0),Vector2.zero,new Vector2(2,10));Paint(radarBearing,new Color(.35f,1,.60f,.70f),round);
        radarPin=Box("Waypoint",radarRoot,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*16);Paint(radarPin,Green,disc);Icon(radarPin,"pin",12,Color.white);
        radarDrone=Box("Active challenge",radarRoot,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*12);Paint(radarDrone,Red,disc);
        radarIncident=Box("Incident",radarRoot,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*14);Paint(radarIncident,Orange,disc);
        heroArrow=Box("Hero heading",radarRoot,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*26);var arrow=heroArrow.gameObject.AddComponent<PeakMapArrow>();arrow.color=Color.white;arrow.raycastTarget=false;
        var north=Write(Box("North",radarRoot,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-3),new Vector2(28,20)),"N",16,Color.white,TextAnchor.MiddleCenter,true);Shade(north);
        radarScale=Write(Box("Map scale",radarRoot,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,4),new Vector2(88,18)),"",12,Color.white,TextAnchor.MiddleCenter,true);Shade(radarScale);
        var sign=Box("Street",play,new Vector2(0,1),new Vector2(0,1),new Vector2(16,-200),new Vector2(180,30));Paint(sign,new Color(.03f,.42f,.24f,.95f),round);street=Write(sign,"",17,Color.white,TextAnchor.MiddleCenter,true);street.resizeTextForBestFit=true;street.resizeTextMinSize=11;street.resizeTextMaxSize=17;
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
        var combat=Box("Combat feedback",play,Vector2.one,Vector2.one,new Vector2(-20,-90),new Vector2(190,55));Paint(combat,Glass,round);
        combatText=Write(combat,"",16,Color.white,TextAnchor.UpperCenter,true);combatText.rectTransform.offsetMax=new Vector2(0,-5);
        var beamTrack=Box("Beam charge",combat,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,10),new Vector2(166,5));Paint(beamTrack,RowTint,disc);
        beamMeter=Paint(Box("Beam energy",beamTrack,new Vector2(0,.5f),new Vector2(0,.5f),Vector2.zero,new Vector2(166,5)),Orange);
        wantedText=Write(Box("City alerts",play,Vector2.one,Vector2.one,new Vector2(-20,-155),new Vector2(200,42)),"",17,Orange,TextAnchor.MiddleCenter,true);Shade(wantedText);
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
        if(area!=safeArea&&Screen.width>0){safeArea=area;safe.anchorMin=new Vector2(area.xMin/Screen.width,area.yMin/Screen.height);safe.anchorMax=new Vector2(area.xMax/Screen.width,area.yMax/Screen.height);if(current=="pause")LayoutSkyline();}
        if(!game.Ready)return;
        if(Input.GetKeyDown(KeyCode.Escape)){if(page)Close();else OpenPause();}
        bool playing=!page;if(reticle.gameObject.activeSelf!=playing){reticle.gameObject.SetActive(playing);controls.alpha=playing?1:0;play.gameObject.SetActive(playing);}
        if(!playing){droneMark.gameObject.SetActive(false);pinMark.gameObject.SetActive(false);incidentMark.gameObject.SetActive(false);return;}
        controls.alpha=PeakOptions.ControlOpacity;playOpacity.alpha=PeakOptions.HudOpacity;radarRoot.parent.localScale=Vector3.one*PeakOptions.MinimapScale;((RectTransform)street.transform.parent).anchoredPosition=new Vector2(16,-20-180*PeakOptions.MinimapScale);
        var p=game.Player;reticle.color=Time.time<p.HitFlash?Orange:new Color(1,1,1,.8f);DrawControls(p);
        var drone=game.Patrol.BossActive?game.Patrol.Drone:null;Mark(droneMark,droneText,drone?drone.transform.position:(Vector3?)null);if(drone)droneHealth.rectTransform.sizeDelta=new Vector2(84*Mathf.Clamp01(game.Patrol.DroneHealth),5);
        Mark(pinMark,pinText,game.Waypoint.HasValue?game.Waypoint.Value+Vector3.up*12:(Vector3?)null);
        heroArrow.localRotation=Quaternion.Euler(0,0,-p.Yaw);
        radarMetres=Mathf.MoveTowards(radarMetres,PeakMapProjection.MetresAcross(p.transform.position.y,p.Speed),Time.unscaledDeltaTime*1000);
        var viewArea=game.MapArea;var uv=PeakMapProjection.ToUV(viewArea,p.transform.position);
        var view=PeakMapProjection.View(uv,radarMetres/viewArea.width,false);radarLand.uvRect=view;
        radarUnits=172/radarMetres;
        // Keep cached local road mesh geographically aligned between its 5 Hz rebuilds.
        if(radar.UnitsPerMetre>0){var offset=radar.WorldCentre-p.transform.position;radar.rectTransform.anchoredPosition=new Vector2(offset.x,offset.z)*radarUnits;float ratio=radarUnits/radar.UnitsPerMetre;radar.rectTransform.localScale=new Vector3(ratio,ratio,1);}
        radarBearing.gameObject.SetActive(game.Waypoint.HasValue);
        if(game.Waypoint.HasValue){var delta=game.Waypoint.Value-p.transform.position;var bearing=new Vector2(delta.x,delta.z)*radarUnits;radarBearing.localRotation=Quaternion.Euler(0,0,-Mathf.Atan2(bearing.x,bearing.y)*Mathf.Rad2Deg);radarBearing.sizeDelta=new Vector2(2,Mathf.Min(70,bearing.magnitude));}
        Radar(radarDrone,drone?drone.transform.position:(Vector3?)null);Radar(radarPin,game.Waypoint);
        var mission=game.Missions;var challenge=game.Challenges;Vector3? objective=challenge&&challenge.Active?challenge.NextCheckpoint:mission?mission.Marker:null;Mark(incidentMark,incidentDistance,objective);Radar(radarIncident,objective);
        incidentText.text=game.Extras&&game.Extras.TutorialActive?game.Extras.TutorialText:challenge&&challenge.Active?"Flight challenge "+(challenge.CurrentCheckpoint+1)+" / "+challenge.CheckpointCount+"   •  "+Mathf.CeilToInt(challenge.TimeRemaining)+"s":mission&&mission.Active?mission.Instruction:(p.Holding?"Lift again to release":"");
        toast.color=new Color(1,1,1,Mathf.Clamp01((toastUntil-Time.unscaledTime)*2));
        if(Time.unscaledTime<nextText)return;nextText=Time.unscaledTime+.2f;
        var patrol=game.Patrol;
        status.text=patrol.BossActive?patrol.BossName+"  •  Phase "+patrol.BossPhase+"   "+Mathf.RoundToInt(patrol.BossHealth*100)+"%":"Free roam   •   Rep "+patrol.Reputation;
        combatText.text=patrol.BossActive&&patrol.IncomingAttack?"INCOMING ATTACK":p.BeamCooling?"VISION COOLING":p.ChargeProgress>.01f?"CHARGING "+Mathf.RoundToInt(p.ChargeProgress*100)+"%":p.ComboCount>0?"COMBO x"+p.ComboCount:PeakPowerLoadout.BeamName.ToUpperInvariant();
        beamMeter.rectTransform.sizeDelta=new Vector2(166*Mathf.Clamp01(p.BeamEnergy),5);beamMeter.color=p.BeamCooling?Red:Orange;
        PeakProgression.SyncReputation(patrol.Reputation);
        wantedText.text=game.Life.Transport?game.Life.Transport.Status:"";
        shield.rectTransform.parent.gameObject.SetActive(patrol.BossActive);shield.rectTransform.sizeDelta=new Vector2(390*Mathf.Clamp01(patrol.Shield/(float)Mathf.Max(1,patrol.MaxShield)),7);shield.color=Time.time<patrol.Flash+.2f?Red:patrol.Shield>35?Green:Orange;
        speed.text=Mathf.RoundToInt(p.Speed*3.6f)+" km/h    "+Mathf.RoundToInt(p.transform.position.y)+" m";
        string name=p.transform.position.y<160?game.City.StreetName(p.transform.position):"";street.text=name;street.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(name));
        dot.gameObject.SetActive(updates.Available!=null);radarScale.text=Mathf.RoundToInt(radarMetres)+" m";
        radar.WorldCentre=p.transform.position;radar.UnitsPerMetre=radarUnits;radar.rectTransform.anchoredPosition=Vector2.zero;radar.rectTransform.localScale=Vector3.one;radar.SetVerticesDirty();
    }
    void DrawControls(PeakPlayer p)
    {
        float u=p.Unit/60;if(u<=0)return;
        Vector2 Px(Rect r)=>new Vector2(r.center.x,Screen.height-r.center.y);
        var c=Px(p.PadRect(Pad.Walk));stickBase.anchoredPosition=c;stickBase.sizeDelta=Vector2.one*PeakPlayer.JoystickBaseSize*u;
        stick.anchoredPosition=c+p.StickVisual*p.JoystickRadius;stick.sizeDelta=Vector2.one*PeakPlayer.JoystickKnobSize*u;
        float lockProgress=p.FlightLockProgress;flightLockRing.enabled=p.Flying&&!p.Locked&&lockProgress>.001f;
        flightLockRing.fillAmount=lockProgress;flightLockRing.rectTransform.anchoredPosition=stick.anchoredPosition;flightLockRing.rectTransform.sizeDelta=Vector2.one*(PeakPlayer.JoystickKnobSize+10)*u;
        flightLockRing.color=p.Locked?new Color(1,.74f,.20f,1):new Color(.99f,.67f,.22f,.88f);
        stickKnob.color=p.Locked?new Color(1,.73f,.25f,1):Color.white;
        if(flightLockRing.enabled)flightLockRing.rectTransform.SetAsLastSibling();
        if(stick.GetSiblingIndex()!=stick.parent.childCount-1)stick.SetAsLastSibling();
        var stunt=p.PadRect(Pad.Stunt);
        bool showStunt=p.Flying&&p.FlightEngaged&&stunt.width>1;
        if(stuntPad.gameObject.activeSelf!=showStunt)stuntPad.gameObject.SetActive(showStunt);
        if(showStunt)
        {
            stuntPad.anchoredPosition=Px(stunt);stuntPad.sizeDelta=new Vector2(stunt.width,stunt.height);
            stuntBack.color=p.AerialPadHeld?new Color(.17f,.30f,.47f,.78f):new Color(.06f,.09f,.14f,.50f);
            string label=p.AerialLabel;stuntTitle.text=label=="AIR TRICK"?"AIR\nTRICK":label;
            stuntTitle.fontSize=Mathf.Max(9,Mathf.RoundToInt((label=="AIR TRICK"?14:12)*u));
            stuntHintBox.anchoredPosition=new Vector2(-12,-46)*u;stuntHintBox.sizeDelta=new Vector2(114,27)*u;
            stuntHint.fontSize=Mathf.Max(7,Mathf.RoundToInt(9*u));
        }
        for(int i=0;i<socialPads.Length;i++){
            var r=p.PadRect(SocialPadTypes[i]);bool on=r.width>1;
            if(socialPads[i].gameObject.activeSelf!=on)socialPads[i].gameObject.SetActive(on);
            if(on){socialPads[i].anchoredPosition=Px(r);socialPads[i].sizeDelta=new Vector2(r.width,r.height);socialLabels[i].fontSize=Mathf.RoundToInt(Mathf.Clamp(r.width*.18f,9,16*u));}
        }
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
                    bool boostMode=p.Flying&&p.FlightEngaged&&p.ChargeProgress<=.01f;
                    name=boostMode?"Button_Boost":"Button_Attack";
                    size=boostMode?new Vector2(140,132):new Vector2(121.42f,114.2f);
                    offset=boostMode?new Vector2(-17.3f,15.2f):new Vector2(-12.2f,12.76f);break;
                case Pad.Beam:name="Button_Laser";size=new Vector2(79,79);offset=new Vector2(9.4f,1.1f);break;
                default:name="Button_Force";size=new Vector2(80,80);offset=new Vector2(-.6f,11.5f);break;
            }
            icon.texture=OriginalControl(name);icon.rectTransform.sizeDelta=size*u;icon.rectTransform.anchoredPosition=offset*u;
            bool down=p.Pressed(pair.Key);back.color=new Color(.05f,.07f,.1f,down?.45f:.26f);
            icon.color=down?new Color(1,1,.85f,1):new Color(1,1,1,pair.Key==Pad.Boost?.75f:1);
        }
    }
    // Keeps a mark on the target, or on the edge of the screen when it is out of view.
    readonly Dictionary<Text,int> marked=new Dictionary<Text,int>();
    void Mark(RectTransform mark,Text text,Vector3? target)
    {
        if(mark.gameObject.activeSelf!=target.HasValue)mark.gameObject.SetActive(target.HasValue);if(!target.HasValue)return;
        var v=game.Player.View.WorldToViewportPoint(target.Value);if(v.z<0){v.x=1-v.x;v.y=.18f;v.x=v.x<.5f?0:1;}
        var size=screen.rect.size;mark.anchoredPosition=new Vector2(Mathf.Clamp(v.x*size.x,size.x*.25f,size.x*.80f),Mathf.Clamp(v.y*size.y+34,size.y*.16f,size.y*.74f));
        float m=Vector3.Distance(target.Value,game.Player.transform.position);int shown=m>=1000?100000+Mathf.RoundToInt(m/100):Mathf.RoundToInt(m);if(marked.TryGetValue(text,out int was)&&was==shown)return;marked[text]=shown;text.text=m>=1000?(m/1000).ToString("0.0")+" km":shown+" m";
    }
    void Radar(RectTransform mark,Vector3? target)
    {
        if(mark.gameObject.activeSelf!=target.HasValue)mark.gameObject.SetActive(target.HasValue);if(!target.HasValue)return;
        var d=target.Value-game.Player.transform.position;mark.anchoredPosition=Vector2.ClampMagnitude(new Vector2(d.x,d.z)*radarUnits,72);
    }

    // ---- menu pages
    RectTransform Page(string id,string title,float width,float height)
    {
        if((current=="wardrobe"||current=="paint")&&id!="wardrobe"&&id!="paint")EndWardrobePreview();if(current=="photo"&&id!="photo")EndPhoto();if(current=="gallery"&&id!="gallery")DisposeGallery();if(page)Destroy(page.gameObject);current=id;Time.timeScale=0;game.Player.ReleaseInput();
        page=Fill("Menu",screen);Paint(page,new Color(.02f,.03f,.05f,.85f),null,true);
        var card=Box("Card",page,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,new Vector2(width,height));
        float fit=Mathf.Min(1,Mathf.Min((safe.rect.width-20)/width,(safe.rect.height-20)/height));if(fit>0)card.localScale=Vector3.one*fit;
        card.anchoredPosition=new Vector2((safe.anchorMin.x+safe.anchorMax.x-1)*screen.rect.width*.5f,(safe.anchorMin.y+safe.anchorMax.y-1)*screen.rect.height*.5f);Paint(card,MenuInk,round,true);
        Paint(Box("Header accent",card,new Vector2(0,1),new Vector2(0,1),new Vector2(18,-24),new Vector2(3,32)),MenuAccent);
        Write(Box("Title",card,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-16),new Vector2(width-140,44)),title,26,Color.white,TextAnchor.MiddleCenter,true);
        var close=Box("Close",card,Vector2.one,Vector2.one,new Vector2(-14,-14),new Vector2(48,48));Paint(close,RowTint,disc,true);Icon(close,"close",22,Dim);Tap(close,id=="pause"?(Action)Close:OpenPause);
        return card;
    }
    public void Close(){if(current=="wardrobe"||current=="paint")EndWardrobePreview();if(current=="photo")EndPhoto();if(current=="gallery")DisposeGallery();if(page)Destroy(page.gameObject);page=null;current="";Time.timeScale=1;}
    void OnDestroy(){skylinePortrait?.Dispose();if(skylineShade)Destroy(skylineShade);if(stickSurface)Destroy(stickSurface);if(stickThumb)Destroy(stickThumb);DisposeGallery();}
    RectTransform Row(RectTransform card,int index,string icon,Color tint,string title,string value,Action tap)
    {
        var r=Box(title,card,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-76-index*70),new Vector2(card.sizeDelta.x-40,62));Paint(r,RowTint,round,true);
        var tile=Box("Icon",r,new Vector2(0,.5f),new Vector2(0,.5f),new Vector2(13,0),new Vector2(38,38));Paint(tile,tint,round).pixelsPerUnitMultiplier=2.2f;Icon(tile,icon,24,Color.white);
        var t=Write(r,title,21,Color.white,TextAnchor.MiddleLeft);t.rectTransform.offsetMin=new Vector2(66,0);t.rectTransform.offsetMax=new Vector2(value!=null?-Mathf.Min(220,card.sizeDelta.x*.37f):tap!=null?-45:-8,0);t.resizeTextForBestFit=true;t.resizeTextMinSize=15;t.resizeTextMaxSize=21;
        if(value!=null){var v=Write(r,value,19,Dim,TextAnchor.MiddleRight);v.rectTransform.offsetMax=new Vector2(tap!=null?-44:-18,0);v.rectTransform.offsetMin=new Vector2(card.sizeDelta.x*.55f,0);v.resizeTextForBestFit=true;v.resizeTextMinSize=13;v.resizeTextMaxSize=19;}
        if(tap!=null){var n=Icon(r,"next",18,new Color(1,1,1,.35f)).rectTransform;n.anchorMin=n.anchorMax=new Vector2(1,.5f);n.anchoredPosition=new Vector2(-22,0);Tap(r,tap);}
        return r;
    }
    // Full-screen Skyline concept. Art contains no controls; all labels and
    // selection states are real Unity UI, driven by the existing menu actions.
    Texture2D SkylineShade()
    {
        if(skylineShade)return skylineShade;
        const int w=128,h=64;skylineShade=new Texture2D(w,h,TextureFormat.RGBA32,false){name="Skyline cinematic scrim",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        var pixels=new Color[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            float u=x/(w-1f),v=y/(h-1f);
            float left=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,.65f,u));
            float bottom=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.20f,v));
            float top=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.87f,1,v))*.18f;
            float alpha=1-(1-left*.98f)*(1-bottom*.66f)*(1-top);
            pixels[y*w+x]=new Color(.012f,.024f,.052f,alpha);
        }
        skylineShade.SetPixels(pixels);skylineShade.Apply(false,true);return skylineShade;
    }
    void LayoutSkyline()
    {
        if(!skylineSafe||!skylineRail)return;
        skylineSafe.anchorMin=safe.anchorMin;skylineSafe.anchorMax=safe.anchorMax;
        float scale=Mathf.Min(1,Mathf.Min(safe.rect.width/1000f,safe.rect.height/700f));if(scale<=0)scale=1;
        skylineRail.localScale=Vector3.one*scale;skylineRail.anchoredPosition=new Vector2(48*scale,0);
    }
    public bool SkylinePauseVisible=>current=="pause"&&page;
    public bool SkylinePortraitAvailable=>skylinePortrait!=null&&skylinePortrait.Ready;
#if PEAK_AUTOTEST
    public bool TestSkylinePortraitPixels()=>skylinePortrait!=null&&skylinePortrait.TestPixels();
#endif
    public void OpenPause()
    {
        if(!game||!game.Ready)return;
        if(current=="wardrobe"||current=="paint")EndWardrobePreview();if(current=="photo")EndPhoto();if(current=="gallery")DisposeGallery();if(page)Destroy(page.gameObject);current="pause";Time.timeScale=0;game.Player.ReleaseInput();
        page=Fill("Skyline Pause",screen);Paint(page,new Color(.025f,.04f,.075f,.76f),null,true);
        var art=Resources.Load<Texture2D>("UI/SkylineBackdrop");
        if(art)
        {
            var background=DrawTexture(Fill("Twilight New York",page),art);
            // Fill without distorting buildings, including ultrawide phones.
            var fit=background.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.EnvelopeParent;fit.aspectRatio=art.width/(float)art.height;
        }
        if(skylinePortrait==null)skylinePortrait=new PeakSkylinePortrait();
        var portrait=skylinePortrait.Capture(game.Player);
        if(portrait)
        {
            var frame=Fill("Hero portrait frame",page);frame.anchorMin=new Vector2(.62f,.19f);frame.anchorMax=new Vector2(1.06f,.97f);frame.offsetMin=frame.offsetMax=Vector2.zero;
            var hero=DrawTexture(Fill("Recovered hero portrait",frame),portrait);
            var fit=hero.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=portrait.width/(float)portrait.height;
        }
        DrawTexture(Fill("Cinematic navy gradient",page),SkylineShade());
        var menuSafe=skylineSafe=Fill("Skyline safe area",page);
        var rail=skylineRail=Box("Menu navigation rail",menuSafe,new Vector2(0,.5f),new Vector2(0,.5f),Vector2.zero,new Vector2(464,670));LayoutSkyline();
        var title=Write(Box("PEAK wordmark",rail,new Vector2(0,1),new Vector2(0,1),new Vector2(12,-12),new Vector2(440,128)),"PEAK",100,Color.white,TextAnchor.MiddleLeft,true);
        title.fontStyle=FontStyle.Normal;title.horizontalOverflow=HorizontalWrapMode.Overflow;title.verticalOverflow=VerticalWrapMode.Overflow;
        Paint(Box("Crimson wordmark rule",rail,new Vector2(0,1),new Vector2(0,1),new Vector2(14,-137),new Vector2(224,3)),MenuAccent);
        Write(Box("Paused subtitle",rail,new Vector2(0,1),new Vector2(0,1),new Vector2(14,-149),new Vector2(400,34)),"P A U S E D",23,new Color(.94f,.96f,1),TextAnchor.MiddleLeft,true);
        RectTransform Option(int index,string label,Action action,bool selected=false)
        {
            var item=Box(label,rail,new Vector2(0,1),new Vector2(0,1),new Vector2(0,-205-index*52),new Vector2(440,49));
            var bg=Paint(item,selected?new Color(.10f,.22f,.42f,.87f):new Color(.05f,.09f,.16f,.02f),null,true);
            var accent=Paint(Box("Selection",item,new Vector2(0,.5f),new Vector2(0,.5f),Vector2.zero,new Vector2(4,49)),selected?MenuAccent:Color.clear);
            var caption=Write(item,label,26,new Color(.96f,.96f,.99f),TextAnchor.MiddleLeft,true);caption.rectTransform.offsetMin=new Vector2(22,0);caption.horizontalOverflow=HorizontalWrapMode.Overflow;
            var button=item.gameObject.AddComponent<Button>();button.targetGraphic=bg;var colours=button.colors;colours.normalColor=Color.white;colours.highlightedColor=new Color(1.35f,1.35f,1.35f,1);colours.pressedColor=new Color(.78f,.86f,1,1);colours.selectedColor=new Color(1.2f,1.2f,1.2f,1);button.colors=colours;button.onClick.AddListener(()=>action());
            var hover=item.gameObject.AddComponent<PeakSkylineSelection>();hover.Initialize(bg,accent,selected);
            return item;
        }
        Option(0,"RESUME GAME",Close,true);
        Option(1,"WORLD MAP",OpenMap);
        Option(2,"HERO & SKILLS",OpenHero);
        Option(3,game.Patrol.BossActive?"CANCEL BOSS CHALLENGE":"BOSS CHALLENGE",()=>{Close();if(game.Patrol.BossActive)game.Patrol.CancelBossEncounter();else if(!game.Patrol.StartBossEncounter())Say("Challenge unavailable");});
        Option(4,"SETTINGS",OpenSettings);
        Option(5,updates.Available!=null?"CHECK FOR UPDATES  •":"CHECK FOR UPDATES",()=>{OpenUpdates();StartCoroutine(updates.Check());});
        var home=Box("Back to Times Square",rail,new Vector2(0,1),new Vector2(0,1),new Vector2(14,-533),new Vector2(360,42));Paint(home,new Color(.06f,.11f,.19f,.68f),null,true);var back=Write(home,"↳  BACK TO TIMES SQUARE",16,new Color(.74f,.80f,.91f),TextAnchor.MiddleLeft,true);back.rectTransform.offsetMin=new Vector2(8,0);Tap(home,()=>{Close();game.Travel(game.Player.spawn);});
        Paint(Box("Footer divider",rail,new Vector2(0,0),new Vector2(0,0),new Vector2(2,44),new Vector2(455,1)),new Color(.72f,.80f,.92f,.47f));
        Write(Box("Mode and city",rail,new Vector2(0,0),new Vector2(0,0),new Vector2(14,9),new Vector2(450,30)),game.Patrol.BossActive?"C H A L L E N G E  /  N E W  Y O R K":"F R E E  R O A M  /  N E W  Y O R K",15,Color.white,TextAnchor.MiddleLeft,true);
        Write(Box("Version",menuSafe,new Vector2(1,0),new Vector2(1,0),new Vector2(-32,14),new Vector2(150,28)),Application.version,20,Color.white,TextAnchor.MiddleRight,true);
    }
    public void OpenSettings()
    {
        var c=Page("settings","Settings",700,690);
        string[] qualityNames={"Low","Medium","High","Ultra / Cinematic"};
        Row(c,0,"quality",Blue,"Graphics ceiling",qualityNames[game.Quality],()=>{game.SetQuality((game.Quality+1)%4);OpenSettings();});
        Row(c,1,"adaptive",Green,"Adaptive performance",game.Performance&&game.Performance.Adaptive?"On":"Off",()=>{if(game.Performance)game.Performance.SetAdaptive(!game.Performance.Adaptive);OpenSettings();});
        bool night=game.Look.Night;Row(c,2,night?"night":"day",night?Purple:Orange,"Time of day",game.Look.TimeLabel,()=>{game.Look.CycleTimeMode();OpenSettings();});
        Row(c,3,"weather",Blue,"Weather",game.Look.WeatherLabel,()=>{game.Look.CycleWeather();OpenSettings();});
        float look=game.Player.lookSpeed;Row(c,4,"look",Green,"Camera speed",look<.9f?"Slow":look>1.1f?"Fast":"Normal",()=>{game.Player.lookSpeed=look<.9f?1:look>1.1f?.65f:1.45f;PlayerPrefs.SetFloat("peak.look",game.Player.lookSpeed);OpenSettings();});
        var fx=game.Player.GetComponent<FlightEffects>();Row(c,5,"shake",Orange,"Camera shake",fx&&fx.MotionEffectsStrength>.01f?"On":"Off",()=>{if(fx){fx.MotionEffectsStrength=fx.MotionEffectsStrength>.01f?0:1;PlayerPrefs.SetFloat("peak.cameraShake",fx.MotionEffectsStrength);}OpenSettings();});
        Row(c,6,"look",Blue,"Camera distance",game.Player.CameraDistanceLabel,()=>{game.Player.SetCameraDistancePreset((game.Player.CameraDistancePreset+1)%3);OpenSettings();});
        Row(c,7,"settings",Red,"Advanced settings",null,OpenAdvancedSettings);
        if(game.Performance)Write(Box("Performance",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,7),new Vector2(660,24)),game.Performance.Status,15,Dim,TextAnchor.MiddleCenter);
    }
    public void OpenHero()
    {
        var c=Page("hero","Hero and free roam",700,590);
        int pts=PeakProgression.AvailablePoints(game.Patrol.Reputation);
        Write(Box("Points",c,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-59),new Vector2(600,26)),pts+" earned points available",19,Orange,TextAnchor.MiddleCenter,true);
        Row(c,0,"suit",Purple,"Wardrobe","Suits and capes",()=>{suitPreview=PeakProgression.EquippedSuit;OpenWardrobe();}).anchoredPosition-=new Vector2(0,25);
        Row(c,1,"skills",Blue,"Skills","Upgrade powers",()=>{skillPage=0;OpenSkills();}).anchoredPosition-=new Vector2(0,25);
        Row(c,2,"hero",Red,"Power loadout",PeakPowerLoadout.BeamName,OpenPowerLoadout).anchoredPosition-=new Vector2(0,25);
        Row(c,3,"suit",Orange,"Paint studio",null,OpenPaintStudio).anchoredPosition-=new Vector2(0,25);
        Row(c,4,"turbo",Blue,"Flight challenges",game.Challenges&&game.Challenges.Active?"Active":"35 courses",()=>{challengePage=0;OpenChallenges();}).anchoredPosition-=new Vector2(0,25);
        Row(c,5,"map",Green,"Free roam tools","Photo, tutorial, daily",OpenExtras).anchoredPosition-=new Vector2(0,25);
        Write(Box("Earn",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,13),new Vector2(630,28)),"Earn points through incidents and optional challenges.",16,Dim,TextAnchor.MiddleCenter);
    }
    void OpenPowerLoadout()
    {
        var c=Page("powers","Equipped powers",700,410);
        Row(c,0,"hero",Red,"Eye beam",PeakPowerLoadout.BeamName,()=>{PeakPowerLoadout.SetBeam(((int)PeakPowerLoadout.SelectedBeam+1)%2);OpenPowerLoadout();});
        Row(c,1,"turbo",Blue,"Signature power",PeakPowerLoadout.SignatureName,()=>{PeakPowerLoadout.SetSignature(((int)PeakPowerLoadout.SelectedSignature+1)%3);OpenPowerLoadout();});
        Write(Box("Beam details",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,104),new Vector2(625,75)),"Heat vision damages and scorches. Ice vision freezes vehicles and pedestrians temporarily, with ice contact effects.",19,Color.white,TextAnchor.MiddleCenter);
        Write(Box("Signature details",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,20),new Vector2(625,75)),"The force button uses your selected signature. Lift & throw carries objects; force wave pushes ahead; ground slam sends a close-range shockwave on nearby surfaces.",17,Dim,TextAnchor.MiddleCenter);
    }
    void OpenAdvancedSettings()
    {
        var c=Page("advanced","Advanced settings",720,690);
        Row(c,0,"look",Blue,"Control size",PeakOptions.ControlSizeName,()=>{PeakOptions.CycleControlSize();OpenAdvancedSettings();});
        Row(c,1,"quality",Blue,"Control opacity",Mathf.RoundToInt(PeakOptions.ControlOpacity*100)+"%",()=>{PeakOptions.CycleControlOpacity();OpenAdvancedSettings();});
        Row(c,2,"quality",Blue,"HUD opacity",Mathf.RoundToInt(PeakOptions.HudOpacity*100)+"%",()=>{PeakOptions.CycleHudOpacity();OpenAdvancedSettings();});
        Row(c,3,"map",Green,"Minimap size",PeakOptions.MinimapSizeName,()=>{PeakOptions.CycleMinimapSize();OpenAdvancedSettings();});
        Row(c,4,"look",Blue,"Field of view",PeakOptions.FovName,()=>{PeakOptions.CycleFov();OpenAdvancedSettings();});
        Row(c,5,"look",Green,"Invert camera up/down",PeakOptions.InvertLookY?"On":"Off",()=>{PeakOptions.ToggleInvertLook();OpenAdvancedSettings();});
        Row(c,6,"adaptive",Orange,"Frame rate cap",PeakOptions.Limit30?"30 FPS":"Adaptive 30/60",()=>{PeakOptions.ToggleFrameRate();game.Performance?.RefreshFrameCap();OpenAdvancedSettings();});
        Row(c,7,"settings",Gray,"Sound effects volume",Mathf.RoundToInt(PeakFoley.Volume*100)+"%",()=>{float v=PeakFoley.Volume;PeakFoley.SetVolume(v>.95f?0:Mathf.Min(1,v+.25f));OpenAdvancedSettings();});
    }
    void OpenPaintStudio()=>OpenPaintStudioFor(PeakProgression.EquippedSuit);
    void OpenPaintStudioFor(int selected)
    {
        if(!PeakProgression.IsSuitUnlocked(selected)){Say("Unlock this suit before painting it");return;}
        var c=Page("paint","Custom suit painting",580,440);c.anchoredPosition+=new Vector2(-Mathf.Clamp(safe.rect.width*.19f,0,285),0);var overlay=page.GetComponent<Image>();if(overlay)overlay.color=new Color(.02f,.03f,.05f,.30f);
        BeginWardrobePreview();var wardrobe=game.Player.GetComponent<PeakWardrobe>();
        if(wardrobe){wardrobe.PreviewSuit(selected);PeakPaintStudio.Open(wardrobe,c,()=>{skylinePortrait?.Invalidate();suitPreview=selected;OpenWardrobe();});}
    }
    void OpenChallenges()
    {
        var c=Page("challenges","Free-roam flight challenges",800,640);var d=game.Challenges;
        if(!d)return;
        const int pageSize=6;int pages=Mathf.Max(1,Mathf.CeilToInt(d.RouteCount/(float)pageSize));challengePage=(challengePage%pages+pages)%pages;
        for(int i=0;i<pageSize;i++)
        {
            int idx=challengePage*pageSize+i;if(idx>=d.RouteCount)break;
            float best=d.BestTime(idx);string detail=d.RouteCheckpointCount(idx)+" checkpoints"+(best>0?"  •  "+best.ToString("0.0")+"s":"");
            Row(c,i,"turbo",Blue,d.RouteName(idx),detail,()=>{Close();if(!d.StartRoute(idx))Say("Challenge unavailable");});
        }
        Row(c,6,"next",Gray,"Next courses",(challengePage+1)+" / "+pages,()=>{challengePage++;OpenChallenges();});
        if(d.Active)Row(c,7,"close",Red,"Cancel current challenge",null,()=>{d.Cancel();OpenChallenges();});
    }
    void OpenExtras()
    {
        var c=Page("extras","Free-roam tools",720,620);var e=game.Extras;
        Row(c,0,"look",Blue,e.TutorialActive?"Cancel flight tutorial":"Interactive flight tutorial",null,()=>{Close();if(e.TutorialActive)e.CancelTutorial();else e.StartTutorial();});
        Row(c,1,"map",Green,"Daily challenges",null,OpenDaily);
        Row(c,2,"look",Purple,"Photo mode",null,OpenPhoto);
        Row(c,3,"hero",Blue,"Saved photos",null,()=>{photoIndex=0;OpenGallery();});
        Row(c,4,"home",Orange,"Save current position",e.SavedLocation,()=>{if(e.SavePosition())Say("Position saved");OpenExtras();});
        Row(c,5,"play",Green,"Resume saved position",e.Saved?"Available":"No save",e.Saved?(Action)(()=>{Close();if(!e.ResumeSaved())Say("No valid saved position");}):null);
        Row(c,6,"settings",Gray,"Resume position on launch",PeakOptions.ResumeLastLocation?"On":"Off",()=>{PeakOptions.ToggleResume();OpenExtras();});
    }
    void OpenDaily()
    {
        var c=Page("daily","Offline daily challenges",750,400);var e=game.Extras;
        for(int i=0;i<3;i++){int goal=i;string value=e.IsClaimed(i)?"Claimed":e.CanClaim(i)?"Claim reward":e.DailyProgress(i);Row(c,i,"skills",e.CanClaim(i)?Green:Blue,e.DailyLabel(i),value,e.CanClaim(i)?(Action)(()=>{e.Claim(goal);OpenDaily();}):null);}
        Write(Box("Day",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,35),new Vector2(650,30)),"New local challenges every day. Rewards work offline.",17,Dim,TextAnchor.MiddleCenter);
    }
    string PhotoFolder=>Path.Combine(Application.persistentDataPath,"PeakPhotos");
    void EndPhoto(){if(!photoMode)return;photoMode=false;var camera=game.Player.View;camera.transform.SetPositionAndRotation(photoOriginalPosition,photoOriginalRotation);camera.fieldOfView=photoOriginalFov;}
    void DisposeGallery(){if(galleryTexture)Destroy(galleryTexture);galleryTexture=null;}
    void PositionPhoto()
    {
        var camera=game.Player.View;Vector3 focus=game.Player.transform.position+Vector3.up*1.1f;
        Vector3 offset=Quaternion.Euler(photoPitch,photoYaw,0)*Vector3.back*photoDistance;
        if(Physics.SphereCast(focus,.18f,offset.normalized,out var hit,offset.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))offset=offset.normalized*Mathf.Max(.65f,hit.distance-.06f);
        camera.transform.position=focus+offset;camera.transform.LookAt(focus);camera.fieldOfView=55;
    }
    void OpenPhoto()
    {
        if(!photoMode){if(current=="wardrobe"||current=="paint")EndWardrobePreview();var camera=game.Player.View;photoOriginalPosition=camera.transform.position;photoOriginalRotation=camera.transform.rotation;photoOriginalFov=camera.fieldOfView;photoMode=true;photoYaw=game.Player.Yaw+155;}
        if(page)Destroy(page.gameObject);current="photo";Time.timeScale=0;game.Player.ReleaseInput();
        page=Fill("Photo mode",screen);Paint(page,Color.clear,null,true);PositionPhoto();
        var lower=Box("Photo toolbar",page,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,22),new Vector2(940,60));Paint(lower,MenuInk,round,true);
        void B(int i,string label,Action a){var r=Box(label,lower,new Vector2(0,.5f),new Vector2(0,.5f),new Vector2(11+i*130,0),new Vector2(121,46));Paint(r,RowTint,round,true);Write(r,label,18,Color.white,TextAnchor.MiddleCenter,true);Tap(r,a);}
        B(0,"Rotate −",()=>{photoYaw-=20;PositionPhoto();});B(1,"Rotate +",()=>{photoYaw+=20;PositionPhoto();});B(2,"Tilt",()=>{photoPitch=photoPitch>=45?-15:photoPitch+15;PositionPhoto();});B(3,"Zoom −",()=>{photoDistance=Mathf.Min(12,photoDistance+1);PositionPhoto();});B(4,"Zoom +",()=>{photoDistance=Mathf.Max(1.5f,photoDistance-1);PositionPhoto();});B(5,"Capture",()=>{if(!photoCapture)StartCoroutine(CapturePhoto());});B(6,"Exit",OpenExtras);
        Write(Box("Photo title",page,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-18),new Vector2(515,45)),"PHOTO MODE",24,Color.white,TextAnchor.MiddleCenter,true);
    }
    IEnumerator CapturePhoto()
    {
        photoCapture=true;var overlay=page;overlay.gameObject.SetActive(false);yield return new WaitForEndOfFrame();Texture2D tex=null;string result;
        try{Directory.CreateDirectory(PhotoFolder);tex=ScreenCapture.CaptureScreenshotAsTexture();var filename="Peak-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".jpg";File.WriteAllBytes(Path.Combine(PhotoFolder,filename),tex.EncodeToJPG(90));result="Photo saved in your in-game photo album";}
        catch(Exception e){Debug.LogWarning("Photo capture: "+e.Message);result="Photo could not be saved";}finally{if(tex)Destroy(tex);if(overlay)overlay.gameObject.SetActive(true);photoCapture=false;}
        if(overlay)Write(Box("Photo saved",overlay,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,90),new Vector2(560,36)),result,19,Color.white,TextAnchor.MiddleCenter,true);
    }
    void OpenGallery()
    {
        DisposeGallery();var c=Page("gallery","Photo album",980,650);string[] files=Directory.Exists(PhotoFolder)?Directory.GetFiles(PhotoFolder,"*.jpg"):Array.Empty<string>();Array.Sort(files);Array.Reverse(files);
        if(files.Length==0){Write(Box("Empty",c,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,new Vector2(650,90)),"No photos yet. Capture a view in Photo mode.",24,Color.white,TextAnchor.MiddleCenter);return;}
        photoIndex=(photoIndex%files.Length+files.Length)%files.Length;galleryTexture=new Texture2D(2,2,TextureFormat.RGB24,false);
        try{if(!galleryTexture.LoadImage(File.ReadAllBytes(files[photoIndex])))throw new IOException("invalid photo");var img=DrawTexture(Box("Photo",c,new Vector2(.5f,.5f),Vector2.one*.5f,new Vector2(0,-5),new Vector2(930,470)),galleryTexture);var fit=img.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=galleryTexture.width/(float)galleryTexture.height;}catch(Exception e){Debug.LogWarning(e.Message);}
        var prev=Box("Previous photo",c,new Vector2(0,0),new Vector2(0,0),new Vector2(42,17),new Vector2(170,48));Paint(prev,RowTint,round,true);Write(prev,"PREVIOUS",18,Color.white,TextAnchor.MiddleCenter,true);Tap(prev,()=>{photoIndex--;OpenGallery();});
        var next=Box("Next photo",c,Vector2.right,Vector2.right,new Vector2(-42,17),new Vector2(170,48));Paint(next,RowTint,round,true);Write(next,"NEXT",18,Color.white,TextAnchor.MiddleCenter,true);Tap(next,()=>{photoIndex++;OpenGallery();});
        Write(Box("Photo count",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,18),new Vector2(300,45)),(photoIndex+1)+" / "+files.Length,18,Color.white,TextAnchor.MiddleCenter);
    }
    void BeginWardrobePreview()
    {
        if(previewCamera||!game.Player.View)return;
        var cam=game.Player.View;oldViewPosition=cam.transform.position;oldViewRotation=cam.transform.rotation;oldViewFov=cam.fieldOfView;previewCamera=true;
        Vector3 at=game.Player.transform.position+Vector3.up*.95f;
        var offset=game.Player.transform.forward*4+game.Player.transform.right*1.2f+Vector3.up*.65f;
        if(Physics.SphereCast(at,.18f,offset.normalized,out var wall,offset.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))offset=offset.normalized*Mathf.Max(.5f,wall.distance-.07f);
        cam.transform.position=at+offset;cam.transform.LookAt(at);cam.transform.LookAt(at-cam.transform.right*.9f);cam.fieldOfView=42;
    }
    void EndWardrobePreview()
    {
        var wardrobe=game.Player.GetComponent<PeakWardrobe>();if(wardrobe)wardrobe.CancelPreview();
        if(previewCamera&&game.Player.View){var cam=game.Player.View;cam.transform.SetPositionAndRotation(oldViewPosition,oldViewRotation);cam.fieldOfView=oldViewFov;}
        previewCamera=false;skylinePortrait?.Invalidate();
    }
    public void OpenWardrobe()
    {
        var c=Page("wardrobe","Wardrobe",560,500);
        c.anchoredPosition+=new Vector2(-Mathf.Clamp(safe.rect.width*.19f,0,285),0);
        var overlay=page.GetComponent<Image>();if(overlay)overlay.color=new Color(.02f,.03f,.05f,.30f);
        BeginWardrobePreview();
        if(PeakProgression.SuitCount<=0)return;
        suitPreview=(suitPreview%PeakProgression.SuitCount+PeakProgression.SuitCount)%PeakProgression.SuitCount;
        var suit=PeakProgression.SuitAt(suitPreview);var wardrobe=game.Player.GetComponent<PeakWardrobe>();if(wardrobe)wardrobe.PreviewSuit(suitPreview);
        int pts=PeakProgression.AvailablePoints(game.Patrol.Reputation);bool unlocked=PeakProgression.IsSuitUnlocked(suitPreview),equipped=PeakProgression.EquippedSuit==suitPreview;
        Write(Box("Suit",c,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(50,-67),new Vector2(355,46)),suit.Name,28,Color.white,TextAnchor.MiddleCenter,true);
        var icon=Resources.Load<Texture2D>("Wardrobe/Icons/"+suit.Id);
        if(icon){var thumb=Box("Original design icon",c,new Vector2(.5f,1),Vector2.one*.5f,new Vector2(-215,-99),new Vector2(69,69));DrawTexture(thumb,icon);}
        Write(Box("Reference caption",c,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(-215,-133),new Vector2(108,24)),"Design reference",11,Dim,TextAnchor.MiddleCenter);
        Write(Box("Count",c,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(50,-112),new Vector2(350,28)),(suitPreview+1)+" / "+PeakProgression.SuitCount+"   •   "+pts+" pts",18,Orange,TextAnchor.MiddleCenter);
        Color[] colors={suit.Body,suit.Accent,suit.Cape,suit.Lining};for(int i=0;i<colors.Length;i++)Paint(Box("Suit colour",c,new Vector2(.5f,1),new Vector2(.5f,.5f),new Vector2(50+(i-1.5f)*32,-139),new Vector2(26,17)),colors[i],round);
        var next=Row(c,1,"next",Blue,"Next suit",null,()=>{suitPreview++;OpenWardrobe();});next.anchoredPosition-=new Vector2(0,9);
        var prev=Row(c,2,"previous",Blue,"Previous suit",null,()=>{suitPreview--;OpenWardrobe();});prev.anchoredPosition-=new Vector2(0,9);
        var button=Row(c,3,"play",equipped?Gray:Green,equipped?"Currently equipped":unlocked?"Equip suit":"Unlock and equip",equipped?"Active":unlocked?"Free":suit.Cost+" pts",equipped?(Action)null:()=>{
            if(PeakProgression.TryEquipSuit(suitPreview,game.Patrol.Reputation,out var reason)){game.ApplyProgression();OpenWardrobe();}
            else Write(Box("Wardrobe notice",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,8),new Vector2(520,34)),reason,16,Orange,TextAnchor.MiddleCenter);
        });button.anchoredPosition-=new Vector2(0,9);
        Row(c,4,"suit",Purple,"Paint this suit",unlocked?"Custom design":"Unlock first",unlocked?(Action)(()=>OpenPaintStudioFor(suitPreview)):null).anchoredPosition-=new Vector2(0,9);
        Write(Box("Hint",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,7),new Vector2(510,23)),equipped?"This suit is saved to your hero.":"Preview only until you equip.",15,Dim,TextAnchor.MiddleCenter);
    }
    public void OpenSkills()
    {
        var c=Page("skills","Hero skills",720,560);int pts=PeakProgression.AvailablePoints(game.Patrol.Reputation);
        Write(Box("Points",c,new Vector2(.5f,1),new Vector2(.5f,1),new Vector2(0,-63),new Vector2(600,28)),pts+" earned points available",20,Orange,TextAnchor.MiddleCenter,true);
        const int pageSize=5;int pages=Mathf.Max(1,Mathf.CeilToInt(PeakProgression.SkillCount/(float)pageSize));skillPage=(skillPage%pages+pages)%pages;
        for(int i=0;i<pageSize;i++)
        {
            int idx=skillPage*pageSize+i;if(idx>=PeakProgression.SkillCount)break;var sk=PeakProgression.SkillAt(idx);int level=PeakProgression.SkillLevel(idx);
            var r=Row(c,i,"turbo",Blue,sk.Name+"\n"+sk.Description,"Lv "+level+"/"+sk.MaxLevel+(level<sk.MaxLevel?" • "+PeakProgression.UpgradeCost(idx)+" pts":" • MAX"),level>=sk.MaxLevel?(Action)null:()=>{if(PeakProgression.TryUpgradeSkill(idx,game.Patrol.Reputation,out var reason)){game.ApplyProgression();OpenSkills();}else Write(Box("Upgrade notice",c,new Vector2(.5f,0),new Vector2(.5f,0),new Vector2(0,3),new Vector2(660,24)),reason,16,Orange,TextAnchor.MiddleCenter);});
            r.anchoredPosition-=new Vector2(0,30);
        }
        var nav=Row(c,5,"next",Gray,"More skills",(skillPage+1)+" / "+pages,()=>{skillPage++;OpenSkills();});nav.anchoredPosition-=new Vector2(0,30);
    }
    void OpenUpdates()
    {
        var c=Page("updates","Updates",600,310);
        Row(c,0,"quality",Gray,"Installed",Application.version,null);Row(c,1,"refresh",Blue,updates.Status,updates.Checking?null:"Check again",updates.Checking?(Action)null:()=>StartCoroutine(updates.Check()));
        if(updates.Available!=null)Row(c,2,"download",Green,"Download "+updates.Available,(updates.Bytes/1000000)+" MB",updates.Download);
    }
    public void OpenMap()
    {
        bool wasMap=current=="map";
        if(!wasMap)mapCenter=PeakMapProjection.ToUV(game.MapArea,game.Player.transform.position);
        var c=Page("map","NEW YORK  •  MAP",1000,650);const float size=530;
        Write(Box("Map instructions",c,new Vector2(0,1),new Vector2(0,1),new Vector2(26,-62),new Vector2(size,28)),"Drag to pan  •  Tap to place a waypoint",17,Dim,TextAnchor.MiddleCenter);
        var r=Box("Map",c,new Vector2(0,0),new Vector2(0,0),new Vector2(26,24),Vector2.one*size);
        var image=r.gameObject.AddComponent<RawImage>();image.texture=Resources.Load<Texture2D>("NYC/map");image.raycastTarget=true;
        r.gameObject.AddComponent<RectMask2D>();
        var roads=Fill("Local roads",r).gameObject.AddComponent<RoadMap>();roads.game=game;roads.color=new Color(.58f,.68f,.80f);roads.raycastTarget=false;
        Rect view=default;var a=game.MapArea;
        var markerList=new List<(RectTransform root,Func<Vector3?> world)>();
        RectTransform Marker(string name,Color color,float radius,Func<Vector3?> position,bool heading=false)
        {
            var root=Box(name,r,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*radius);
            if(heading){var arrow=root.gameObject.AddComponent<PeakMapArrow>();arrow.color=color;arrow.raycastTarget=false;root.localRotation=Quaternion.Euler(0,0,-game.Player.Yaw);}
            else{Paint(root,Color.white,disc);Paint(Box("Marker",root,Vector2.one*.5f,Vector2.one*.5f,Vector2.zero,Vector2.one*(radius-4)),color,disc);}
            markerList.Add((root,position));return root;
        }
        Marker("Hero heading",Color.white,30,()=>game.Player.transform.position,true);
        Marker("Waypoint",Green,22,()=>game.Waypoint);
        Marker("Incident",Orange,18,()=>game.Missions?game.Missions.Marker:null);
        Marker("Challenge",Red,16,()=>game.Patrol.BossActive&&game.Patrol.Drone?game.Patrol.Drone.transform.position:(Vector3?)null);
        Write(Marker("Medical pavilion",new Color(.16f,.66f,.83f),20,()=>PeakLivingLandmarks.HospitalSite),"H",12,Color.white,TextAnchor.MiddleCenter,true);
        Write(Marker("Coney Island observation wheel",new Color(.85f,.49f,.21f),20,()=>PeakLivingLandmarks.WheelSite),"F",12,Color.white,TextAnchor.MiddleCenter,true);
        var scale=Write(Box("Zoom scale",c,new Vector2(1,1),Vector2.one,new Vector2(-26,-72),new Vector2(360,35)),"",20,Color.white,TextAnchor.MiddleCenter,true);
        var wp=Write(Box("Waypoint distance",c,new Vector2(1,0),new Vector2(1,0),new Vector2(-26,102),new Vector2(360,40)),"",17,Green,TextAnchor.MiddleCenter,true);
        RectTransform Side(int i,string icon,Color tint,string title,Action tap)
        {
            var b=Box(title,c,Vector2.one,Vector2.one,new Vector2(-26,-120-i*62),new Vector2(360,54));Paint(b,RowTint,round,true);var tile=Box("Icon",b,new Vector2(0,.5f),new Vector2(0,.5f),new Vector2(13,0),new Vector2(36,36));Paint(tile,tint,round);Icon(tile,icon,22,Color.white);
            var t=Write(b,title,18,Color.white,TextAnchor.MiddleLeft);t.rectTransform.offsetMin=new Vector2(60,0);Tap(b,tap);return b;
        }
        void Refresh()
        {
            view=PeakMapProjection.View(mapCenter,1/mapZoom,true);mapCenter=view.center;image.uvRect=view;
            float metres=a.width*view.width;scale.text=metres>=1000?(metres/1000).ToString("0.0")+" km across":Mathf.RoundToInt(metres)+" m across";
            roads.WorldCentre=PeakMapProjection.ToWorld(a,mapCenter);roads.UnitsPerMetre=size/metres;roads.gameObject.SetActive(mapZoom>=8);
            if(mapZoom>=8)roads.SetVerticesDirty();
            foreach(var m in markerList)
            {
                var w=m.world();
                if(!w.HasValue){m.root.gameObject.SetActive(false);continue;}
                var u=PeakMapProjection.InView(PeakMapProjection.ToUV(a,w.Value),view);
                m.root.gameObject.SetActive(u.x>=0&&u.x<=1&&u.y>=0&&u.y<=1);m.root.anchorMin=m.root.anchorMax=u;
            }
            if(game.Waypoint.HasValue){var d=game.Waypoint.Value-game.Player.transform.position;d.y=0;wp.text=(d.magnitude>=1000?(d.magnitude/1000).ToString("0.0")+" km":Mathf.RoundToInt(d.magnitude)+" m")+" to waypoint";}
            else wp.text="No waypoint set";
        }
        void Zoom(float direction){mapZoom=Mathf.Clamp(mapZoom*(direction>0?2:.5f),1,64);Refresh();}
        Side(0,"next",Blue,"Zoom in  +",()=>Zoom(1));
        Side(1,"previous",Blue,"Zoom out  −",()=>Zoom(-1));
        Side(2,"target",Blue,"Centre on hero",()=>{mapCenter=PeakMapProjection.ToUV(a,game.Player.transform.position);Refresh();});
        Side(3,"map",Blue,"Show all New York",()=>{mapZoom=1;mapCenter=Vector2.one*.5f;Refresh();});
        Side(4,"close",Gray,"Clear waypoint",()=>{game.Waypoint=null;Refresh();});
        Side(5,"play",Green,"Return to game",Close);
        Write(Box("Map legend",c,new Vector2(1,0),new Vector2(1,0),new Vector2(-26,24),new Vector2(360,67)),"▲ White: hero     ● Green: waypoint\n● Amber: incident    ● Red: active challenge\nNorth ↑   •   Water blue   •   Parks green",14,Dim,TextAnchor.MiddleCenter);
        var input=r.gameObject.AddComponent<PeakMapViewport>();
        input.Panned+=d=>{mapCenter-=d*view.width;Refresh();};
        input.Selected+=u=>{game.Waypoint=PeakMapProjection.ToWorld(a,view.position+u*view.width);Refresh();};
        input.Zoomed+=Zoom;
        Refresh();
    }
}

// Local road geometry north-up, projected into either the running minimap or expanded map.
// Rendered in two passes to make street junctions legible while keeping the mesh bounded.
public sealed class RoadMap : MaskableGraphic
{
    public CityGame game;
    public Vector3 WorldCentre;
    public float UnitsPerMetre=.45f;
    protected override void OnPopulateMesh(VertexHelper h)
    {
        h.Clear();if(!game||!game.Life||UnitsPerMetre<=0)return;
        var rect=rectTransform.rect;float reach=rect.width*.5f+8;
        for(int pass=0;pass<2;pass++)
        foreach(var l in game.Life.lanes)
        {
            var a=new Vector2(l.a.x-WorldCentre.x,l.a.z-WorldCentre.z)*UnitsPerMetre;var b=new Vector2(l.b.x-WorldCentre.x,l.b.z-WorldCentre.z)*UnitsPerMetre;
            if(Mathf.Min(a.x,b.x)>reach||Mathf.Max(a.x,b.x)<-reach||Mathf.Min(a.y,b.y)>reach||Mathf.Max(a.y,b.y)<-reach)continue;
            if((b-a).sqrMagnitude<.01f)continue;
            var d=(b-a).normalized;float width=Mathf.Max(.65f,l.width*UnitsPerMetre*.39f);
            var n=new Vector2(-d.y,d.x)*(width+(pass==0?.9f:0));int i=h.currentVertCount;
            if(i>60000)return;
            var col=pass==0?new Color(.07f,.12f,.20f,1):l.width>=16?new Color(.86f,.74f,.51f,1):color;
            h.AddVert(a-n,col,Vector2.zero);h.AddVert(a+n,col,Vector2.zero);h.AddVert(b+n,col,Vector2.zero);h.AddVert(b-n,col,Vector2.zero);h.AddTriangle(i,i+1,i+2);h.AddTriangle(i,i+2,i+3);
        }
    }
}
