using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OverPeak.World
{
    // The original four furnished rooms and their damaged variants, fitted inside
    // real NYC footprints. A room is created only after its actual facade opens.
    public sealed class CityRecoveredRoom : MonoBehaviour
    {
        [Serializable] sealed class Pack {public int version;public Variant[] rooms;}
        [Serializable] sealed class Variant {public Data intact,damaged;public int depth;public SourceBox[] boxes;}
        [Serializable] sealed class SourceBox {public int id;public float[] center,size;}
        [Serializable] sealed class Data {public int id;public string name;public float[] positions,normals,uv;public int[] tri;}
        static Pack pack;static readonly Mesh[,] cache=new Mesh[4,2];static Material[] palette;static bool failed;
        static readonly int[,] expected={{498,473},{515,351},{232,190},{365,472}};
        MeshFilter filter;MeshRenderer renderer;readonly List<Collider> solids=new List<Collider>();readonly List<MeshRenderer> jambs=new List<MeshRenderer>();int variant;float health=65;
        public bool Damaged{get;private set;}
        public static int RecoveredVariantCount=>pack?.rooms?.Length??0;
        public static int ActiveRooms{get;private set;}
        void OnEnable()=>ActiveRooms++;
        void OnDisable()=>ActiveRooms=Mathf.Max(0,ActiveRooms-1);
        static bool Load()
        {
            if(failed)return false;if(pack!=null)return true;
            try
            {
                var asset=Resources.Load<TextAsset>("RecoveredDestruction/Rooms");if(!asset)throw new InvalidOperationException("Original room asset pack missing");
                using(var source=new MemoryStream(asset.bytes))using(var zip=new GZipStream(source,CompressionMode.Decompress))using(var reader=new StreamReader(zip))
                    pack=JsonUtility.FromJson<Pack>(reader.ReadToEnd());
                if(pack.version!=1||pack.rooms.Length!=4)throw new InvalidOperationException("Unexpected room pack");
                for(int i=0;i<4;i++)if(pack.rooms[i].intact.id!=expected[i,0]||pack.rooms[i].damaged.id!=expected[i,1]||pack.rooms[i].boxes==null||pack.rooms[i].boxes.Length!=4)throw new InvalidOperationException("Unexpected room geometry");
                var shader=Shader.Find("Standard");if(!shader)throw new InvalidOperationException("Room shader unavailable");
                palette=new Material[5];Color[] colors={new Color(.62f,.58f,.50f),new Color(.37f,.39f,.41f),new Color(.80f,.76f,.68f),new Color(.30f,.22f,.16f),new Color(.48f,.43f,.35f)};
                for(int i=0;i<palette.Length;i++)
                {
                    var mat=palette[i]=new Material(shader){name="Room surface "+i,color=colors[i]};
                    mat.SetFloat("_Metallic",i==1?.18f:0);mat.SetFloat("_Glossiness",i==1?.60f:.14f);
                    // Baked original material had no bound textures. Preserve original
                    // geometry/UV, use a restrained indoor palette and existing city probe.
                    mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",colors[i]*.11f);
                }
                Debug.Log("PeakRoom: recovered 4 intact + 4 destroyed original furnished room meshes");return true;
            }
            catch(Exception e){Debug.LogWarning("PeakRoom: "+e.Message);failed=true;pack=null;return false;}
        }
        static Mesh MeshFor(int v,bool damaged)
        {
            int phase=damaged?1:0;if(cache[v,phase])return cache[v,phase];var d=damaged?pack.rooms[v].damaged:pack.rooms[v].intact;
            int count=d.positions.Length/3;if(count<3||count>8000||d.normals.Length!=count*3||d.uv.Length!=count*2||d.tri.Length%3!=0)throw new InvalidOperationException("Invalid recovered room mesh");
            var vertices=new Vector3[count];var normals=new Vector3[count];var uv=new Vector2[count];
            for(int i=0;i<count;i++){int k=i*3;vertices[i]=new Vector3(d.positions[k],d.positions[k+1],d.positions[k+2]);normals[i]=new Vector3(d.normals[k],d.normals[k+1],d.normals[k+2]);uv[i]=new Vector2(d.uv[i*2],d.uv[i*2+1]);}
            var groups=new List<int>[5];for(int i=0;i<5;i++)groups[i]=new List<int>();
            float depth=pack.rooms[v].depth*.5f;
            for(int i=0;i<d.tri.Length;i+=3)
            {
                int a=d.tri[i],b=d.tri[i+1],c=d.tri[i+2];if(a<0||b<0||c<0||a>=count||b>=count||c>=count)throw new InvalidOperationException("Invalid room index");
                var p=(vertices[a]+vertices[b]+vertices[c])/3;var n=(normals[a]+normals[b]+normals[c]).normalized;
                int surface=p.y<-1.83f&&Mathf.Abs(n.y)>.7f?1:p.y>1.83f&&Mathf.Abs(n.y)>.7f?2:Mathf.Abs(p.x)>3.75f||Mathf.Abs(p.z)>depth-.25f?0:p.y<-.55f?3:4;
                groups[surface].Add(a);groups[surface].Add(b);groups[surface].Add(c);
            }
            var m=new Mesh{name="Recovered "+d.name,vertices=vertices,normals=normals,uv=uv,subMeshCount=5};
            for(int i=0;i<groups.Length;i++)m.SetTriangles(groups[i],i,false);
            m.RecalculateBounds();return cache[v,phase]=m;
        }
        public static CityRecoveredRoom Create(Transform section,int variant,float width,float depth,float height,Vector3 normal)
        {
            if(variant<0||variant>3||!Load())return null;
            GameObject go=null;
            try
            {
                go=new GameObject("Recovered accessible room "+(variant+1));go.transform.SetParent(section,false);
                go.transform.SetPositionAndRotation(section.position-normal*(depth*.5f+.13f)+Vector3.up*.015f,Quaternion.LookRotation(normal,Vector3.up));
                go.transform.localScale=new Vector3(width/8,height/4,depth/pack.rooms[variant].depth);
                var room=go.AddComponent<CityRecoveredRoom>();room.variant=variant;
                room.filter=go.AddComponent<MeshFilter>();room.filter.sharedMesh=MeshFor(variant,false);
                room.renderer=go.AddComponent<MeshRenderer>();room.renderer.sharedMaterials=palette;room.renderer.shadowCastingMode=ShadowCastingMode.Off;
                room.renderer.reflectionProbeUsage=ReflectionProbeUsage.Simple;
                float z=pack.rooms[variant].depth*.5f;
                // Original RoomCollision has floor, ceiling and both long side
                // boxes. We adapt their dimensions and keep the exposed opening clear.
                foreach(var box in pack.rooms[variant].boxes)
                {
                    if(box.center.Length!=3||box.size.Length!=3)throw new InvalidOperationException("Invalid recovered room collision");
                    room.Solid(new Vector3(box.center[0],box.center[1],box.center[2]),new Vector3(box.size[0],box.size[1],box.size[2]));
                }
                room.Solid(new Vector3(0,0,-z),new Vector3(8,4,.2f));
                // Close the remaining front from the interior side (the real city
                // facade remains outside). Two jambs leave the full 2.4 m entrance.
                float door=2.4f/(width/8),side=(8-door)*.5f;
                if(side>.05f)for(int i=-1;i<=1;i+=2)room.Jamb(new Vector3(i*(door+side)*.5f,0,z),new Vector3(side,4,.20f));
                return room;
            }
            catch(Exception e){Debug.LogWarning("PeakRoom: "+e.Message);if(go)Destroy(go);return null;}
        }
        void Solid(Vector3 center,Vector3 size){var box=gameObject.AddComponent<BoxCollider>();box.center=center;box.size=size;solids.Add(box);}
        void Jamb(Vector3 center,Vector3 size)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name="Interior entrance jamb";go.transform.SetParent(transform,false);go.transform.localPosition=center;go.transform.localScale=size;
            var r=go.GetComponent<MeshRenderer>();r.sharedMaterial=palette[0];r.shadowCastingMode=ShadowCastingMode.Off;jambs.Add(r);solids.Add(go.GetComponent<Collider>());
        }
        public void SetNear(bool value){foreach(var c in solids)if(c)c.enabled=value;}
        public void SetVisible(bool value){if(renderer)renderer.enabled=value;foreach(var r in jambs)if(r)r.enabled=value;}
        public bool Impact(float damage,Vector3 point,Vector3 direction)
        {
            if(Damaged)return false;health-=damage;if(health>0){CityGame.Instance?.IncidentFx?.Burst(point,false);return true;}
            try{filter.sharedMesh=MeshFor(variant,true);Damaged=true;CityGame.Instance?.IncidentFx?.ShatterStructure(point,direction,false);return true;}
            catch(Exception e){Debug.LogWarning("PeakRoom: "+e.Message);return false;}
        }
    }
}
