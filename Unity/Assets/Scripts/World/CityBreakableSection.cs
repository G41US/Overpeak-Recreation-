using UnityEngine;
using System.Collections.Generic;

namespace OverPeak.World
{
    // Each section replaces a bounded piece of the actual streamed wall/bridge collision and visible mesh.
    // The tile owns it; unloading the tile disposes its mesh and repairs the section on re-stream.
    public sealed class CityBreakableSection : MonoBehaviour
    {
        public enum Kind { Facade, BridgeGuardrail, StreetLamp }
        public const int LampsPerTile=6;
        static readonly HashSet<Vector3Int> brokenLamps=new HashSet<Vector3Int>();
        static Vector3Int LampKey(Vector3 p)=>new Vector3Int(Mathf.RoundToInt(p.x*10),Mathf.RoundToInt(p.y*10),Mathf.RoundToInt(p.z*10));
        public static bool IsLampBroken(Vector3 p)=>brokenLamps.Contains(LampKey(p));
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
        BoxCollider shape,armShape;MeshRenderer visual,lens,mark;Mesh mesh,lensMesh,markMesh;Material concreteMaterial;
        public int DamageStage{get;private set;}
        public Vector3 LampFoot=>Type==Kind.StreetLamp&&transform.parent?transform.parent.TransformPoint(stored.left):transform.position;
        public Vector3 LampLight=>Type==Kind.StreetLamp&&transform.parent?transform.parent.TransformPoint(stored.left+Vector3.up*(stored.height-.115f)-(stored.right-stored.left).normalized*stored.thickness):transform.position;
        public bool LampLit=>Type==Kind.StreetLamp&&lens&&lens.enabled&&!Broken;
        bool near,shown;float lastHit=-10;Spec stored;CityRecoveredRoom interior;
        public bool HasRoom=>interior;public bool RoomDamaged=>interior&&interior.Damaged;public bool CanOpenRoom=>Type==Kind.Facade&&stored.room>=0&&stored.roomWidth>0;
        public Vector3 RoomEntry=>transform.position-SurfaceNormal*.8f-Vector3.up*stored.height*.5f;
        public const int Layer=1;const float SeenFrom=600; // one draw call each, and a few pixels wide beyond this
        static readonly CityMeshBuffer scratch=new CityMeshBuffer(); // main thread only
        public static void LimitView(Camera camera){var far=new float[32];far[Layer]=SeenFrom;camera.layerCullDistances=far;}
        public static CityBreakableSection Create(Transform tile,Spec spec,Material city,Material concrete)
        {
            var go=new GameObject(spec.kind==Kind.Facade?"Breakable storefront section":spec.kind==Kind.StreetLamp?"Breakable street light":"Breakable bridge guardrail");
            go.layer=spec.kind==Kind.StreetLamp?0:Layer;go.transform.SetParent(tile,false);
            var section=go.AddComponent<CityBreakableSection>();section.Type=spec.kind;section.stored=spec;
            section.Health=spec.kind==Kind.Facade?85:spec.kind==Kind.StreetLamp?55:110;section.concreteMaterial=concrete;
            if(spec.kind==Kind.StreetLamp){section.BuildLamp(tile,spec);return section;}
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
        void BuildLamp(Transform tile,Spec spec)
        {
            Vector3 right=(spec.right-spec.left).normalized,dir=Vector3.Cross(Vector3.up,right);
            SurfaceNormal=tile.TransformDirection(right);float h=spec.height,arm=spec.thickness;
            transform.localPosition=spec.left+Vector3.up*h*.5f;Vector3 foot=Vector3.down*h*.5f,tip=foot+Vector3.up*(h+.25f)-right*arm;
            var axis=new Vector2(right.x,right.z);var side=new Vector2(dir.x,dir.z);
            var b=scratch;b.Clear();b.Plain(spec.tint);
            b.Post(0,foot,.13f,.07f,h,5,false);b.Box(0,foot,side,.2f,.2f,.55f,.8f,.8f);
            b.Box(0,foot+Vector3.up*h-right*(arm*.5f),axis,arm*.5f,.045f,.10f);b.Box(0,tip-Vector3.up*.2f,axis,.42f,.16f,.14f,.8f,.7f);
            b.Seal();mesh=CityUpload.Mesh(b,"Street light pole");gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;visual=gameObject.AddComponent<MeshRenderer>();visual.sharedMaterial=concreteMaterial;
            // Separately switchable emissive shade: once shattered its near light disappears too.
            b.Clear();b.Plain(new Color32(255,232,196,255));Vector3 x=right*.34f,z=dir*.13f,c=tip-Vector3.up*.215f;
            b.Quad(0,c-x+z,c-x-z,c+x-z,c+x+z,CityMeshBuffer.Down);
            Vector3 top=tip+Vector3.up*.03f;b.Quad(0,top-x+z,top+x+z,top+x-z,top-x-z,CityMeshBuffer.Up);
            b.Seal();lensMesh=CityUpload.Mesh(b,"Street light lens");var lg=new GameObject("Lamp glass");lg.layer=gameObject.layer;lg.transform.SetParent(transform,false);lg.AddComponent<MeshFilter>().sharedMesh=lensMesh;lens=lg.AddComponent<MeshRenderer>();lens.sharedMaterial=concreteMaterial;
            shape=gameObject.AddComponent<BoxCollider>();shape.center=foot+Vector3.up*h*.5f;shape.size=new Vector3(.29f,h,.29f);shape.enabled=false;
            var armObject=new GameObject("Lamp arm collider");armObject.transform.SetParent(transform,false);armObject.transform.localPosition=foot+Vector3.up*(h+.12f)-right*(arm*.5f);armObject.transform.localRotation=Quaternion.LookRotation(right,Vector3.up);
            armShape=armObject.AddComponent<BoxCollider>();armShape.size=new Vector3(.34f,.32f,arm+.76f);armShape.enabled=false;
        }
        // Staged contact marks lie on the actual local surface, not a world-space explosion sprite.
        void MarkFracture(Vector3 point,Vector3 direction,int stage)
        {
            if(Type==Kind.StreetLamp)return;
            var normal=transform.InverseTransformDirection(SurfaceNormal).normalized;
            var tangent=(stored.right-stored.left).normalized;
            float width=Vector3.Distance(stored.left,stored.right),height=stored.height;
            var local=transform.InverseTransformPoint(point);float x=Mathf.Clamp(Vector3.Dot(local,tangent),-width*.45f,width*.45f),y=Mathf.Clamp(local.y,-height*.43f,height*.43f);
            float side=Vector3.Dot(direction,SurfaceNormal)>0?-1:1;
            Vector3 center=tangent*x+Vector3.up*y+normal*(side*.035f+(Type==Kind.BridgeGuardrail&&side<0?-stored.thickness:0));
            if(markMesh)CityBackdrop.Dispose(markMesh);
            var b=scratch;b.Clear();b.Plain(new Color32(41,37,34,70));
            float size=Mathf.Min(stage==2?.72f:.40f,Mathf.Min(width,height)*.22f);
            // Seven deterministic jagged crack branches, each with two strips and a broken edge.
            void Strip(Vector3 a,Vector3 c,float w)
            {
                var d=Vector3.Cross(normal,c-a).normalized*w;if(d.sqrMagnitude<.0000001f)return;
                b.Face(0,a-d,a+d,c+d,c-d);b.Face(0,a+d,a-d,c-d,c+d);
            }
            for(int i=0;i<7;i++)
            {
                float a=6.28318f*i/7+.08f;Vector3 reach=tangent*Mathf.Cos(a)+Vector3.up*Mathf.Sin(a);
                Vector3 mid=center+reach*size*.53f+tangent*Mathf.Sin(a*3)*size*.17f;
                Vector3 tip=center+reach*size*(.72f+.2f*Mathf.Cos(i*2));
                Strip(center,mid,.011f+stage*.002f);Strip(mid,tip,.007f+stage*.002f);
            }
            b.Seal();markMesh=CityUpload.Mesh(b,"Impact cracks");
            if(!mark){var g=new GameObject("Localized surface cracks");g.layer=Layer;g.transform.SetParent(transform,false);g.AddComponent<MeshFilter>();mark=g.AddComponent<MeshRenderer>();mark.sharedMaterial=concreteMaterial;}
            mark.GetComponent<MeshFilter>().sharedMesh=markMesh;mark.enabled=shown;
        }
        void OnEnable(){LiveCount++;}
        void OnDisable(){LiveCount=Mathf.Max(0,LiveCount-1);if(Type==Kind.StreetLamp&&Broken)brokenLamps.Remove(LampKey(LampLight));}
        void OnDestroy(){if(mesh)CityBackdrop.Dispose(mesh);if(lensMesh)CityBackdrop.Dispose(lensMesh);if(markMesh)CityBackdrop.Dispose(markMesh);}
        public void SetVisible(bool value){shown=value;if(visual)visual.enabled=value&&(!Broken||Type==Kind.StreetLamp);if(lens)lens.enabled=value&&!Broken;if(mark)mark.enabled=value&&!Broken;if(interior)interior.SetVisible(value);}
        public void SetNear(bool value){near=value;if(shape)shape.enabled=value&&!Broken;if(armShape)armShape.enabled=value&&!Broken;if(interior)interior.SetNear(value);}
        public void Hit(float amount)=>Impact(amount,transform.position,Vector3.up);
        public bool Impact(float damage,Vector3 point,Vector3 direction)
        {
            if(!near||damage<=0||(float.IsNaN(damage)||float.IsInfinity(damage))||Time.time<lastHit+.075f)return false;
            lastHit=Time.time;if(Broken)return interior&&interior.Impact(damage,point,direction);Health=Mathf.Max(0,Health-damage);
            var fx=CityGame.Instance?.IncidentFx;
            if(Health>0)
            {
                float maximum=Type==Kind.Facade?85:Type==Kind.StreetLamp?55:110;
                int stage=Health<maximum*.35f?2:Health<maximum*.8f?1:0;
                if(stage>DamageStage)
                {
                    DamageStage=stage;MarkFracture(point,direction,stage);
                    if(Type==Kind.StreetLamp)fx?.PanelImpact(point,direction,stage==2);
                    else fx?.StructureChip(point,direction,Type==Kind.Facade&&stage==1&&(stored.flags&CityMesher.Shopfront)!=0);
                }
                else fx?.Burst(point,false);return true;
            }
            DamageStage=3;Broken=true;BrokenCount++;SetNear(near);
            if(mark)mark.enabled=false;
            if(Type==Kind.StreetLamp)
            {
                var foot=LampFoot;var tip=LampLight;brokenLamps.Add(LampKey(tip));
                // Remove this lamp's local real-time illumination immediately; refresh passes
                // also filter this key until that near tile unloads.
                CityGame.Instance?.City?.LampSpots.RemoveAll(p=>LampKey(p)==LampKey(tip));
                CityGame.Instance?.City?.NotifyLampPoolDamage(transform.parent);
                if(lens)lens.enabled=false;
                Vector3 fall=Vector3.ProjectOnPlane(direction,Vector3.up).normalized;
                if(fall.sqrMagnitude<.1f)fall=SurfaceNormal;
                var tilt=Quaternion.FromToRotation(Vector3.up,(fall+Vector3.up*.18f).normalized);
                transform.position=foot+tilt*(transform.position-foot);transform.rotation=tilt*transform.rotation;
                fx?.ShatterLamp(foot,tip,direction);return true;
            }
            if(visual)visual.enabled=false;
            fx?.ShatterStructure(point,direction,Type==Kind.BridgeGuardrail,Type==Kind.Facade&&(stored.flags&CityMesher.Shopfront)!=0);
            if(CanOpenRoom)
            {
                interior=CityRecoveredRoom.Create(transform,stored.room,stored.roomWidth,stored.roomDepth,stored.height,SurfaceNormal);
                if(interior){interior.SetVisible(shown);interior.SetNear(near);}
            }
            return true;
        }
    }
}
