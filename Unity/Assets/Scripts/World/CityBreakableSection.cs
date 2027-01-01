using UnityEngine;

namespace OverPeak.World
{
    // Each section replaces a bounded piece of the actual streamed wall/bridge collision and visible mesh.
    // The tile owns it; unloading the tile disposes its mesh and repairs the section on re-stream.
    public sealed class CityBreakableSection : MonoBehaviour
    {
        public enum Kind { Facade, BridgeGuardrail }
        public struct Spec
        {
            public Kind kind;
            public Vector3 left,right;
            public float height,thickness,wallU,wallLength,eave,floor;
            public Color32 tint;
            public int style,flags,room; public float roomWidth,roomDepth;
        }
        public Kind Type {get; private set;}
        public bool Broken {get; private set;}
        public bool CollisionEnabled => shape && shape.enabled;
        public float Health {get; private set;}
        public Vector3 SurfaceNormal {get; private set;}
        public static int LiveCount {get; private set;}
        public static int BrokenCount {get; private set;}
        BoxCollider shape;MeshRenderer visual;Mesh mesh;
        bool near,shown;float lastHit=-10;Spec stored;CityRecoveredRoom interior;
        public bool HasRoom=>interior;public bool RoomDamaged=>interior&&interior.Damaged;public bool CanOpenRoom=>Type==Kind.Facade&&stored.room>=0&&stored.roomWidth>0;
        public Vector3 RoomEntry=>transform.position-SurfaceNormal*.8f-Vector3.up*stored.height*.5f;
        public const int Layer=1;const float SeenFrom=600; // one draw call each, and a few pixels wide beyond this
        static readonly CityMeshBuffer scratch=new CityMeshBuffer(); // main thread only
        public static void LimitView(Camera camera){var far=new float[32];far[Layer]=SeenFrom;camera.layerCullDistances=far;}
        public static CityBreakableSection Create(Transform tile,Spec spec,Material city,Material concrete)
        {
            var go=new GameObject(spec.kind==Kind.Facade?"Breakable storefront section":"Breakable bridge guardrail");
            go.layer=Layer;go.transform.SetParent(tile,false);
            var section=go.AddComponent<CityBreakableSection>();section.Type=spec.kind;section.stored=spec;
            section.Health=spec.kind==Kind.Facade?85:110;
            var direction=(spec.right-spec.left).normalized;
            Vector3 normal=Vector3.Cross(Vector3.up,direction).normalized;section.SurfaceNormal=tile.TransformDirection(normal);
            var bottom=(spec.left+spec.right)*.5f;
            go.transform.localPosition=bottom+Vector3.up*spec.height*.5f;
            // Geometry remains in tile-space relative to the section origin and uses the city's exact atlas shader.
            var b=scratch;b.Clear();Vector3 l=spec.left-go.transform.localPosition,r=spec.right-go.transform.localPosition,up=Vector3.up*spec.height;
            if(spec.kind==Kind.Facade)
            {
                b.Surface(spec.tint,spec.wallLength,spec.eave,spec.floor,spec.style,spec.flags);
                float w=Vector3.Distance(spec.left,spec.right);
                b.Quad(0,l,l+up,r+up,r,CityMeshBuffer.Normal(normal.x,0,normal.z),spec.wallU,spec.left.y,spec.wallU+w,spec.left.y+spec.height);
                b.Quad(0,r,r+up,l+up,l,CityMeshBuffer.Normal(-normal.x,0,-normal.z),spec.wallU+w,spec.left.y,spec.wallU,spec.left.y+spec.height);
            }
            else
            {
                b.Plain(spec.tint);var inside=-normal*spec.thickness;
                b.Face(0,l,l+up,r+up,r);b.Face(0,r+inside,r+inside+up,l+inside+up,l+inside);
                b.Face(0,l+up,l+up+inside,r+up+inside,r+up);
                b.Face(0,l+inside,l+inside+up,l+up,l);b.Face(0,r,r+up,r+inside+up,r+inside);
            }
            b.Seal();section.mesh=CityUpload.Mesh(b,go.name);
            go.AddComponent<MeshFilter>().sharedMesh=section.mesh;section.visual=go.AddComponent<MeshRenderer>();section.visual.sharedMaterial=spec.kind==Kind.Facade?city:concrete;
            // Box child tracks the section's orientation; unlike the streamed city collider this is independently removable.
            var collision=new GameObject("Section collider");collision.transform.SetParent(go.transform,false);
            collision.transform.localRotation=Quaternion.LookRotation(normal,Vector3.up);
            float width=Vector3.Distance(spec.left,spec.right);
            section.shape=collision.AddComponent<BoxCollider>();section.shape.size=new Vector3(width,spec.height+Mathf.Abs(spec.left.y-spec.right.y),spec.thickness);
            if(spec.kind==Kind.BridgeGuardrail)collision.transform.localPosition=-normal*spec.thickness*.5f;
            section.shape.enabled=false;return section;
        }
        void OnEnable(){LiveCount++;}
        void OnDisable(){LiveCount=Mathf.Max(0,LiveCount-1);}
        void OnDestroy(){if(mesh)CityBackdrop.Dispose(mesh);}
        public void SetVisible(bool value){shown=value;if(visual)visual.enabled=value&&!Broken;if(interior)interior.SetVisible(value);}
        public void SetNear(bool value){near=value;if(shape)shape.enabled=value&&!Broken;if(interior)interior.SetNear(value);}
        public void Hit(float amount)=>Impact(amount,transform.position,Vector3.up);
        public bool Impact(float damage,Vector3 point,Vector3 direction)
        {
            if(!near||damage<=0||(float.IsNaN(damage)||float.IsInfinity(damage))||Time.time<lastHit+.075f)return false;
            lastHit=Time.time;if(Broken)return interior&&interior.Impact(damage,point,direction);Health=Mathf.Max(0,Health-damage);
            var fx=CityGame.Instance?.IncidentFx;
            if(Health>0){fx?.Burst(point,false);return true;}
            Broken=true;BrokenCount++;if(shape)shape.enabled=false;if(visual)visual.enabled=false;
            fx?.ShatterStructure(point,direction,Type==Kind.BridgeGuardrail);
            if(CanOpenRoom)
            {
                interior=CityRecoveredRoom.Create(transform,stored.room,stored.roomWidth,stored.roomDepth,stored.height,SurfaceNormal);
                if(interior){interior.SetVisible(shown);interior.SetNear(near);}
            }
            return true;
        }
    }
}
