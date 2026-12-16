using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using OverPeak.Input;

namespace OverPeak.Sandbox
{
    // Original, editable implementation. Procedural assets are placeholders.
    public sealed class SandboxGame : MonoBehaviour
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
        private bool flying, paused, ascend, descend, sprint;
        private int wave = 1, score, costume;
        private Vector2 touchMove, touchLook;
        private Text hud, notice, flightLabel;
        private RectTransform knob;
        private Canvas canvas;
        private static readonly Color[] Suits = {new Color(.08f,.22f,.7f), new Color(.13f,.13f,.16f), new Color(.55f,.06f,.12f), new Color(.08f,.5f,.38f)};
        [Serializable] private class SaveData { public int version = 1, wave = 1, score, costume; public float x, y = 2, z, health = 100; }
        private class Enemy { public GameObject obj; public CharacterController motor; public float hp = 60, hitTimer; }
        private const string SaveKey = "overpeak.sandbox.v1";
        private void Start()
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            health = maxHealth;
            BuildCity(); BuildHero(); BuildCamera(); BuildUI(); Load(); SpawnWave(); RefreshHud();
        }
        private Material Mat(Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null || shader == null) shader = Shader.Find("Standard");
            var m = new Material(shader); m.color = color; return m;
        }
        private GameObject Shape(string label, PrimitiveType type, Vector3 position, Vector3 scale, Material material, Transform parent = null, bool solid = true)
        {
            var obj = GameObject.CreatePrimitive(type); obj.name = label;
            if (parent != null) obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position; obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid) { var c = obj.GetComponent<Collider>(); c.enabled = false; Destroy(c); }
            return obj;
        }
        private void BuildCity()
        {
            var root = new GameObject("Generated City").transform;
            var road = Mat(new Color(.12f,.15f,.19f)); var concrete = Mat(new Color(.32f,.36f,.4f));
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
                if(rng.Next(7)==0) { Shape("Park",PrimitiveType.Cube,new Vector3(px,.35f,pz),new Vector3(15,.3f,15),green,root); continue; }
                Shape("Tower",PrimitiveType.Cube,new Vector3(px,h/2+.25f,pz),new Vector3(13,h,13),glass,root);
                Shape("Roof",PrimitiveType.Cube,new Vector3(px,h+.45f,pz),new Vector3(14,.4f,14),roof,root);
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
            hero = new GameObject("Hero").transform; hero.position = new Vector3(0,2,0);
            motor = hero.gameObject.AddComponent<CharacterController>(); motor.height=2; motor.radius=.38f; motor.center=Vector3.up;
            input = hero.gameObject.AddComponent<PlayerInputReader>();
            suitMat = Mat(Suits[0]); capeMat = Mat(Color.red); var skin = Mat(new Color(.7f,.48f,.34f)); var dark = Mat(new Color(.09f,.1f,.15f));
            suit = Shape("Torso",PrimitiveType.Capsule,new Vector3(0,1.28f,0),new Vector3(.7f,.45f,.42f),suitMat,hero,false).transform;
            Shape("Head",PrimitiveType.Sphere,new Vector3(0,1.9f,0),Vector3.one*.43f,skin,hero,false);
            Shape("Mask",PrimitiveType.Cube,new Vector3(0,1.94f,.17f),new Vector3(.38f,.12f,.1f),dark,hero,false);
            leftArm=Shape("Left arm",PrimitiveType.Capsule,new Vector3(-.46f,1.27f,0),new Vector3(.21f,.4f,.21f),suitMat,hero,false).transform;
            rightArm=Shape("Right arm",PrimitiveType.Capsule,new Vector3(.46f,1.27f,0),new Vector3(.21f,.4f,.21f),suitMat,hero,false).transform;
            leftLeg=Shape("Left leg",PrimitiveType.Capsule,new Vector3(-.2f,.48f,0),new Vector3(.27f,.46f,.27f),suitMat,hero,false).transform;
            rightLeg=Shape("Right leg",PrimitiveType.Capsule,new Vector3(.2f,.48f,0),new Vector3(.27f,.46f,.27f),suitMat,hero,false).transform;
            cape=Shape("Cape",PrimitiveType.Cube,new Vector3(0,1,-.26f),new Vector3(.7f,1.25f,.06f),capeMat,hero,false).transform;
            enemyMat=Mat(new Color(.78f,.19f,.1f));
        }
        private void BuildCamera()
        {
            var cam = new GameObject("Orbit Camera").AddComponent<Camera>(); cam.tag="MainCamera"; cam.nearClipPlane=.1f; cam.farClipPlane=300;
            cam.clearFlags=CameraClearFlags.SolidColor; cam.backgroundColor=RenderSettings.fogColor;
            cam.gameObject.AddComponent<AudioListener>(); cameraRig=cam.transform;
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
            knob=Panel("Stick",Vector2.zero,new Vector2(64,64),Vector2.zero,new Color(.75f,.85f,1,.85f));knob.SetParent(joy,false);knob.anchorMin=knob.anchorMax=new Vector2(.5f,.5f);knob.anchoredPosition=Vector2.zero;knob.GetComponent<Image>().raycastTarget=false;
            Action<PointerEventData> move=e=>{if(paused)return; if(RectTransformUtility.ScreenPointToLocalPointInRectangle(joy,e.position,e.pressEventCamera,out var local)){touchMove=Vector2.ClampMagnitude(local/70,1);knob.anchoredPosition=touchMove*50;}};
            Hook(joy,EventTriggerType.PointerDown,move);Hook(joy,EventTriggerType.Drag,move);Hook(joy,EventTriggerType.PointerUp,_=>ResetTouch());
            flightLabel=Button("FLY",Vector2.right,new Vector2(-65,105),ToggleFlight);
            Button("JUMP / UP",Vector2.right,new Vector2(-180,105),()=>{ascend=true;MobileInputBridge.PressJump();},()=>ascend=false);
            Button("DOWN",Vector2.right,new Vector2(-65,32),()=>descend=true,()=>descend=false);
            Button("BOOST",Vector2.right,new Vector2(-180,32),()=>sprint=true,()=>sprint=false);
            Button("PUNCH",Vector2.right,new Vector2(-65,185),()=>Attack(false));
            Button("BEAM",Vector2.right,new Vector2(-180,185),()=>Attack(true));
            hud=Label(Panel("HUD",new Vector2(.5f,1),new Vector2(660,58),new Vector2(0,-39),new Color(.03f,.07f,.12f,.8f)),"",24);
            notice=Label(Panel("Mission",new Vector2(.5f,1),new Vector2(560,48),new Vector2(0,-96),new Color(.03f,.07f,.12f,.65f)),"",20);
            Button("SUIT",Vector2.up,new Vector2(62,-42),NextCostume);
            Button("SAVE",Vector2.up,new Vector2(177,-42),Save);
            Button("PAUSE",Vector2.one,new Vector2(-62,-42),TogglePause);
        }
        private void ResetTouch(){touchMove=Vector2.zero; if(knob!=null)knob.anchoredPosition=Vector2.zero;}
        private void ToggleFlight(){if(paused)return; flying=!flying;vertical=0;flightLabel.text=flying?"LAND":"FLY";}
        private void TogglePause(){paused=!paused;ResetTouch();ascend=descend=sprint=false;touchLook=Vector2.zero;RefreshHud();}
        private void NextCostume(){costume=(costume+1)%Suits.Length;ApplyCostume();Save();}
        private void ApplyCostume(){suitMat.color=Suits[costume];capeMat.color=costume==1?Color.gray:Color.red;cape.gameObject.SetActive(costume!=2);}
        private void SpawnWave()
        {
            int count=Mathf.Min(3+wave,12);
            for(int i=0;i<count;i++)
            {
                float angle=i*360f/count; var direction=Quaternion.Euler(0,angle,0)*Vector3.forward;
                // Central plaza remains clear of buildings.
                var pos=direction*9+new Vector3(0,.2f,0);
                var obj=new GameObject("Hostile "+i);obj.transform.position=pos;
                var cc=obj.AddComponent<CharacterController>();cc.height=1.8f;cc.radius=.35f;cc.center=Vector3.up*.9f;
                Shape("Body",PrimitiveType.Capsule,Vector3.up*.9f,new Vector3(.65f,.8f,.65f),enemyMat,obj.transform,false);
                enemies.Add(new Enemy{obj=obj,motor=cc,hp=60+Mathf.Min(wave,20)*5});
            }
        }
        private void Attack(bool beam)
        {
            if(paused||cooldown>0||health<=0)return;
            cooldown=beam ? .9f : .38f; attackAnim=.25f;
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
                Vector3 end=best!=null?best.obj.transform.position+Vector3.up:origin+forward*beamRange;
                var obj=new GameObject("Energy flash");var line=obj.AddComponent<LineRenderer>();line.positionCount=2;line.SetPosition(0,origin);line.SetPosition(1,end);
                line.startWidth=.16f;line.endWidth=.05f;line.material=new Material(Shader.Find("Sprites/Default"));line.startColor=Color.cyan;line.endColor=Color.white;effects.Add(obj);Destroy(line.material,.2f);Destroy(obj,.15f);
            }
            if(best==null)return;
            best.hp-=beam?55:35;if(best.hp<=0){Destroy(best.obj);enemies.Remove(best);score+=100;}
        }
        private void Update()
        {
            if(hero==null)return;
            var k=Keyboard.current;
            if(k!=null&&k.escapeKey.wasPressedThisFrame)TogglePause();
            if(paused)return;
            if(k!=null)
            {
                if(k.fKey.wasPressedThisFrame)ToggleFlight();
                if(k.qKey.wasPressedThisFrame)Attack(false);
                if(k.eKey.wasPressedThisFrame)Attack(true);
                if(k.cKey.wasPressedThisFrame)NextCostume();
            }
            float dt=Time.deltaTime;cooldown=Mathf.Max(0,cooldown-dt);
            var look=input.Look+touchLook;touchLook=Vector2.zero;yaw+=look.x*.13f;pitch=Mathf.Clamp(pitch-look.y*.13f,-40,75);
            var axes=Vector2.ClampMagnitude(input.Move+touchMove,1);
            var facing=Quaternion.Euler(0,yaw,0);var motion=facing*new Vector3(axes.x,0,axes.y);
            bool boost=sprint||(k!=null&&k.leftShiftKey.isPressed);
            if(motion.sqrMagnitude>.002f)hero.rotation=Quaternion.Slerp(hero.rotation,Quaternion.LookRotation(motion),dt*13);
            bool jump=input.ConsumeJump();
            if(flying) vertical=((ascend||(k!=null&&k.spaceKey.isPressed)?1:0)-(descend||(k!=null&&k.leftCtrlKey.isPressed)?1:0))*flightSpeed*.6f;
            else{if(motor.isGrounded){vertical=-2;if(jump)vertical=Mathf.Sqrt(2*gravity*jumpHeight);}vertical-=gravity*dt;}
            motor.Move((motion*(flying?flightSpeed:walkSpeed)*(boost?1.75f:1)+Vector3.up*vertical)*dt);
            if(hero.position.y < -12 || hero.position.y > 180 || Mathf.Abs(hero.position.x)>cityRadius*24+20 || Mathf.Abs(hero.position.z)>cityRadius*24+20)Teleport(new Vector3(0,2,0));
            gait+=dt*axes.magnitude*10;float swing=Mathf.Sin(gait)*axes.magnitude*35;attackAnim=Mathf.Max(0,attackAnim-dt);
            leftLeg.localRotation=Quaternion.Euler(flying?12:swing,0,0);rightLeg.localRotation=Quaternion.Euler(flying?12:-swing,0,0);
            leftArm.localRotation=Quaternion.Euler(-swing,0,0);rightArm.localRotation=Quaternion.Euler(attackAnim>0?-90:swing,0,0);cape.localRotation=Quaternion.Euler(flying?55:axes.magnitude*18,0,0);
            for(int i=enemies.Count-1;i>=0;i--)
            {
                var e=enemies[i];var delta=hero.position-e.obj.transform.position;var flat=Vector3.ProjectOnPlane(delta,Vector3.up);e.hitTimer-=dt;
                if(flat.magnitude>1.6f&&flat.sqrMagnitude>.01f){e.obj.transform.rotation=Quaternion.LookRotation(flat);e.motor.Move((flat.normalized*3+Vector3.down*4)*dt);}
                else if(delta.magnitude<2.2f&&e.hitTimer<=0){health-=8;e.hitTimer=1.1f;}
            }
            if(health<=0){health=maxHealth;flying=false;vertical=0;flightLabel.text="FLY";Teleport(new Vector3(0,2,0));}
            if(enemies.Count==0){wave++;health=maxHealth;SpawnWave();Save();}
            timeSinceSave+=dt;if(timeSinceSave>30){timeSinceSave=0;Save();}
            effects.RemoveAll(o=>o==null);RefreshHud();
        }
        private void LateUpdate()
        {
            if(hero==null)return;
            var rotation=Quaternion.Euler(pitch,yaw,0);var focus=hero.position+Vector3.up*1.5f;var dir=-(rotation*Vector3.forward);float distance=flying?9:5.5f;
            if(Physics.SphereCast(focus,.18f,dir,out var hit,distance)&&hit.collider.gameObject!=hero.gameObject)distance=Mathf.Max(.5f,hit.distance-.2f);
            cameraRig.position=Vector3.Lerp(cameraRig.position,focus+dir*distance,1-Mathf.Exp(-16*Time.deltaTime));cameraRig.rotation=rotation;
        }
        private void RefreshHud(){if(hud==null)return;hud.text=$"HP {Mathf.CeilToInt(health)}   |   SCORE {score}   |   WAVE {wave}";notice.text=paused?"PAUSED — tap PAUSE to resume":$"Defeat the hostiles at the central plaza: {enemies.Count} remaining";}
        private void Teleport(Vector3 p){motor.enabled=false;hero.position=p;motor.enabled=true;vertical=0;}
        private void Save(){if(hero==null)return;var p=hero.position;PlayerPrefs.SetString(SaveKey,JsonUtility.ToJson(new SaveData{wave=wave,score=score,costume=costume,x=p.x,y=p.y,z=p.z,health=health}));PlayerPrefs.Save();}
        private void Load()
        {
            if(!PlayerPrefs.HasKey(SaveKey))return;
            try{var d=JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(SaveKey));if(d==null||d.version!=1)return;
                wave=Mathf.Clamp(d.wave,1,10000);score=Mathf.Max(0,d.score);costume=Mathf.Clamp(d.costume,0,Suits.Length-1);health=Mathf.Clamp(d.health,1,maxHealth);ApplyCostume();
                if(Mathf.Abs(d.x)<cityRadius*24&&Mathf.Abs(d.z)<cityRadius*24&&d.y>=0&&d.y<160)Teleport(new Vector3(d.x,d.y,d.z));
            }catch(Exception ex){Debug.LogWarning("Save ignored: "+ex.Message);}
        }
        private void OnApplicationPause(bool value){if(value){Save();ResetTouch();ascend=descend=sprint=false;}}
        private void OnApplicationQuit(){Save();}
    }
}
