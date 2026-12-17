using System;
using System.Collections.Generic;
using UnityEngine;

namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private Material windowMat, facadeMat, trimMat, leafMat, barkMat, accentMat;
        private Transform visor, hair, emblem;
        private Transform[] accessories;
        private Light citySun;
        private AudioSource audioSource;
        private AudioClip launchSound, landSound, punchSound, beamSound, rewardSound, breakSound;
        private bool soundEnabled=true, night;
        private int checkpoints;
        private GameObject beacon;
        private Vector3 beaconPoint;
        private readonly List<GameObject> breakables=new List<GameObject>();
        private readonly List<Vehicle> traffic=new List<Vehicle>();
        private class Vehicle { public Transform t; public Vector3 direction; public float speed; }
        [Serializable] private class ExpansionSave { public int version=1, checkpoints; public bool sound=true, night; }
        private const string ExpansionKey="overpeak.sandbox.expansion.v1";

        private Transform Joint(string name,Transform parent,Vector3 local)
        {
            var t=new GameObject(name).transform;t.SetParent(parent,false);t.localPosition=local;return t;
        }
        private Transform Part(string name,PrimitiveType type,Transform root,Vector3 position,Vector3 size,Material mat)
        {
            return Shape(name,type,position,size,mat,root,false).transform;
        }
        private void BuildDetailedHero(Material skin,Material dark)
        {
            accentMat=Mat(new Color(.85f,.68f,.22f));
            var eyes=Mat(new Color(.85f,.94f,1));
            suit=Part("Chest armor",PrimitiveType.Sphere,hero,new Vector3(0,1.37f,0),new Vector3(.78f,.7f,.43f),suitMat);
            Part("Abdomen",PrimitiveType.Capsule,hero,new Vector3(0,1.08f,0),new Vector3(.46f,.23f,.32f),suitMat);
            Part("Belt",PrimitiveType.Cylinder,hero,new Vector3(0,.94f,0),new Vector3(.54f,.045f,.38f),dark);
            Part("Buckle",PrimitiveType.Cube,hero,new Vector3(0,.94f,.2f),new Vector3(.16f,.095f,.055f),accentMat);
            Part("Neck",PrimitiveType.Capsule,hero,new Vector3(0,1.72f,0),new Vector3(.22f,.14f,.21f),skin);
            var head=Joint("Head rig",hero,new Vector3(0,1.89f,0));
            Part("Face",PrimitiveType.Sphere,head,Vector3.zero,new Vector3(.43f,.49f,.4f),skin);
            hair=Part("Hair",PrimitiveType.Sphere,head,new Vector3(0,.13f,-.045f),new Vector3(.45f,.25f,.4f),dark);
            visor=Part("Visor",PrimitiveType.Sphere,head,new Vector3(0,.025f,.125f),new Vector3(.43f,.15f,.22f),dark);
            foreach(int side in new[]{-1,1})
            {
                Part("Eye",PrimitiveType.Sphere,head,new Vector3(side*.09f,.035f,.225f),new Vector3(.105f,.045f,.045f),eyes);
                Part("Ear",PrimitiveType.Sphere,head,new Vector3(side*.21f,-.02f,0),new Vector3(.06f,.12f,.075f),skin);
            }
            Part("Nose",PrimitiveType.Sphere,head,new Vector3(0,-.025f,.2f),new Vector3(.065f,.09f,.08f),skin);
            Part("Mouth",PrimitiveType.Sphere,head,new Vector3(0,-.11f,.18f),new Vector3(.12f,.025f,.045f),dark);
            leftArm=BuildLimb(hero,-1,true,dark); rightArm=BuildLimb(hero,1,true,dark);
            leftLeg=BuildLimb(hero,-1,false,dark); rightLeg=BuildLimb(hero,1,false,dark);
            emblem=Part("Chest emblem",PrimitiveType.Sphere,hero,new Vector3(0,1.43f,.218f),new Vector3(.23f,.23f,.055f),accentMat);
            cape=Joint("Cape shoulder pivot",hero,new Vector3(0,1.63f,-.23f));
            // A tapered cape uses a custom editable mesh instead of a solid cube.
            var capeObj=new GameObject("Cape cloth",typeof(MeshFilter),typeof(MeshRenderer));capeObj.transform.SetParent(cape,false);
            var mesh=new Mesh{name="Original tapered cape"};
            mesh.vertices=new[]{new Vector3(-.28f,0,0),new Vector3(.28f,0,0),new Vector3(-.42f,-1.28f,-.12f),new Vector3(.42f,-1.28f,-.12f)};
            mesh.triangles=new[]{0,2,1,1,2,3,0,1,2,1,3,2};mesh.RecalculateNormals();mesh.RecalculateBounds();
            capeObj.GetComponent<MeshFilter>().sharedMesh=mesh;capeObj.GetComponent<MeshRenderer>().sharedMaterial=capeMat;
            accessories=new[]{Part("Left shoulder plate",PrimitiveType.Sphere,leftArm,Vector3.zero,new Vector3(.35f,.28f,.38f),accentMat),Part("Right shoulder plate",PrimitiveType.Sphere,rightArm,Vector3.zero,new Vector3(.35f,.28f,.38f),accentMat)};
        }
        private Transform BuildLimb(Transform parent,int side,bool arm,Material dark)
        {
            var t=Joint(arm?"Shoulder joint":"Hip joint",parent,new Vector3(side*(arm ? .42f:.19f),arm?1.57f:.89f,0));
            float upper=arm ? .33f:.4f,lower=arm ? .31f:.38f;
            Part("Upper segment",PrimitiveType.Capsule,t,new Vector3(0,-upper/2,0),new Vector3(arm ? .23f:.27f,upper*.55f,arm ? .23f:.28f),suitMat);
            var joint=Joint(arm?"Elbow":"Knee",t,new Vector3(0,-upper,0));
            Part("Joint",PrimitiveType.Sphere,joint,Vector3.zero,Vector3.one*(arm ? .2f:.24f),dark);
            Part("Lower segment",PrimitiveType.Capsule,joint,new Vector3(0,-lower/2,0),new Vector3(arm ? .2f:.25f,lower*.55f,arm ? .21f:.25f),suitMat);
            Part(arm?"Glove":"Boot",arm?PrimitiveType.Sphere:PrimitiveType.Cube,joint,new Vector3(0,-lower,arm?0:.065f),arm?new Vector3(.22f,.22f,.24f):new Vector3(.25f,.18f,.38f),dark);
            return t;
        }
        private void ApplyOutfitDetails()
        {
            if(accentMat==null)return;
            accentMat.color=costume==1?new Color(.7f,.8f,.9f):costume==3?Color.cyan:new Color(.85f,.68f,.22f);
            visor.gameObject.SetActive(costume!=3);hair.gameObject.SetActive(costume!=1);
            emblem.gameObject.SetActive(costume!=1);
            foreach(var a in accessories)a.gameObject.SetActive(costume==1||costume==3);
        }
        private void BuildEnemyVisual(Transform parent,int i)
        {
            var dark=trimMat??enemyMat;
            Part("Armored body",PrimitiveType.Capsule,parent,new Vector3(0,1.05f,0),new Vector3(.63f,.43f,.42f),enemyMat);
            Part("Helmet",PrimitiveType.Sphere,parent,new Vector3(0,1.65f,0),new Vector3(.43f,.43f,.43f),dark);
            Part("Visor",PrimitiveType.Cube,parent,new Vector3(0,1.65f,.18f),new Vector3(.34f,.1f,.09f),windowMat??enemyMat);
            foreach(int side in new[]{-1,1})
            {
                Part("Arm",PrimitiveType.Capsule,parent,new Vector3(side*.42f,1.02f,0),new Vector3(.21f,.36f,.21f),dark);
                Part("Leg",PrimitiveType.Capsule,parent,new Vector3(side*.19f,.38f,0),new Vector3(.25f,.35f,.25f),dark);
            }
        }
        private void CityMaterials()
        {
            if(windowMat!=null)return;
            windowMat=Mat(new Color(.42f,.68f,.82f));facadeMat=Mat(new Color(.26f,.31f,.39f));trimMat=Mat(new Color(.11f,.14f,.18f));
            leafMat=Mat(new Color(.16f,.42f,.22f));barkMat=Mat(new Color(.32f,.2f,.11f));
        }
        private void DetailTower(Transform root,float x,float z,float height,int gx,int gz)
        {
            CityMaterials();
            // Four window facades combined into a single mesh per building.
            var verts=new List<Vector3>();var tris=new List<int>();int floors=Mathf.FloorToInt(height/3);
            for(int face=0;face<4;face++)
            {
                var rot=Quaternion.Euler(0,face*90,0);
                for(int row=0;row<floors;row++)for(int col=0;col<4;col++)
                {
                    float a=-4.8f+col*3.2f,b=1.35f+row*3;
                    int n=verts.Count;
                    foreach(var v in new[]{new Vector3(a-.9f,b-.65f,6.52f),new Vector3(a+.9f,b-.65f,6.52f),new Vector3(a+.9f,b+.65f,6.52f),new Vector3(a-.9f,b+.65f,6.52f)})verts.Add(rot*v);
                    tris.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
                }
            }
            var mesh=new Mesh{name="Window facade"};mesh.SetVertices(verts);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            var obj=new GameObject("Window facade",typeof(MeshFilter),typeof(MeshRenderer));obj.transform.SetParent(root,false);obj.transform.localPosition=new Vector3(x,.25f,z);
            obj.GetComponent<MeshFilter>().sharedMesh=mesh;obj.GetComponent<MeshRenderer>().sharedMaterial=windowMat;
            Part("Entrance",PrimitiveType.Cube,root,new Vector3(x,1.35f,z+6.54f),new Vector3(2.1f,2.5f,.09f),trimMat);
            if((gx+gz)%3==0)Part("Roof utility",PrimitiveType.Cube,root,new Vector3(x+2,height+1.4f,z-2),new Vector3(3,1.8f,3),facadeMat);
        }
        private void DetailPark(Transform root,float x,float z)
        {
            CityMaterials();
            for(int i=0;i<4;i++)
            {
                float px=x+(i%2==0?-5:5),pz=z+(i<2?-5:5);
                Part("Tree trunk",PrimitiveType.Cylinder,root,new Vector3(px,1.35f,pz),new Vector3(.36f,1,.36f),barkMat);
                Part("Tree crown",PrimitiveType.Sphere,root,new Vector3(px,3,pz),new Vector3(2.6f,2.8f,2.6f),leafMat);
            }
        }
        private AudioClip Tone(string name,float duration,float start,float end,float noise)
        {
            const int rate=22050;int n=Mathf.CeilToInt(duration*rate);var samples=new float[n];float phase=0;var rng=new System.Random(name.Length*73);
            for(int i=0;i<n;i++){float t=i/(float)n;phase+=2*Mathf.PI*Mathf.Lerp(start,end,t)/rate;float envelope=Mathf.Min(1,t*30)*(1-t)*(1-t);samples[i]=envelope*(Mathf.Sin(phase)*.22f+(float)(rng.NextDouble()*2-1)*noise);}
            var clip=AudioClip.Create(name,n,1,rate,false);clip.SetData(samples,0);return clip;
        }
        private void InitExpansion()
        {
            CityMaterials();citySun=FindFirstObjectByType<Light>();
            audioSource=gameObject.AddComponent<AudioSource>();audioSource.playOnAwake=false;audioSource.spatialBlend=0;
            launchSound=Tone("Launch",.22f,100,520,.06f);landSound=Tone("Land",.18f,180,60,.1f);
            punchSound=Tone("Punch",.13f,150,45,.2f);beamSound=Tone("Beam",.4f,680,120,.04f);rewardSound=Tone("Reward",.45f,440,880,.01f);breakSound=Tone("Break",.3f,200,40,.3f);
            var crateMat=Mat(new Color(.62f,.39f,.17f));
            for(int i=0;i<12;i++){float angle=i*Mathf.PI/6;var p=EnemySpawnPoint(new Vector3(Mathf.Cos(angle)*7,0,Mathf.Sin(angle)*7),i)+Vector3.up*.5f;breakables.Add(Shape("Breakable supply crate",PrimitiveType.Cube,p,Vector3.one,crateMat));}
            var vehicleMat=Mat(new Color(.7f,.12f,.16f));
            for(int i=0;i<(hasRealMap?0:6);i++)
            {
                var root=new GameObject("City traffic").transform;root.position=new Vector3((i-3)*24+12,.35f,-60+i*17);
                Part("Chassis",PrimitiveType.Cube,root,new Vector3(0,.2f,0),new Vector3(1.7f,.65f,3.2f),vehicleMat);
                Part("Cabin",PrimitiveType.Cube,root,new Vector3(0,.75f,-.15f),new Vector3(1.4f,.6f,1.5f),windowMat);
                foreach(int a in new[]{-1,1})foreach(int b in new[]{-1,1}){var wheel=Part("Wheel",PrimitiveType.Cylinder,root,new Vector3(a*.85f,0,b*.95f),new Vector3(.55f,.18f,.55f),trimMat);wheel.localRotation=Quaternion.Euler(0,0,90);}
                traffic.Add(new Vehicle{t=root,direction=Vector3.forward,speed=5+i*.7f});
            }
        }
        private void PlaySound(AudioClip clip){if(soundEnabled&&audioSource!=null&&clip!=null)audioSource.PlayOneShot(clip);}
        private void ToggleAudio(){soundEnabled=!soundEnabled;Save();}
        private void ToggleTime(){night=!night;ApplyTime();Save();}
        private void ApplyTime()
        {
            if(citySun!=null){citySun.intensity=night ? .28f:1.25f;citySun.color=night?new Color(.5f,.66f,1):Color.white;}
            RenderSettings.ambientLight=night?new Color(.16f,.2f,.32f):new Color(.55f,.58f,.65f);
            RenderSettings.fogColor=night?new Color(.065f,.09f,.17f):new Color(.55f,.67f,.78f);
            if(skyMaterial!=null){skyMaterial.SetFloat("_Exposure",night?.20f:1.25f);skyMaterial.SetColor("_SkyTint",night?new Color(.11f,.15f,.28f):new Color(.48f,.62f,.81f));}
            if(cameraRig!=null)cameraRig.GetComponent<Camera>().backgroundColor=RenderSettings.fogColor;
        }
        private void TryBreakProp(Vector3 origin,Vector3 direction,float range)
        {
            if(!Physics.Raycast(origin+direction*.55f,direction,out var hit,range))return;
            var obj=hit.collider.gameObject;if(!breakables.Remove(obj))return;
            var p=obj.transform.position;var mat=obj.GetComponent<Renderer>().sharedMaterial;Destroy(obj);score+=25;PlaySound(breakSound);
            for(int i=0;i<6;i++){var chunk=Shape("Debris",PrimitiveType.Cube,p+UnityEngine.Random.insideUnitSphere*.35f,Vector3.one*.22f,mat);var rb=chunk.AddComponent<Rigidbody>();rb.AddForce((UnityEngine.Random.insideUnitSphere+Vector3.up)*4,ForceMode.Impulse);Destroy(chunk,2);}
        }
        private void SpawnBeacon()
        {
            if(beacon!=null)Destroy(beacon);
            int ring=Mathf.Max(1,cityRadius-1);float angle=checkpoints*2.39996f;
            int x=Mathf.Clamp(Mathf.RoundToInt(Mathf.Cos(angle)*ring),-ring,ring);
            int z=Mathf.Clamp(Mathf.RoundToInt(Mathf.Sin(angle)*ring),-ring,ring);
            beaconPoint=hasRealMap?RealMapBeacon(checkpoints):new Vector3(x*24,58,z*24);
            beacon=new GameObject("Aerial checkpoint ring");beacon.transform.position=beaconPoint;
            var halo=beacon.AddComponent<LineRenderer>();halo.useWorldSpace=false;halo.loop=true;halo.positionCount=48;halo.startWidth=halo.endWidth=.12f;halo.material=CheckpointMaterial();
            for(int i=0;i<48;i++){float a=i*Mathf.PI*2/48;halo.SetPosition(i,new Vector3(Mathf.Cos(a),Mathf.Sin(a),0));}
        }
        private void UpdateExpansion(float dt,float motion,bool boost)
        {
            if(beacon!=null){beacon.transform.Rotate(0,60*dt,0);beacon.transform.localScale=Vector3.one*(2+Mathf.Sin(Time.time*4)*.3f);if(Vector3.Distance(hero.position,beaconPoint)<3){checkpoints++;score+=250;PlaySound(rewardSound);SpawnBeacon();Save();}}
            float limit=cityRadius*24+10;
            foreach(var car in traffic){car.t.position+=car.direction*car.speed*dt;if(car.t.position.z>limit){var p=car.t.position;p.z=-limit;car.t.position=p;}}
            // Animate elbow and knee joints in addition to the existing upper-limb rotations.
            float stride=Mathf.Sin(gait)*motion;
            leftLeg.GetChild(1).localRotation=Quaternion.Euler(Mathf.Max(0,stride)*35,0,0);
            rightLeg.GetChild(1).localRotation=Quaternion.Euler(Mathf.Max(0,-stride)*35,0,0);
            leftArm.GetChild(1).localRotation=Quaternion.Euler(flying?-25:-Mathf.Abs(stride)*18,0,0);
            rightArm.GetChild(1).localRotation=Quaternion.Euler(attackAnim>0?-45:-Mathf.Abs(stride)*18,0,0);
        }
        private string MissionStatus(){return beacon==null?"":$" | Air checkpoints {checkpoints}: {Mathf.RoundToInt(Vector3.Distance(hero.position,beaconPoint))}m";}
        private void SaveExpansion(){PlayerPrefs.SetString(ExpansionKey,JsonUtility.ToJson(new ExpansionSave{checkpoints=checkpoints,sound=soundEnabled,night=night}));}
        private void RestoreExpansion()
        {
            if(PlayerPrefs.HasKey(ExpansionKey))try{var d=JsonUtility.FromJson<ExpansionSave>(PlayerPrefs.GetString(ExpansionKey));if(d!=null&&d.version==1){checkpoints=Mathf.Max(0,d.checkpoints);soundEnabled=d.sound;night=d.night;}}catch(Exception ex){Debug.LogWarning(ex.Message);}
            ApplyOutfitDetails();ApplyTime();SpawnBeacon();
        }
    }
}
