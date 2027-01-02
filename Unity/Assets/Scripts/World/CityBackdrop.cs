using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace OverPeak.World
{
    // Always loaded: low land of the whole city, the water, the landmarks and the safety floor.
    internal sealed class CityBackdrop
    {
        public sealed class Landmark
        {
            public string name; public Vector3 position; public float radius;
            public MeshRenderer near,far; public Mesh nearMesh,farMesh;
            public Vector3[] solid; public int[] solidIndices; public MeshCollider collider; public Mesh colliderMesh; public bool queued,ready;
        }
        public readonly List<Landmark> landmarks=new List<Landmark>();
        private readonly Transform root,water,floor; private readonly List<Mesh> meshes=new List<Mesh>();
        private const float WaterStep=CityPack.TileSize,WaterLevel=-1.5f;
        // The same real land triangles used for rendered geometry, spatially indexed
        // for near-river effects where the fine terrain grid has no resident cell.
        private struct LandTri {public Vector2 a,b,c;}
        private readonly List<LandTri> landTriangles=new List<LandTri>();
        private readonly Dictionary<Vector2Int,List<int>> landIndex=new Dictionary<Vector2Int,List<int>>();
        private readonly List<int> largeLandTriangles=new List<int>();
        private Vector2 landMin=new Vector2(float.MaxValue,float.MaxValue),landMax=new Vector2(float.MinValue,float.MinValue);

        public CityBackdrop(Transform parent,CityMaterials materials,byte[] land,byte[] marks)
        {
            root=new GameObject("City backdrop").transform;root.SetParent(parent,false);
            var slab=new GameObject("Safety floor").AddComponent<BoxCollider>();slab.size=new Vector3(4096,2,4096);floor=slab.transform;floor.SetParent(root,false);floor.position=new Vector3(0,-1,0);
            // Far away the depth buffer cannot tell the sea from land one metre above it. So the sea comes after everything solid
            // and the sky, pushed to the far plane: it fills only the pixels where nothing else was drawn.
            var sea=new Material(materials.water){renderQueue=2501};sea.SetFloat("_Back",1e8f);water=BuildWater(sea).transform;
            try{if(land!=null&&land.Length>0)ReadLand(land,materials);}catch(Exception e){Debug.LogWarning("City land skipped: "+e.Message);}
            try{if(marks!=null&&marks.Length>0)ReadLandmarks(marks,materials);}catch(Exception e){Debug.LogWarning("City landmarks stopped after "+landmarks.Count+": "+e.Message);}
        }

        public void Follow(Vector3 hero,Vector3 camera,float nearRange)
        {
            // Whole steps keep world-space water textures from swimming.
            var w=new Vector3(Mathf.Round(camera.x/WaterStep)*WaterStep,WaterLevel,Mathf.Round(camera.z/WaterStep)*WaterStep);if(water.position!=w)water.position=w;
            var d=floor.position-hero;if(d.x*d.x+d.z*d.z>700*700)floor.position=new Vector3(hero.x,-1,hero.z);
            for(int i=0;i<landmarks.Count;i++)
            {
                var l=landmarks[i];bool close=(l.position-camera).magnitude<l.radius+nearRange;
                if(l.near!=null&&l.near.enabled!=close)l.near.enabled=close;
                if(l.far!=null&&l.far.enabled==close)l.far.enabled=!close;
            }
        }

        public void Destroy(){foreach(var m in meshes)Dispose(m);meshes.Clear();Dispose(root.gameObject);}
        internal static void Dispose(UnityEngine.Object o){if(o==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(o);else UnityEngine.Object.DestroyImmediate(o);}

        private MeshRenderer View(string name,Mesh mesh,Material[] materials,Vector3 position,bool shadows)
        {
            var go=new GameObject(name);go.transform.SetParent(root,false);go.transform.position=position;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterials=materials;
            r.shadowCastingMode=shadows?ShadowCastingMode.On:ShadowCastingMode.Off;meshes.Add(mesh);return r;
        }

        private GameObject BuildWater(Material material)
        {
            // The sheet sinks slowly with distance: kilometres away the depth buffer could not tell it from the land otherwise.
            const int n=24;const float size=1024;var b=new CityMeshBuffer();b.Plain(new Color32(255,255,255,255));
            for(int z=0;z<=n;z++)for(int x=0;x<=n;x++){float px=(x-n/2)*size,pz=(z-n/2)*size;b.Vertex(px,(px*px+pz*pz)*-3e-7f,pz,CityMeshBuffer.Up,px,pz);}
            for(int z=0;z<n;z++)for(int x=0;x<n;x++){int k=z*(n+1)+x;b.Tri(0,k,k+n+1,k+n+2);b.Tri(0,k,k+n+2,k+1);}
            b.Seal();return View("Water",CityUpload.Mesh(b,"Water"),new[]{material},new Vector3(0,WaterLevel,0),false).gameObject;
        }

        private struct Reader
        {
            public byte[] b; public int i;
            public int Var(){int v=0,s=0;while(true){int c=b[i++];v|=(c&127)<<s;if(c<128)return v;s+=7;if(s>28)throw new InvalidDataException("bad varint");}}
            public int Zz(){int v=Var();return (int)((uint)v>>1)^-(v&1);}
            public float F(){float f=BitConverter.ToSingle(b,i);i+=4;return f;}
            public int Count(int bytesEach){int n=Var();if(n<0||(long)n*bytesEach>b.Length-i)throw new InvalidDataException("bad count");return n;}
        }

        private static int LandCell(float p)=>Mathf.FloorToInt(p/CityPack.TileSize);
        private void IndexLand(Vector2 a,Vector2 b,Vector2 c)
        {
            Vector2 lo=Vector2.Min(a,Vector2.Min(b,c)),hi=Vector2.Max(a,Vector2.Max(b,c));
            landMin=Vector2.Min(landMin,lo);landMax=Vector2.Max(landMax,hi);
            int n=landTriangles.Count;landTriangles.Add(new LandTri{a=a,b=b,c=c});
            int x0=LandCell(lo.x),x1=LandCell(hi.x),z0=LandCell(lo.y),z1=LandCell(hi.y);
            // Avoid huge index fan-out for the handful of long land triangles.
            if((long)(x1-x0+1)*(z1-z0+1)>64){largeLandTriangles.Add(n);return;}
            for(int x=x0;x<=x1;x++)for(int z=z0;z<=z1;z++){
                var key=new Vector2Int(x,z);if(!landIndex.TryGetValue(key,out var list))landIndex[key]=list=new List<int>();
                list.Add(n);
            }
        }
        private static float Cross(Vector2 a,Vector2 b,Vector2 p)=>(b.x-a.x)*(p.y-a.y)-(b.y-a.y)*(p.x-a.x);
        private bool ContainsLand(int n,Vector2 p)
        {
            var t=landTriangles[n];
            float a=Cross(t.a,t.b,p),b=Cross(t.b,t.c,p),c=Cross(t.c,t.a,p);
            return (a>=0&&b>=0&&c>=0)||(a<=0&&b<=0&&c<=0);
        }
        private bool LandAt(Vector2 point)
        {
            var key=new Vector2Int(LandCell(point.x),LandCell(point.y));
            if(landIndex.TryGetValue(key,out var list))foreach(int i in list)if(ContainsLand(i,point))return true;
            foreach(int i in largeLandTriangles)if(ContainsLand(i,point))return true;
            return false;
        }
        public bool IsOpenWater(Vector3 p)
        {
            if(landTriangles.Count==0||p.x<landMin.x+5||p.x>landMax.x-5||p.z<landMin.y+5||p.z>landMax.y-5)return false;
            var at=new Vector2(p.x,p.z);
            // Leave a small dry buffer at the shore: no spray through pavement.
            return !LandAt(at)&&!LandAt(at+Vector2.right*3)&&!LandAt(at-Vector2.right*3)&&!LandAt(at+Vector2.up*3)&&!LandAt(at-Vector2.up*3);
        }

        private void ReadLand(byte[] data,CityMaterials materials)
        {
            var r=new Reader{b=data};
            for(int count=r.Var();count>0;count--)
            {
                bool park=data[r.i++]==CityGroundMesh.Grass;int n=r.Count(2),x=0,z=0;var b=new CityMeshBuffer();b.Plain(new Color32(255,255,255,255));
                // Parks lie a little above the land they cover.
                var points=park?null:new Vector2[n];
                for(int i=0;i<n;i++){x+=r.Zz();z+=r.Zz();b.Vertex(x,0,z,CityMeshBuffer.Up,x,z);if(points!=null)points[i]=new Vector2(x,z);}
                for(int t=r.Count(3);t>0;t--){int p=r.Var(),q=r.Var(),s=r.Var();if(p>=n||q>=n||s>=n)throw new InvalidDataException("bad index");b.Tri(0,p,q,s);if(points!=null&&Mathf.Abs(Cross(points[p],points[q],points[s]))>.001f)IndexLand(points[p],points[q],points[s]);}
                if(b.parts[0].n==0)continue;
                b.Seal();View(park?"Land (parks)":"Land",CityUpload.Mesh(b,"Land"),new[]{park?materials.grass:materials.land},new Vector3(0,park?-.4f:-.6f,0),false);
            }
        }

        private void ReadLandmarks(byte[] data,CityMaterials materials)
        {
            if(data.Length<5||data[0]!='N'||data[1]!='Y'||data[2]!='L'||data[3]!='2')throw new InvalidDataException("not a NYL2 file");
            var r=new Reader{b=data,i=4};
            for(int count=r.Var();count>0;count--)
            {
                int length=data[r.i++];var l=new Landmark{name=System.Text.Encoding.ASCII.GetString(data,r.i,length)};r.i+=length;
                l.position=new Vector3(r.F(),r.F(),r.F());l.radius=r.F();bool collide=data[r.i++]!=0;
                for(int level=0;level<2;level++)
                {
                    var b=new CityMeshBuffer();ReadPart(ref r,b,0,false);ReadPart(ref r,b,1,true);if(b.v.n==0)continue;
                    b.Seal();var list=new List<Material>();if(b.parts[0].n>0)list.Add(materials.landmark);if(b.parts[1].n>0)list.Add(materials.city);
                    var view=View(l.name,CityUpload.Mesh(b,l.name),list.ToArray(),l.position,level==0);view.enabled=level==1;
                    if(level==1){l.far=view;continue;}
                    l.near=view;if(!collide)continue;
                    l.solid=new Vector3[b.v.n];for(int i=0;i<b.v.n;i++)l.solid[i]=b.v.a[i].position;
                    l.solidIndices=new int[b.indexCount];for(int i=0;i<b.indexCount;i++)l.solidIndices[i]=b.wide?b.index32[i]:b.index16[i];
                }
                landmarks.Add(l);
            }
        }
        private static void ReadPart(ref Reader r,CityMeshBuffer b,int part,bool city)
        {
            int n=r.Count(city?43:19),first=b.v.n;
            for(int i=0;i<n;i++)
            {
                float x=r.F(),y=r.F(),z=r.F(),u=0,v=0;b.uv1=0;
                if(city){u=r.F();v=r.F();b.uv1=CityMeshBuffer.Half(r.F())|(ulong)CityMeshBuffer.Half(r.F())<<16|(ulong)CityMeshBuffer.Half(r.F())<<32|(ulong)CityMeshBuffer.Half(r.F())<<48;}
                var d=r.b;b.color=new Color32(d[r.i],d[r.i+1],d[r.i+2],d[r.i+3]);
                uint normal=(uint)(d[r.i+4]|d[r.i+5]<<8|d[r.i+6]<<16);r.i+=7;b.Vertex(x,y,z,normal,u,v);
            }
            for(int t=r.Count(3)*3;t>0;t--){int k=r.Var();if(k>=n)throw new InvalidDataException("bad index");b.parts[part].Add(first+k);}
        }

        public void StartCollider(Landmark l)
        {
            var go=new GameObject(l.name+" collision");go.transform.SetParent(root,false);go.transform.position=l.position;l.collider=go.AddComponent<MeshCollider>();
            l.colliderMesh=CityUpload.Solid(l.solid,l.solid.Length,l.solidIndices,l.solidIndices.Length,l.name);meshes.Add(l.colliderMesh);l.solid=null;l.solidIndices=null;l.queued=true;
        }
    }

    // Main thread only: arrays into meshes.
    internal static class CityUpload
    {
        private static readonly VertexAttributeDescriptor[] Layout=
        {
            new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
            new VertexAttributeDescriptor(VertexAttribute.Normal,VertexAttributeFormat.SNorm8,4),
            new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1,VertexAttributeFormat.Float16,4),
        };
        private const MeshUpdateFlags Quick=MeshUpdateFlags.DontValidateIndices|MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontResetBoneBounds|MeshUpdateFlags.DontNotifyMeshUsers;

        // One submesh per part that has triangles, in part order.
        public static Mesh Mesh(CityMeshBuffer b,string name)
        {
            var mesh=Fill(b,name,0,b.v.n,0,b.indexCount,b.bounds);
            int used=0;for(int p=0;p<CityMeshBuffer.MaxParts;p++)if(b.parts[p].n>0)used++;
            mesh.subMeshCount=used;used=0;
            for(int p=0;p<CityMeshBuffer.MaxParts;p++)if(b.parts[p].n>0)mesh.SetSubMesh(used++,Part(b.partStart[p],b.parts[p].n,b.v.n,b.bounds),Quick);
            mesh.bounds=b.bounds;mesh.UploadMeshData(true);return mesh;
        }
        public static Mesh Slice(CityMeshBuffer b,in CityBuffers.Range r,string name)
        {
            var mesh=Fill(b,name,r.vertex,r.vertexEnd-r.vertex,r.index,r.indexEnd-r.index,r.bounds);
            mesh.subMeshCount=1;mesh.SetSubMesh(0,Part(0,r.indexEnd-r.index,r.vertexEnd-r.vertex,r.bounds),Quick);mesh.bounds=r.bounds;mesh.UploadMeshData(true);return mesh;
        }
        private static SubMeshDescriptor Part(int start,int count,int vertices,Bounds bounds)=>new SubMeshDescriptor(start,count){firstVertex=0,vertexCount=vertices,bounds=bounds};
        private static Mesh Fill(CityMeshBuffer b,string name,int v0,int vertices,int i0,int indices,Bounds bounds)
        {
            var mesh=new Mesh{name=name};
            mesh.SetVertexBufferParams(vertices,Layout);mesh.SetVertexBufferData(b.v.a,v0,0,vertices,0,Quick);
            mesh.SetIndexBufferParams(indices,b.wide?IndexFormat.UInt32:IndexFormat.UInt16);
            if(b.wide)mesh.SetIndexBufferData(b.index32,i0,0,indices,Quick);else mesh.SetIndexBufferData(b.index16,i0,0,indices,Quick);
            return mesh;
        }
        // Stays readable: physics reads the vertices when it bakes.
        public static Mesh Solid(Vector3[] v,int vertices,int[] t,int indices,string name)
        {
            var mesh=new Mesh{name=name+" solid",indexFormat=vertices>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(v,0,vertices);mesh.SetTriangles(t,0,indices,0,true);return mesh;
        }
    }
}
