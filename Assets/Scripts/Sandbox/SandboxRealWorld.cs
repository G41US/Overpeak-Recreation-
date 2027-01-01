using System;
using System.Collections.Generic;
using System.Collections;
using System.Globalization;
using System.Xml.Linq;
using UnityEngine;

namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        [Header("Real-world assets")]
        public bool preferRealMap=true;
        public bool preferImportedHumanoids=true;
        public TextAsset osmOverride;
        public GameObject heroPrefabOverride, enemyPrefabOverride;
        private bool hasRealMap;
        private float mapExtent, tallestMapBuilding;
        private readonly List<Vector3> roadSpawns=new List<Vector3>();
        private Renderer[] prototypeRenderers;
        private GameObject importedHero;
        private Animator heroAnimator;
        private string loadedHeroKey;
        private readonly Dictionary<string,AnimatorControllerParameterType> animationParams=new Dictionary<string,AnimatorControllerParameterType>();
        private float WorldExtent=>hasRealMap?mapExtent:cityRadius*24+20;
        private class MapWay { public List<Vector3> points=new List<Vector3>(); public Dictionary<string,string> tags=new Dictionary<string,string>(); }
        private static float Number(string value,float fallback)
        {
            if(string.IsNullOrWhiteSpace(value))return fallback;
            var token=value.Trim().Split(' ')[0];
            return float.TryParse(token,NumberStyles.Float,CultureInfo.InvariantCulture,out float f)?f:fallback;
        }
        private Transform mapBuildRoot;
        private IEnumerator BuildRealMapSteps()
        {
            if(!preferRealMap)yield break;
            var file=osmOverride!=null?osmOverride:Resources.Load<TextAsset>("RealWorld/City");
            if(file==null)yield break;
            Transform root=null;
            {
                var xml=XDocument.Parse(file.text);var osm=xml.Root;
                if(osm==null||osm.Name.LocalName!="osm")yield break;
                var raw=new Dictionary<string,Vector2>();double latSum=0,lonSum=0;int count=0;
                foreach(var node in osm.Elements("node"))
                {
                    var id=(string)node.Attribute("id");
                    if(id==null)continue;
                    float lat=Number((string)node.Attribute("lat"),float.NaN),lon=Number((string)node.Attribute("lon"),float.NaN);
                    if(float.IsNaN(lat)||float.IsNaN(lon))continue;
                    raw[id]=new Vector2(lon,lat);latSum+=lat;lonSum+=lon;count++;
                }
                if(count<3)yield break;
                double centerLat=latSum/count,centerLon=lonSum/count;
                var nodes=new Dictionary<string,Vector3>();
                foreach(var pair in raw)nodes[pair.Key]=new Vector3((float)((pair.Value.x-centerLon)*111320*Math.Cos(centerLat*Math.PI/180)),0,(float)((pair.Value.y-centerLat)*110540));
                var ways=new List<MapWay>();Vector3 origin=Vector3.zero;float nearest=float.MaxValue;
                foreach(var way in osm.Elements("way"))
                {
                    var w=new MapWay();
                    foreach(var tag in way.Elements("tag")){var key=(string)tag.Attribute("k");if(key!=null)w.tags[key]=(string)tag.Attribute("v")??"";}
                    bool street=w.tags.ContainsKey("highway"),building=w.tags.ContainsKey("building")&&w.tags["building"]!="no";
                    if(!street&&!building)continue;
                    bool complete=true;
                    foreach(var nd in way.Elements("nd")){if(nodes.TryGetValue((string)nd.Attribute("ref")??"",out var point))w.points.Add(point);else complete=false;}
                    if(!complete||w.points.Count<2)continue;
                    if(street&&!building)
                    {
                        for(int i=1;i<w.points.Count;i++)
                        {var a=w.points[i-1];var b=w.points[i];var d=b-a;if(d.sqrMagnitude<1)continue;var q=a+d*Mathf.Clamp01(-Vector3.Dot(a,d)/d.sqrMagnitude);if(q.sqrMagnitude<nearest){nearest=q.sqrMagnitude;origin=q;}}
                    }
                    ways.Add(w);
                }
                if(nearest==float.MaxValue)yield break;
                root=new GameObject("OpenStreetMap City").transform;mapBuildRoot=root;
                PrepareDistrictAssets();
                var roadMat=RealSurface("Asphalt",new Color(.46f,.48f,.50f));var groundMat=Surface(new Color(.43f,.44f,.40f),false);var buildingMat=FacadeMaterial(2);
                float extent=80;int buildings=0;int processed=0,segments=0;
                foreach(var w in ways)
                {
                    if(++processed%24==0){Stage("Building city "+processed+" / "+ways.Count);yield return null;}
                    for(int i=0;i<w.points.Count;i++)w.points[i]-=origin;
                    bool building=w.tags.ContainsKey("building")&&w.tags["building"]!="no";
                    if(building)
                    {
                        if(w.points.Count<4||(w.points[0]-w.points[w.points.Count-1]).sqrMagnitude>.01f)continue;
                        w.points.RemoveAt(w.points.Count-1);
                        float h=w.tags.TryGetValue("height",out var hstr)?Number(hstr,12):w.tags.TryGetValue("building:levels",out var lv)?Number(lv,4)*3:12;
                        h=Mathf.Clamp(h,3,140);
                        if(BuildFootprint(root,w.points,h,buildingMat)){buildings++;tallestMapBuilding=Mathf.Max(h,tallestMapBuilding);}
                    }
                    else
                    {
                        float width=6;
                        if(w.tags.TryGetValue("highway",out var kind)){if(kind=="footway"||kind=="path"||kind=="steps")width=2;else if(kind=="primary"||kind=="secondary"||kind=="trunk")width=11;}
                        for(int i=1;i<w.points.Count;i++)
                        {
                            if(++segments%64==0)yield return null;
                            var a=w.points[i-1];var b=w.points[i];float length=Vector3.Distance(a,b);if(length<.2f)continue;
                            var obj=Shape("Mapped street",PrimitiveType.Cube,(a+b)/2+Vector3.up*.025f,new Vector3(width,.05f,length+.15f),roadMat,root,false);
                            obj.transform.rotation=Quaternion.LookRotation(b-a);
                            AddStreetDetails(root,a,b,width,segments);
                            int samples=Mathf.Clamp(Mathf.CeilToInt(length/8),1,100);
                            for(int j=0;j<=samples;j++)roadSpawns.Add(Vector3.Lerp(a,b,j/(float)samples));
                        }
                    }
                    foreach(var pt in w.points)extent=Mathf.Max(extent,Mathf.Abs(pt.x),Mathf.Abs(pt.z));
                }
                if(buildings==0||roadSpawns.Count==0)throw new InvalidOperationException("No supported buildings or roads");
                mapExtent=Mathf.Clamp(extent+25,100,1800);
                Shape("Map ground",PrimitiveType.Cube,new Vector3(0,-.5f,0),new Vector3(mapExtent*2,1,mapExtent*2),groundMat,root);
                RenderSettings.ambientLight=new Color(.55f,.58f,.65f);RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogColor=new Color(.55f,.67f,.78f);RenderSettings.fogStartDistance=140;RenderSettings.fogEndDistance=380;
                var sun=new GameObject("Sun").AddComponent<Light>();sun.transform.SetParent(root);sun.type=LightType.Directional;sun.intensity=1.25f;sun.transform.rotation=Quaternion.Euler(48,-35,0);
                Physics.SyncTransforms();hasRealMap=true;Debug.Log("OSM imported: "+buildings+" buildings. © OpenStreetMap contributors, ODbL");yield break;
            }
        }
        private static float Cross(Vector3 a,Vector3 b,Vector3 c)=>(b.x-a.x)*(c.z-a.z)-(b.z-a.z)*(c.x-a.x);
        private static bool InTriangle(Vector3 p,Vector3 a,Vector3 b,Vector3 c)=>Cross(a,b,p)>=-0.0001f&&Cross(b,c,p)>=-0.0001f&&Cross(c,a,p)>=-0.0001f;
        private bool BuildFootprint(Transform root,List<Vector3> p,float h,Material mat)
        {
            for(int i=p.Count-1;i>=0&&p.Count>2;i--){if((p[i]-p[(i+1)%p.Count]).sqrMagnitude<.0001f)p.RemoveAt(i);}
            int n=p.Count;if(n<3||n>2000)return false;
            float area=0;for(int i=0;i<n;i++)area+=p[i].x*p[(i+1)%n].z-p[(i+1)%n].x*p[i].z;
            if(Mathf.Abs(area)<.01f)return false;if(area<0)p.Reverse();
            var idx=new List<int>();for(int i=0;i<n;i++)idx.Add(i);
            var triangles=new List<int>();int guard=n*n;
            while(idx.Count>2&&guard-->0)
            {
                bool found=false;
                for(int j=0;j<idx.Count;j++)
                {
                    int a=idx[(j+idx.Count-1)%idx.Count],b=idx[j],c=idx[(j+1)%idx.Count];
                    if(Cross(p[a],p[b],p[c])<=.0001f)continue;
                    bool inside=false;foreach(int k in idx){if(k!=a&&k!=b&&k!=c&&InTriangle(p[k],p[a],p[b],p[c])){inside=true;break;}}
                    if(inside)continue;
                    triangles.AddRange(new[]{a,c,b});idx.RemoveAt(j);found=true;break;
                }
                if(!found)return false;
            }
            int roofIndexCount=triangles.Count;
            var verts=new List<Vector3>();foreach(var pt in p)verts.Add(pt+Vector3.up*h);
            for(int i=0;i<n;i++)
            {
                int j=(i+1)%n,k=verts.Count;verts.AddRange(new[]{p[i],p[j],p[j]+Vector3.up*h,p[i]+Vector3.up*h});
                triangles.AddRange(new[]{k,k+2,k+1,k,k+3,k+2});
            }
            var mesh=new Mesh{name="OSM building footprint"};mesh.SetVertices(verts);var uv=new List<Vector2>();for(int k=0;k<n;k++)uv.Add(new Vector2(p[k].x/4,p[k].z/3));for(int k=0;k<n;k++){float u=Vector3.Distance(p[k],p[(k+1)%n])/4;uv.AddRange(new[]{Vector2.zero,new Vector2(u,0),new Vector2(u,h/3),new Vector2(0,h/3)});}mesh.SetUVs(0,uv);mesh.subMeshCount=2;mesh.SetTriangles(triangles.GetRange(roofIndexCount,triangles.Count-roofIndexCount),0);mesh.SetTriangles(triangles.GetRange(0,roofIndexCount),1);mesh.RecalculateNormals();mesh.RecalculateBounds();
            var obj=new GameObject("Mapped building",typeof(MeshFilter),typeof(MeshRenderer),typeof(MeshCollider));obj.transform.SetParent(root,false);
            obj.GetComponent<MeshFilter>().sharedMesh=mesh;obj.GetComponent<MeshRenderer>().sharedMaterials=new[]{ChooseFacade(mat,p[0]),RoofMaterial()};obj.GetComponent<MeshCollider>().sharedMesh=mesh;AddFacadeVariation(obj.GetComponent<MeshRenderer>(),p[0]);
            FitDetailedBuilding(obj,p,h);
            return true;
        }
        private Vector3 EnemySpawnPoint(Vector3 fallback,int index)
        {
            if(!hasRealMap)return fallback;
            var centre=hero!=null?Vector3.ProjectOnPlane(hero.position,Vector3.up):Vector3.zero;
            int found=0;foreach(var p in roadSpawns)
            {
                float d=(p-centre).sqrMagnitude;if(d<49||d>1600)continue;
                if(Physics.CheckCapsule(p+Vector3.up*.45f,p+Vector3.up*1.4f,.37f))continue;
                if(found++==index)return p+Vector3.up*.15f;
            }
            return fallback;
        }
        // Times Square is the middle of the map; start on the street nearest to it.
        private Vector3 StreetStart()
        {
            var from=hero!=null?Vector3.ProjectOnPlane(hero.position,Vector3.up):Vector3.zero;
            var best=Vector3.zero;float distance=float.MaxValue;
            if(city!=null)foreach(var p in roadSpawns){float d=(p-from).sqrMagnitude;if(d<distance&&!Physics.CheckCapsule(p+Vector3.up*.6f,p+Vector3.up*1.6f,.4f)){distance=d;best=p;}}
            return best+Vector3.up*(city!=null?.3f:2);
        }
        private Vector3 RealMapBeacon(int index)
        {
            if(roadSpawns.Count==0)return Vector3.up*60;
            var p=roadSpawns[(int)((long)index*137%roadSpawns.Count)];
            p.x=Mathf.Clamp(p.x,-mapExtent+10,mapExtent-10);p.z=Mathf.Clamp(p.z,-mapExtent+10,mapExtent-10);p.y=Mathf.Clamp(tallestMapBuilding+8,35,165);return p;
        }
        private void CapturePrototypeRenderers(){prototypeRenderers=hero.GetComponentsInChildren<Renderer>(true);}
        private GameObject SpawnVisual(GameObject prefab,Transform owner)
        {
            if(prefab==null)return null;
            var obj=Instantiate(prefab,owner,false);
            obj.transform.localPosition=Vector3.zero;obj.transform.localRotation=Quaternion.identity;
            foreach(var c in obj.GetComponentsInChildren<Collider>(true))c.enabled=false;
            foreach(var rb in obj.GetComponentsInChildren<Rigidbody>(true)){rb.isKinematic=true;rb.detectCollisions=false;}
            foreach(var a in obj.GetComponentsInChildren<Animator>(true))a.applyRootMotion=false;
            var skinned=obj.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool measured=false;Bounds b=new Bounds();
            foreach(var r in skinned)
            {
                if(r.sharedMesh==null)continue;
                var bounds=r.sharedMesh.bounds;
                for(int i=0;i<8;i++)
                {
                    var local=bounds.center+Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    var v=owner.InverseTransformPoint(r.transform.TransformPoint(local));
                    if(!measured){b=new Bounds(v,Vector3.zero);measured=true;}else b.Encapsulate(v);
                }
                r.updateWhenOffscreen=false;
            }
            if(!measured||!float.IsFinite(b.size.y)||b.size.y<.001f){Destroy(obj);return null;}
            float factor=1.9f/b.size.y;
            obj.transform.localScale*=factor;
            obj.transform.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z)*factor;
            foreach(var a in obj.GetComponentsInChildren<Animator>(true))a.cullingMode=AnimatorCullingMode.CullUpdateTransforms;
            // GLB source is one skinned character. Do not let imported static rig helpers obscure it.
            if(prefab.name!="LicensedHero")foreach(var r in obj.GetComponentsInChildren<MeshRenderer>(true))r.enabled=false;
            Debug.Log("Character normalized "+prefab.name+" from "+b.size+" to 1.9m");
            return obj;
        }
        private void LoadHumanVisual()
        {
            if(!preferImportedHumanoids)return;
            string key=heroPrefabOverride!=null?"override":"Hero"+costume;
            if(costume==0&&heroPrefabOverride==null&&Resources.Load<GameObject>("RealWorld/LicensedHero")!=null)key="LicensedHero";
            var prefab=heroPrefabOverride!=null?heroPrefabOverride:Resources.Load<GameObject>("RealWorld/"+key);
            if(prefab==null){key="Hero";prefab=Resources.Load<GameObject>("RealWorld/Hero");}
            if(key==loadedHeroKey&&importedHero!=null)return;
            if(prefab==null)return;
            var candidate=SpawnVisual(prefab,hero);if(candidate==null)return;
            if(importedHero!=null)Destroy(importedHero);capeSimulation=null;flightPoseBlend=0;importedHero=candidate;loadedHeroKey=key;
            foreach(var r in prototypeRenderers)if(r!=null)r.enabled=false;
            if(key!="LicensedHero")ApplyImportedPalette();heroAnimator=importedHero.GetComponentInChildren<Animator>();animationParams.Clear();
            if(heroAnimator!=null && loadedHeroKey!="LicensedHero")BuildHeroCostume(heroAnimator);
            heroRestPosition=importedHero.transform.localPosition;
            heroRestRotation=importedHero.transform.localRotation;
            if(heroAnimator!=null&&heroAnimator.runtimeAnimatorController!=null)foreach(var a in heroAnimator.parameters)animationParams[a.name]=a.type;
        }
        private readonly Dictionary<int,Animator> enemyAnimators=new Dictionary<int,Animator>();
        private void AnimateEnemy(GameObject enemy,bool moving,bool attack)
        {
            if(!enemyAnimators.TryGetValue(enemy.GetInstanceID(),out var a)||a==null||a.runtimeAnimatorController==null)return;
            foreach(var p in a.parameters){if(p.name=="Speed"&&p.type==AnimatorControllerParameterType.Float)a.SetFloat(p.name,moving ? .7f : 0);if(p.name=="Attacking"&&p.type==AnimatorControllerParameterType.Bool)a.SetBool(p.name,attack);}
        }
        private void ApplyImportedPalette()
        {
            if(importedHero==null)return;
            var palette=Suits[costume];
            foreach(var r in importedHero.GetComponentsInChildren<Renderer>())
            {
                var mats=r.sharedMaterials;
                for(int i=0;i<mats.Length;i++)
                {
                    var m=mats[i];if(m==null)continue;
                    string n=m.name.ToLowerInvariant();
                    if(n.Contains("skin")||n.Contains("hair")||n.Contains("eye")||n.Contains("teeth")||n.Contains("body"))continue;
                    if(!(n.Contains("shirt")||n.Contains("trouser")||n.Contains("outfit")||n.Contains("cloth")||n.Contains("jacket")||n.Contains("pants")||n.Contains("suit")||n.Contains("tank_top")||n.Contains("cargo")||n.Contains("uniform")||n.Contains("armor")||n.Contains("fatigue")||n.Contains("vest")))continue;
                    var block=new MaterialPropertyBlock();r.GetPropertyBlock(block,i);var tint=n.Contains("pants")||n.Contains("trouser")?Color.Lerp(palette,Color.black,.35f):palette; if(m.HasProperty("_BaseColor"))block.SetColor("_BaseColor",tint);if(m.HasProperty("_Color"))block.SetColor("_Color",tint);if(m.HasProperty("_MainTex"))ApplySuitFabric(block);r.SetPropertyBlock(block,i);
                }
            }
        }
        private bool TryBuildImportedEnemy(Transform owner)
        {
            if(!preferImportedHumanoids)return false;
            var p=enemyPrefabOverride!=null?enemyPrefabOverride:Resources.Load<GameObject>("RealWorld/Enemy");
            var v=SpawnVisual(p,owner);if(v==null)return false;
            enemyAnimators[owner.gameObject.GetInstanceID()]=v.GetComponentInChildren<Animator>();return true;
        }
        private void AnimateHuman(float speed,bool boost)
        {
            if(heroAnimator==null||heroAnimator.runtimeAnimatorController==null)return;
            if(animationParams.TryGetValue("Speed",out var speedType)&&speedType==AnimatorControllerParameterType.Float)heroAnimator.SetFloat("Speed",speed*(boost?1.75f:1));
            var planar=new Vector3(motor.velocity.x,0,motor.velocity.z).magnitude;
            // Hysteresis prevents a flickering flight pose around the transition threshold.
            cruisePose=flying&&(cruisePose?planar>3f:planar>5f);
            SetHumanBool("Flying",false);
            SetHumanBool("Hovering",flying);
            if(flying&&animationParams.ContainsKey("Speed"))heroAnimator.SetFloat("Speed",0f);
            SetHumanBool("Grounded",!flying&&motor.isGrounded);SetHumanBool("Attacking",attackAnim>0);
            UpdateHeroPresentation(planar,boost);
        }
        private void SetHumanBool(string name,bool value){if(animationParams.TryGetValue(name,out var t)&&t==AnimatorControllerParameterType.Bool)heroAnimator.SetBool(name,value);}
    }
}
