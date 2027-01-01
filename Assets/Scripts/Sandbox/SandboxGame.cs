using System;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using OverPeak.Input;

namespace OverPeak.Sandbox
{
    // Original, editable implementation. Procedural assets are placeholders.
    public sealed partial class SandboxGame : MonoBehaviour
    {
        [Header("Movement")] public float walkSpeed = 7, flightSpeed = 28, jumpHeight = 2, gravity = 24;
        [Header("Combat")] public float punchRange = 3.5f, beamRange = 55, maxHealth = 100;
        [Header("World")] [Range(2,8)] public int cityRadius = 4; public int seed = 42;
        private CharacterController motor;
        private PlayerInputReader input;
        private Transform hero, cameraRig, suit, cape, leftLeg, rightLeg, leftArm, rightArm;
        private Material suitMat, capeMat, enemyMat;
        private readonly List<Enemy> enemies = new List<Enemy>();
        private readonly List<GameObject> effects = new List<GameObject>();
        private float yaw, pitch = 15, vertical, health, cooldown, timeSinceSave, gait, attackAnim;
        private float cameraFollowDistance=3.4f, nextHeroDamage;
        private bool flying, paused, ascend, descend, sprint;
        private int wave = 1, score, costume;
        private Vector2 touchMove, touchLook;
        private Text hud, notice, flightLabel;
        private RectTransform knob;
        private Canvas canvas;
        private static readonly Color[] Suits = {new Color(.08f,.22f,.7f), new Color(.13f,.13f,.16f), new Color(.55f,.06f,.12f), new Color(.08f,.5f,.38f)};
        [Serializable] private class SaveData { public int version = 1, wave = 1, score, costume; public string world=""; public float x, y = 2, z, health = 100; }
        private class Enemy { public GameObject obj; public CharacterController motor; public float hp = 60, hitTimer, frozenUntil; public bool boss; public Vector3 knockback; }
        private const string SaveKey = "overpeak.sandbox.v1";
        private bool startupReady, startupFailed;
        private string startupStage="Starting game...";
        private string startupError="", mapStartupError="";
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureGame()
        {
            if(FindFirstObjectByType<SandboxGame>()==null)
                new GameObject("Sandbox Game (recovery)").AddComponent<SandboxGame>();
        }
        private void Awake()
        {
            Application.targetFrameRate=30;
            QualitySettings.vSyncCount=0;
            var cam=Camera.main;
            if(cam==null){cam=new GameObject("Orbit Camera").AddComponent<Camera>();cam.tag="MainCamera";}
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.07f,.12f,.20f);
            cameraRig=cam.transform;
            Debug.Log("PeakStartup: Awake; graphics="+SystemInfo.graphicsDeviceType);
        }
        private IEnumerator Start()
        {
            health=maxHealth;
            Stage("Preparing city...");
            yield return null;
            yield return null;
            var map=Resources.Load<TextAsset>("NYC/map")!=null?BuildNewYorkSteps():BuildRealMapSteps();
            bool mapOk=true;
            while(true)
            {
                bool more=false;
                try{more=map.MoveNext();}
                catch(Exception ex){mapOk=false;mapStartupError=ex.ToString();Debug.LogException(ex);break;}
                if(!more)break;
                yield return map.Current;
            }
            if(!mapOk||!hasRealMap)
            {
                if(city!=null){city.Clear();Destroy(city.gameObject);city=null;driveSegments.Clear();}
                if(mapBuildRoot!=null){mapBuildRoot.gameObject.SetActive(false);Destroy(mapBuildRoot.gameObject);}
                hasRealMap=false;roadSpawns.Clear();
                Stage("Preparing fallback city...");
                yield return null;
                if(!RunStage("Build fallback city",BuildCity))yield break;
            }
            Stage("Loading hero...");
            yield return null;
            if(!RunStage("Load hero",BuildHero))yield break;
            if(!RunStage("Set up camera",BuildCamera))yield break;
            Stage("Loading controls...");
            yield return null;
            if(!RunStage("Set up controls",BuildUI))yield break;
            Stage("Preparing gameplay...");
            yield return null;
            if(!RunStage("Set up gameplay",InitExpansion))yield break;
            if(!RunStage("Restore save",Load))yield break;
            if(!RunStage("Spawn enemies",SpawnWave))yield break;
            if(!RunStage("Restore missions",RestoreExpansion))yield break;
            if(!RunStage("Prepare visual polish",PrepareVisualPolish))yield break;
            LoadSkills();
            InitHeroWorld();
            InitLivingDistrict();
            InitSimulation();
            startupReady=true;
            StartCoroutine(CheckPreviewUpdate(false));
            RefreshHud();
            Debug.Log("PeakStartup: READY");
        }
        private void Stage(string value){startupStage=value;Debug.Log("PeakStartup: "+value);}
        private bool RunStage(string name,Action action)
        {
            try{action();return true;}
            catch(Exception ex){startupFailed=true;startupStage=name+" failed";startupError=ex.ToString()+(string.IsNullOrEmpty(mapStartupError)?"":"\nMap: "+mapStartupError);Debug.LogException(ex);return false;}
        }
        private void OnGUI()
        {
            if(startupReady)return;
            var previous=GUI.color;
            GUI.color=new Color(.06f,.10f,.17f,.98f);
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
            GUI.color=Color.white;
            var style=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,wordWrap=true,fontSize=Mathf.Clamp(Screen.height/22,18,42)};
            GUI.Label(new Rect(Screen.width*.07f,Screen.height*.25f,Screen.width*.86f,Screen.height*.22f),"PEAK SANDBOX",style);
            style.fontSize=Mathf.Clamp(Screen.height/33,15,28);
            GUI.Label(new Rect(Screen.width*.08f,Screen.height*.49f,Screen.width*.84f,Screen.height*.30f),startupStage+(startupFailed?"\n"+startupError:""),style);
            GUI.color=previous;
        }
        private Material Mat(Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null || shader == null) shader = Shader.Find("Standard");
            if(shader==null)shader=Shader.Find("Sprites/Default");
            if(shader==null)throw new InvalidOperationException("Required runtime shader missing");
            var m = new Material(shader); m.color = color; return m;
        }
        private GameObject Shape(string label, PrimitiveType type, Vector3 position, Vector3 scale, Material material, Transform parent = null, bool solid = true)
        {
            var obj = new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
            var mesh=Resources.Load<Mesh>("SandboxPrimitives/"+type);
            if(mesh==null)throw new InvalidOperationException("Missing baked primitive mesh: "+type);
            obj.GetComponent<MeshFilter>().sharedMesh=mesh;
            if(solid){if(type==PrimitiveType.Sphere)obj.AddComponent<SphereCollider>();else if(type==PrimitiveType.Capsule||type==PrimitiveType.Cylinder)obj.AddComponent<CapsuleCollider>();else obj.AddComponent<BoxCollider>();}
            if (parent != null) obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position; obj.transform.localScale = scale;
            obj.GetComponent<MeshRenderer>().sharedMaterial = material;
            return obj;
        }
        private void BuildCity()
        {
            var root = new GameObject("Generated City").transform;
            var road = Surface(new Color(.23f,.25f,.27f),false); var concrete = Mat(new Color(.32f,.36f,.4f));
            var glass = Mat(new Color(.16f,.29f,.42f)); var roof = Mat(new Color(.52f,.55f,.58f));
            var green = Mat(new Color(.15f,.35f,.21f)); var paint = Mat(new Color(.9f,.75f,.3f));
            float side = (cityRadius * 2 + 2) * 24;
            Shape("Ground", PrimitiveType.Cube, new Vector3(0,-.5f,0), new Vector3(side,1,side), road,root);
            var rng = new System.Random(seed);
            for(int x=-cityRadius;x<=cityRadius;x++) for(int z=-cityRadius;z<=cityRadius;z++)
            {
                if (x == 0 && z == 0) continue;
                float px=x*24,pz=z*24,h=8+rng.Next(5,42);
                Shape("Block",PrimitiveType.Cube,new Vector3(px,.12f,pz),new Vector3(18,.24f,18),concrete,root);
                if(rng.Next(7)==0) { Shape("Park",PrimitiveType.Cube,new Vector3(px,.35f,pz),new Vector3(15,.3f,15),green,root); DetailPark(root,px,pz); continue; }
                Shape("Tower",PrimitiveType.Cube,new Vector3(px,h/2+.25f,pz),new Vector3(13,h,13),glass,root);
                Shape("Roof",PrimitiveType.Cube,new Vector3(px,h+.45f,pz),new Vector3(14,.4f,14),roof,root);
                DetailTower(root, px, pz, h, x, z);
            }
            for(int i=-cityRadius;i<=cityRadius;i++)
            {
                Shape("Lane",PrimitiveType.Cube,new Vector3(i*24+12,.015f,0),new Vector3(.16f,.02f,side),paint,root,false);
                Shape("Lane",PrimitiveType.Cube,new Vector3(0,.018f,i*24+12),new Vector3(side,.02f,.16f),paint,root,false);
            }
            RenderSettings.ambientLight = new Color(.55f,.58f,.65f);
            RenderSettings.fog = true; RenderSettings.fogColor = new Color(.55f,.67f,.78f); RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 85; RenderSettings.fogEndDistance = 220;
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.25f; sun.transform.rotation = Quaternion.Euler(48,-35,0);
        }
        private void BuildHero()
        {
            hero = new GameObject("Hero").transform; hero.position = StreetStart();
            motor = hero.gameObject.AddComponent<CharacterController>(); motor.height=2; motor.radius=.38f; motor.center=Vector3.up;
            input = hero.gameObject.AddComponent<PlayerInputReader>();
            suitMat = Mat(Suits[0]); capeMat = Mat(Color.red); var skin = Mat(new Color(.7f,.48f,.34f)); var dark = Mat(new Color(.09f,.1f,.15f));
            BuildDetailedHero(skin,dark);
            CapturePrototypeRenderers(); LoadHumanVisual();
            enemyMat=Mat(new Color(.78f,.19f,.1f));
        }
        private void BuildCamera()
        {
            var cam = cameraRig!=null ? cameraRig.GetComponent<Camera>() : new GameObject("Orbit Camera").AddComponent<Camera>(); cam.tag="MainCamera"; cam.nearClipPlane=.1f; cam.farClipPlane=420;
            cam.clearFlags=CameraClearFlags.SolidColor; cam.backgroundColor=RenderSettings.fogColor;
            if(cam.GetComponent<AudioListener>()==null)cam.gameObject.AddComponent<AudioListener>(); cameraRig=cam.transform;
            cameraRig.position=hero.position+new Vector3(0,3,-6);
        }
        private RectTransform Panel(string name, Vector2 anchor, Vector2 size, Vector2 offset, Color color)
        {
            var obj=new GameObject(name,typeof(RectTransform),typeof(Image)); obj.transform.SetParent(canvas.transform,false);
            var rect=(RectTransform)obj.transform; rect.anchorMin=rect.anchorMax=anchor; rect.sizeDelta=size; rect.anchoredPosition=offset;
            obj.GetComponent<Image>().color=color; return rect;
        }
        private Text Label(RectTransform parent,string value,int size)
        {
            var obj=new GameObject("Text",typeof(RectTransform),typeof(Text)); obj.transform.SetParent(parent,false);
            var r=(RectTransform)obj.transform; r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;
            var t=obj.GetComponent<Text>(); t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); t.fontSize=size;t.alignment=TextAnchor.MiddleCenter;t.color=Color.white;t.text=value;t.raycastTarget=false;return t;
        }
        private Text Button(string value,Vector2 anchor,Vector2 offset,Action action,Action release=null,Vector2? dimensions=null)
        {
            var p=Panel(value,anchor,dimensions??new Vector2(104,66),offset,new Color(.07f,.13f,.22f,.86f));
            if(value=="FLY"||value=="PUNCH"||value=="BEAM"||value=="DOWN"||value=="BOOST"||value=="JUMP / UP"){p.GetComponent<Image>().sprite=RoundSprite();p.GetComponent<Image>().color=new Color(.08f,.17f,.24f,.8f);}
            if(release==null) p.gameObject.AddComponent<Button>().onClick.AddListener(()=>action());
            else { Hook(p,EventTriggerType.PointerDown,_=>action()); Hook(p,EventTriggerType.PointerUp,_=>release()); }
            return Label(p,value,20);
        }
        private void Hook(RectTransform p,EventTriggerType type,Action<PointerEventData> action)
        {
            var e=p.GetComponent<EventTrigger>(); if(e==null)e=p.gameObject.AddComponent<EventTrigger>();
            var entry=new EventTrigger.Entry{eventID=type};entry.callback.AddListener(data=>action((PointerEventData)data));e.triggers.Add(entry);
        }
        private void BuildUI()
        {
            var es=new GameObject("Input Events");es.AddComponent<EventSystem>();es.AddComponent<InputSystemUIInputModule>();
            canvas=new GameObject("Game UI",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster)).GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1280,720);scaler.matchWidthOrHeight=.5f;
            var look=Panel("Look surface",new Vector2(.75f,.5f),new Vector2(640,720),Vector2.zero,Color.clear);
            Hook(look,EventTriggerType.Drag,e=>{if(!paused) touchLook+=e.delta;});
            var joy=Panel("Move joystick",Vector2.zero,new Vector2(166,166),new Vector2(120,120),new Color(.13f,.2f,.3f,.5f));
            knob=Panel("Stick",Vector2.zero,new Vector2(64,64),Vector2.zero,new Color(.75f,.85f,1,.85f));knob.SetParent(joy,false);knob.anchorMin=knob.anchorMax=new Vector2(.5f,.5f);knob.anchoredPosition=Vector2.zero;knob.GetComponent<Image>().raycastTarget=false;joy.GetComponent<Image>().sprite=RoundSprite();knob.GetComponent<Image>().sprite=RoundSprite();
            Action<PointerEventData> move=e=>{if(paused)return; if(RectTransformUtility.ScreenPointToLocalPointInRectangle(joy,e.position,e.pressEventCamera,out var local)){touchMove=Vector2.ClampMagnitude(local/70,1);knob.anchoredPosition=touchMove*50;}};
            Hook(joy,EventTriggerType.PointerDown,move);Hook(joy,EventTriggerType.Drag,move);Hook(joy,EventTriggerType.PointerUp,_=>ResetTouch());
            flightLabel=Button("FLY",Vector2.right,new Vector2(-65,105),ToggleFlight);
            Button("JUMP / UP",Vector2.right,new Vector2(-180,105),()=>{ascend=true;MobileInputBridge.PressJump();},()=>ascend=false);
            Button("DOWN",Vector2.right,new Vector2(-65,32),()=>descend=true,()=>descend=false);
            Button("BOOST",Vector2.right,new Vector2(-180,32),()=>sprint=true,()=>sprint=false);
            Button("PUNCH",Vector2.right,new Vector2(-65,185),()=>Attack(false));
            Button("BEAM",Vector2.right,new Vector2(-180,185),()=>Attack(true));
            hud=Label(Panel("HUD",new Vector2(.5f,1),new Vector2(660,58),new Vector2(0,-39),new Color(.03f,.07f,.12f,.8f)),"",24);
            notice=Label(Panel("Mission",new Vector2(.5f,1),new Vector2(700,76),new Vector2(0,-96),new Color(.03f,.07f,.12f,.65f)),"",20);
            Button("OUTFITS",Vector2.up,new Vector2(62,-42),OpenSuitMenu);
            Button("SKILLS",Vector2.up,new Vector2(177,-42),OpenSkillsMenu);
            Button("PAUSE",Vector2.one,new Vector2(-62,-42),OpenPauseMenu);
            Button("SOUND",Vector2.one,new Vector2(-177,-42),ToggleAudio);
            Button("GUIDE",Vector2.up,new Vector2(292,-42),OpenTutorialMenu);
            Button("POWER",Vector2.zero,new Vector2(245,53),OpenPowersMenu,null,new Vector2(105,55));
            Button("RESCUE",Vector2.zero,new Vector2(245,116),RescueAction,null,new Vector2(105,55));
            Button("CITY",Vector2.zero,new Vector2(245,179),OpenCityMenu,null,new Vector2(105,55));
            if(hasRealMap) Label(Panel("Map credit",new Vector2(.5f,0),new Vector2(460,28),new Vector2(0,18),new Color(0,0,0,.65f)),city!=null?"Map: NYC Open Data, © OpenStreetMap, Overture":"© OpenStreetMap contributors — ODbL",15);
            if(city!=null)BuildStreetLabel();
        }
        private void ResetTouch(){touchMove=Vector2.zero; if(knob!=null)knob.anchoredPosition=Vector2.zero;}
        private void ToggleFlight(){if(paused||civilianMode||drivenCar!=null)return; flying=!flying;vertical=0;airVelocity=Vector3.zero;takeoffTime=flying?.35f:0;flightLabel.text=flying?"LAND":"FLY"; PlaySound(flying?launchSound:landSound);}
        private void TogglePause(){paused=!paused;ResetTouch();ascend=descend=sprint=false;touchLook=Vector2.zero;RefreshHud();}
        private void NextCostume(){costume=(costume+1)%Suits.Length;ApplyCostume();Save();}
        private void ApplyCostume(){suitMat.color=Suits[costume];capeMat.color=costume==1?Color.gray:Color.red;cape.gameObject.SetActive(costume!=2); ApplyOutfitDetails(); LoadHumanVisual();}
        private void SpawnWave()
        {
            int count=Mathf.Min(3+wave,12);
            for(int i=0;i<count;i++)
            {
                float angle=i*360f/count; var direction=Quaternion.Euler(0,angle,0)*Vector3.forward;
                // Central plaza remains clear of buildings.
                var pos=EnemySpawnPoint(direction*9+new Vector3(0,.2f,0),i);
                var obj=new GameObject("Hostile "+i);obj.transform.position=pos;
                var cc=obj.AddComponent<CharacterController>();cc.height=1.8f;cc.radius=.35f;cc.center=Vector3.up*.9f;
                if(!TryBuildImportedEnemy(obj.transform)) BuildEnemyVisual(obj.transform,i);
                enemies.Add(new Enemy{obj=obj,motor=cc,hp=60+Mathf.Min(wave,20)*5});
            }
        }
        private void Attack(bool beam)
        {
            if(paused||cooldown>0||health<=0||drivenCar!=null||civilianMode)return;
            cooldown=beam ? .9f : .38f; attackAnim=.65f; PlaySound(beam?beamSound:punchSound);
            Enemy best=null;float bestDistance=beam?beamRange:punchRange;
            Vector3 origin=hero.position+Vector3.up;Vector3 forward=beam?cameraRig.forward:hero.forward;
            foreach(var e in enemies)
            {
                var delta=e.obj.transform.position+Vector3.up-origin;float d=delta.magnitude;
                if(d>=bestDistance||Vector3.Dot(forward,delta.normalized)<(beam ? .75f : -.15f))continue;
                if(Physics.Linecast(origin+hero.forward*.55f,e.obj.transform.position+Vector3.up,out var hit)&&hit.collider.gameObject!=e.obj)continue;
                best=e;bestDistance=d;
            }
            if(beam)
            {
                var head=heroAnimator!=null&&heroAnimator.isHuman?heroAnimator.GetBoneTransform(HumanBodyBones.Head):null;
                Vector3 eye=head!=null?head.position+hero.forward*.10f+Vector3.up*.055f:hero.position+Vector3.up*1.72f+hero.forward*.16f;
                Vector3 end=best!=null?best.obj.transform.position+Vector3.up:eye+forward*beamRange;
                if(Physics.Raycast(eye+forward*.35f,forward,out var wall,beamRange)&&best==null)end=wall.point;
                DrawHeatRay(eye-hero.right*.039f,end);DrawHeatRay(eye+hero.right*.039f,end);
            }
            if(best!=null)ImpactFlash(best.obj.transform.position+Vector3.up,beam);
            if(best==null){if(!TryDamageStreetVehicle(origin,forward,beam?beamRange:punchRange,beam))TryBreakProp(origin,forward,beam?beamRange:punchRange);return;}
            best.hp-=beam?55+skillBeam*10:35+skillPunch*8;if(!beam)best.knockback=hero.forward*12+Vector3.up*2;if(best.hp<=0){enemyAnimators.Remove(best.obj.GetInstanceID());Destroy(best.obj);enemies.Remove(best);score+=100;PlaySound(rewardSound);}
        }
        private void Update()
        {
            if(!startupReady||hero==null)return;
            var k=Keyboard.current;
            if(k!=null&&k.escapeKey.wasPressedThisFrame)OpenPauseMenu();
            if(Gamepad.current!=null&&paused&&Gamepad.current.startButton.wasPressedThisFrame){CloseGameMenu();return;}
            TickVisualPolish();
            TickNewYork(Time.deltaTime);
            if(paused)return;
            if(k!=null)
            {
                if(k.fKey.wasPressedThisFrame)ToggleFlight();
                if(k.qKey.wasPressedThisFrame)Attack(false);
                if(k.eKey.wasPressedThisFrame)Attack(true);
                if(k.cKey.wasPressedThisFrame)NextCostume();
                if(k.mKey.wasPressedThisFrame)ToggleAudio();
                if(k.hKey.wasPressedThisFrame)ToggleTime();
            }
            float dt=Time.deltaTime;cooldown=Mathf.Max(0,cooldown-dt);
            var pad=Gamepad.current;
            if(pad!=null){if(pad.buttonNorth.wasPressedThisFrame)ToggleFlight();if(pad.buttonWest.wasPressedThisFrame)Attack(false);if(pad.rightShoulder.wasPressedThisFrame)Attack(true);if(pad.buttonEast.wasPressedThisFrame)UseVehicle();if(pad.startButton.wasPressedThisFrame){OpenPauseMenu();return;}}
            var look=input.Look+touchLook;touchLook=Vector2.zero;yaw+=look.x*.13f;pitch=Mathf.Clamp(pitch-look.y*.13f,-40,75);
            var axes=Vector2.ClampMagnitude(input.Move+touchMove,1);
            var facing=Quaternion.Euler(0,yaw,0);var motion=facing*new Vector3(axes.x,0,axes.y);
            bool boost=sprint||(k!=null&&k.leftShiftKey.isPressed)||(pad!=null&&pad.leftShoulder.isPressed);
            if(drivenCar!=null){TickDriving(axes,dt,boost);TickHeroWorld(dt);TickLivingDistrict(dt);TickSimulation(dt);if(health<=0)health=maxHealth;RefreshHud();return;}
            if(!flying&&motion.sqrMagnitude>.002f)hero.rotation=Quaternion.Slerp(hero.rotation,Quaternion.LookRotation(motion),dt*13);
            bool jump=input.ConsumeJump();
            if(flying) vertical=((ascend||(k!=null&&k.spaceKey.isPressed)||(pad!=null&&pad.rightTrigger.isPressed)?1:0)-(descend||(k!=null&&k.leftCtrlKey.isPressed)||(pad!=null&&pad.leftTrigger.isPressed)?1:0))*flightSpeed*.6f;
            else{if(motor.isGrounded){vertical=-2;if(jump){vertical=Mathf.Sqrt(2*gravity*jumpHeight);PlaySound(launchSound);}}vertical-=gravity*dt;}
            UpdateFlightMotor(motion,axes,boost,dt);
            KeepWithinDistrict();
            gait+=dt*axes.magnitude*10;float swing=Mathf.Sin(gait)*axes.magnitude*35;attackAnim=Mathf.Max(0,attackAnim-dt);
            leftLeg.localRotation=Quaternion.Euler(flying?12:swing,0,0);rightLeg.localRotation=Quaternion.Euler(flying?12:-swing,0,0);
            leftArm.localRotation=Quaternion.Euler(-swing,0,0);rightArm.localRotation=Quaternion.Euler(attackAnim>0?-90:swing,0,0);cape.localRotation=Quaternion.Euler(flying?55:axes.magnitude*18,0,0);
            for(int i=enemies.Count-1;i>=0;i--)
            {
                var e=enemies[i];if(!e.obj.activeSelf)continue;var delta=hero.position-e.obj.transform.position;var flat=Vector3.ProjectOnPlane(delta,Vector3.up);e.hitTimer-=dt;
                if(e.knockback.sqrMagnitude>.1f){e.motor.Move(e.knockback*dt);e.knockback=Vector3.Lerp(e.knockback,Vector3.zero,dt*5);}
                if(Time.time<e.frozenUntil){AnimateEnemy(e.obj,false,false);continue;}
                if(e.boss){TickVillain(e,dt);continue;}
                AnimateEnemy(e.obj,flat.magnitude>1.6f,delta.magnitude<2.2f&&e.hitTimer<=0);
                if(flat.magnitude>1.6f&&flat.sqrMagnitude>.01f)
                {
                    Vector3 separation=Vector3.zero;
                    foreach(var other in enemies)
                    {
                        if(other==e)continue;
                        var away=Vector3.ProjectOnPlane(e.obj.transform.position-other.obj.transform.position,Vector3.up);
                        float d=away.magnitude;
                        if(d>.001f&&d<1.5f)separation+=away.normalized*(1.5f-d);
                    }
                    var desired=(flat.normalized+separation*.9f).normalized;
                    e.obj.transform.rotation=Quaternion.Slerp(e.obj.transform.rotation,Quaternion.LookRotation(flat),dt*10);
                    e.motor.Move((desired*3+Vector3.down*4)*dt);
                }
                else if(delta.magnitude<2.2f&&e.hitTimer<=0){e.hitTimer=1.25f;if(Time.time>=nextHeroDamage){health-=flying?2:4;nextHeroDamage=Time.time+.65f;}}
            }
            if(health<=0){health=maxHealth;nextHeroDamage=Time.time+3f;flying=false;vertical=0;flightLabel.text="FLY";Teleport(StreetStart());}
            if(enemies.Count==0&&Time.time>=nextPatrolWave){wave++;nextPatrolWave=Time.time+25;SpawnWave();Save();}
            timeSinceSave+=dt;if(timeSinceSave>30){timeSinceSave=0;Save();}
            TickHeroWorld(dt); TickLivingDistrict(dt); TickSimulation(dt); UpdateExpansion(dt,axes.magnitude,boost); AnimateHuman(axes.magnitude,boost); effects.RemoveAll(o=>o==null);RefreshHud();
        }
        private void LateUpdate()
        {
            if(!startupReady||hero==null)return;
            PoseHeroFlight();
            TickCape();
            float dt=Time.deltaTime;
            var rotation=Quaternion.Euler(pitch,yaw,0);
            var focus=hero.position+Vector3.up*(flying?1.12f:1.28f);
            var dir=-(rotation*Vector3.forward);
            float rush=flying?Mathf.Clamp01((airVelocity.magnitude-60)/100):0;
            float desired=drivenCar!=null?6.5f:flying?Mathf.Lerp(3.65f,4.9f,flightIntensity)+3.5f*rush:3.35f;
            cameraFollowDistance=Mathf.Lerp(cameraFollowDistance,desired,1-Mathf.Exp(-8*dt));
            float distance=cameraFollowDistance;
            foreach(var hit in Physics.SphereCastAll(focus,.32f,dir,distance))
            {
                if(hit.collider.transform.IsChildOf(hero)||hit.collider is CharacterController)continue;
                distance=Mathf.Min(distance,Mathf.Max(.65f,hit.distance-.1f));
            }
            // Track the moving hero exactly; smooth orbit distance, not the world-space location.
            cameraRig.position=focus+dir*distance;
            cameraRig.GetComponent<Camera>().nearClipPlane=Mathf.Clamp(distance*.1f,.1f,.5f);
            cameraRig.rotation=Quaternion.LookRotation(focus-cameraRig.position,Vector3.up);
            ApplyCinematicFlight();
            UpdateSenseMarkers();
            var cam=cameraRig.GetComponent<Camera>();
            cam.fieldOfView=Mathf.Lerp(cam.fieldOfView,flying?Mathf.Lerp(57,70,flightIntensity)+10*rush:57,1-Mathf.Exp(-5*dt));
        }
        private void RefreshHud(){if(hud==null)return;hud.text=$"HP {Mathf.CeilToInt(health)}   |   SCORE {score}   |   WAVE {wave}";notice.text=paused?"PAUSED — tap PAUSE to resume":SimulationStatus()+$" | Hostiles {enemies.Count}";}
        private void Teleport(Vector3 p){if(city!=null&&!city.IsSolid(p))city.LoadNow(p,cameraRig.forward);airVelocity=Vector3.zero;motor.enabled=false;hero.position=p;motor.enabled=true;vertical=0;}
        private void Save(){if(hero==null)return;var p=hero.position;PlayerPrefs.SetString(SaveKey,JsonUtility.ToJson(new SaveData{wave=wave,score=score,costume=costume,world=city!=null?"nyc":"",x=p.x,y=p.y,z=p.z,health=health}));SaveExpansion();SaveHeroWorld();SaveSimulation();PlayerPrefs.Save();}
        private void Load()
        {
            if(!PlayerPrefs.HasKey(SaveKey))return;
            try{var d=JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(SaveKey));if(d==null||d.version!=1)return;
                wave=Mathf.Clamp(d.wave,1,10000);score=Mathf.Max(0,d.score);costume=Mathf.Clamp(d.costume,0,Suits.Length-1);health=Mathf.Clamp(d.health,1,maxHealth);ApplyCostume();
                if((d.world??"")==(city!=null?"nyc":"")&&Mathf.Abs(d.x)<WorldExtent&&Mathf.Abs(d.z)<WorldExtent&&d.y>=0&&d.y<160)Teleport(new Vector3(d.x,d.y,d.z));
            }catch(Exception ex){Debug.LogWarning("Save ignored: "+ex.Message);}
        }
        private void OnApplicationPause(bool value){if(value){Save();ResetTouch();ascend=descend=sprint=false;}}
        private void OnApplicationQuit(){Save();}
    }
}
