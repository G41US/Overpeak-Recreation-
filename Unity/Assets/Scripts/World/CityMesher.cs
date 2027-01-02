using System;
using System.Collections.Generic;
using UnityEngine;

namespace OverPeak.World
{
    // What one job hands to the main thread. Pooled.
    public sealed class CityBuffers
    {
        // Detail job: A buildings, B ground, C distant trees. Near job: A roof trim, B street props. Skyline job: A boxes.
        public readonly CityMeshBuffer A=new CityMeshBuffer(),B=new CityMeshBuffer(),C=new CityMeshBuffer(),D=new CityMeshBuffer(),E=new CityMeshBuffer();
        public readonly CityColliderBuffer solid=new CityColliderBuffer();
        public readonly List<Vector3> lamps=new List<Vector3>();
        public struct Range { public int vertex,vertexEnd,index,indexEnd; public Bounds bounds; }
        public readonly List<Range> ranges=new List<Range>(); // skyline: one per tile
        public CityRoad[] roads;
        public readonly List<CityBreakableSection.Spec> sections=new List<CityBreakableSection.Spec>();
        public int wallCount,bridgeCount,streetFixtures,distantLampCount;
        public void Clear(){A.Clear();B.Clear();C.Clear();D.Clear();E.Clear();solid.Clear();lamps.Clear();ranges.Clear();roads=null;sections.Clear();wallCount=bridgeCount=streetFixtures=distantLampCount=0;}
    }

    // Turns tile data into vertex arrays. Pure computation; each worker owns one instance.
    // Mesh space = metres from the tile origin.
    internal sealed partial class CityMesher
    {
        // Parts of the ground mesh, of the props mesh, and of the trim mesh.
        public const int Asphalt=0,Pavement=1,Grass=2,Garden=3,Water=4,Concrete=5;
        public const int Metal=0,Trunk=1,Leaves=2,Glow=3,Markings=4,Painted=5;
        public const int Walls=0,Trim=1;
        public const int RoofStyle=32,Shopfront=4,PartyWall=8;
        public const float BlockHeight=.12f,GrassHeight=.14f;

        private CityTile tile; private CityBuffers o; private float ox,oz;
        private readonly CityRoadNet net=new CityRoadNet();
        private readonly CityTriangulator ears=new CityTriangulator();
        private readonly Func<int,int,CityTile> context;
        private readonly List<Vector2> ring=new List<Vector2>(),inner=new List<Vector2>();
        private readonly List<Vector2> walls=new List<Vector2>(); // start offset and chain length per edge
        private readonly Dictionary<long,int> edges=new Dictionary<long,int>();
        private readonly List<CityBox> boxes=new List<CityBox>();

        public CityMesher(Func<int,int,CityTile> context){this.context=context;}

        private void Begin(CityTile t,CityBuffers buffers)
        {
            tile=t;o=buffers;o.Clear();ox=t.tx*CityPack.TileSize;oz=t.tz*CityPack.TileSize;
            IndexFootprints();net.Build(t,context);
        }

        public void Detail(CityTile t,CityBuffers buffers,Func<bool> cancelled)
        {
            Begin(t,buffers);
            for(int i=0;i<t.Buildings.Length;i++){if((i&63)==0&&cancelled())return;Building(i,false);}
            Ground();Decks(false);FarTrees();if(!cancelled())DistantLamps();
            o.A.Seal();o.B.Seal();o.C.Seal();o.D.Seal();o.E.Seal();
        }

        public void Near(CityTile t,CityBuffers buffers,Func<bool> cancelled,int quality)
        {
            Begin(t,buffers);o.roads=t.Roads;
            for(int i=0;i<t.Buildings.Length;i++){if((i&63)==0&&cancelled())return;Building(i,true);}
            GroundCollision();Decks(true);Streets(quality);NearTrees(quality);
            o.A.Seal();o.B.Seal();
        }

        // ---- random and colour -------------------------------------------------------------------------------

        internal static uint Hash(int a,int b,int c)
        {
            unchecked{uint n=(uint)(a*73856093)^(uint)(b*19349663)^(uint)(c*83492791);n^=n>>13;n*=1274126177u;n^=n>>16;n*=2654435761u;return n^n>>15;}
        }
        private static float Unit(uint h,int salt){unchecked{h^=(uint)salt*0x9E3779B9u;h^=h>>15;h*=0x85EBCA6Bu;h^=h>>13;h*=0xC2B2AE35u;h^=h>>16;return (h&0xffffff)/16777216f;}}
        private static Color32 Rgb(uint hex,byte a=40)=>new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,a);
        private static Color32 Shade(Color32 c,float k)=>new Color32((byte)Mathf.Clamp(c.r*k,0,255),(byte)Mathf.Clamp(c.g*k,0,255),(byte)Mathf.Clamp(c.b*k,0,255),c.a);

        private static readonly uint[][] WallColors=
        {
            new uint[]{0x6E4A3A,0x7A5443,0x5F4036,0x8A6650},
            new uint[]{0x8C4B38,0x9A5A42,0x7A4234,0xA9785C,0xB59A7E,0x6F3B30},
            new uint[]{0xA98A6C,0xB79D80,0x9C6B52,0xC4B49A,0x8B5A45},
            new uint[]{0xD2CDC0,0xC3B9A6,0xB98F74,0xA8A49A,0xDAD6CC},
            new uint[]{0x9AA3AA,0x7E8A94,0xB4BBC0},
            new uint[]{0xBDB5A4,0xA9A294,0xCBC4B4,0x8F9295},
            new uint[]{0xD8D0BE,0xC9C4B8,0xA7AFAE,0xB9A58C,0xE2DDD0},
            new uint[]{0x8A5040,0x9B6650,0x77706A,0xA08F7C},
            new uint[]{0x93523F,0xA4684E,0xB3815F,0x7E4A3C,0xC2A180},
            new uint[]{0xE4E0D4,0xC8CFD2,0xB9C4B2,0xD9CDB0,0xA8B4BC,0xEFEDE6,0xB58F7A},
            new uint[]{0x8D8A84,0xA39C90,0x9A6250,0xB8B2A6},
            new uint[]{0xCFC6B2,0xD8D0BF,0xC2B8A3},
            new uint[]{0x96523D,0x8A4A38,0xA3604A},
            new uint[]{0x3A322B,0x2C2A28,0x4A4038},
            new uint[]{0xC9C0AE,0xB7AFA2,0xA5674F,0xD5D0C6},
            new uint[]{0xA7A39A,0xB5B0A6,0x989590},
        };
        private static readonly float[] FloorHeights={3.4f,3f,3.1f,2.9f,3.9f,3.8f,4.3f,4.3f,3f,2.9f,3f,4.2f,2.8f,3.9f,4f,3.3f};
        private static readonly uint[] CorniceColors={0x4B5A4A,0x5B3A2E,0xCFC4AE,0x8C7A62,0x3F4347,0xA8553F,0xB9AD97};

        // ---- buildings ---------------------------------------------------------------------------------------

        private struct Shape { public uint seed; public Color32 tint; public float floor,eave,parapet,area; public bool hip; public Vector2 hipCentre,hipAxis; public float hipLength,hipWidth; }

        // Cleans the footprint into `ring` and decides everything that the far and the near mesh must agree on.
        private bool Prepare(int index,out Shape s)
        {
            s=new Shape();var b=tile.Buildings[index];
            if(!CleanRing(b.start,b.count,out s.area)||b.top-b.bottom<.3f)return false;
            int style=b.style<16?b.style:15;
            s.seed=SeedAt(FitRectangle(ref s)+new Vector2(ox,oz));
            // The parts of one tower must match, so stacked pieces take the seed of the building under them.
            if(b.bottom>.5f)for(int host=HostOf(index),guard=0;host>=0&&guard<8;guard++)
            {
                var keep=s;if(!CleanRing(tile.Buildings[host].start,tile.Buildings[host].count,out _))break;
                keep.seed=SeedAt(FitRectangle(ref s)+new Vector2(ox,oz));s=keep;
                int below=tile.Buildings[host].bottom>.5f?HostOf(host):-1;if(below==host)break;host=below;
            }
            if(b.bottom>.5f)CleanRing(b.start,b.count,out s.area);
            s.tint=Tint(s.seed,style);
            s.floor=b.floors>0?(b.top-b.bottom)/b.floors:0;
            if(s.floor<2.5f||s.floor>6)s.floor=FloorHeights[style];
            s.hip=(b.flags&CityBuilding.Hip)!=0&&b.bottom<.5f&&b.top<20&&FitHip(b.top,ref s);
            if(!s.hip)
            {
                float height=b.top-b.bottom,p=style==9||style==10?.25f:style==4||style==13?1.1f:height<5?.35f:.9f;
                s.parapet=s.area<12?0:Mathf.Min(p,height*.2f);
                s.eave=b.top;
            }
            return true;
        }

        private bool CleanRing(int start,int count,out float area)
        {
            ring.Clear();area=0;
            for(int i=0;i<count;i++){var p=tile.Ring[start+i];if(ring.Count==0||(ring[ring.Count-1]-p).sqrMagnitude>.03f)ring.Add(p);}
            while(ring.Count>2&&(ring[0]-ring[ring.Count-1]).sqrMagnitude<=.03f)ring.RemoveAt(ring.Count-1);
            for(int i=ring.Count-1;i>=0&&ring.Count>3;i--)
            {
                var a=ring[(i+ring.Count-1)%ring.Count];var b=ring[i];var c=ring[(i+1)%ring.Count];
                if(Mathf.Abs(CityTriangulator.Cross(a,b,c))<.06f*(c-a).magnitude)ring.RemoveAt(i);
            }
            int n=ring.Count;if(n<3)return false;
            for(int i=0;i<n;i++){var a=ring[i]-ring[0];var b=ring[(i+1)%n]-ring[0];area+=a.x*b.y-b.x*a.y;}
            area*=.5f;if(area<0){ring.Reverse();area=-area;}
            return area>.5f;
        }

        // Centre of the smallest rectangle around the ring. The skyline boxes are the same rectangles, so a seed made
        // from it (rounded to 4 m) gives a building one colour at every distance.
        private Vector2 FitRectangle(ref Shape s)
        {
            float best=float.MaxValue;int n=ring.Count;
            for(int i=0;i<n;i++)
            {
                var d=ring[(i+1)%n]-ring[i];float l=d.magnitude;if(l<.2f)continue;d/=l;
                float u0=float.MaxValue,u1=float.MinValue,v0=u0,v1=u1;
                for(int k=0;k<n;k++){var p=ring[k];float u=p.x*d.x+p.y*d.y,v=p.y*d.x-p.x*d.y;if(u<u0)u0=u;if(u>u1)u1=u;if(v<v0)v0=v;if(v>v1)v1=v;}
                float a=(u1-u0)*(v1-v0);if(a>=best)continue;best=a;
                float cu=(u0+u1)*.5f,cv=(v0+v1)*.5f;s.hipCentre=new Vector2(cu*d.x-cv*d.y,cu*d.y+cv*d.x);
                bool wide=u1-u0>=v1-v0;s.hipAxis=wide?d:new Vector2(-d.y,d.x);s.hipLength=(wide?u1-u0:v1-v0)*.5f;s.hipWidth=(wide?v1-v0:u1-u0)*.5f;
            }
            return s.hipCentre;
        }
        private static uint SeedAt(Vector2 world)=>Hash(Mathf.FloorToInt(world.x/4),Mathf.FloorToInt(world.y/4),5);
        private static Color32 Tint(uint seed,int style)
        {
            var palette=WallColors[style];
            return Shade(Rgb(palette[(int)(Unit(seed,1)*palette.Length)%palette.Length],(byte)(Unit(seed,2)*255.99f)),.92f+.16f*Unit(seed,3));
        }
        // A hip roof fits when the footprint nearly fills its rectangle.
        private static bool FitHip(float top,ref Shape s)
        {
            if(s.area<s.hipLength*s.hipWidth*4*.72f||s.hipWidth<1.5f)return false;
            s.hipLength+=.35f;s.hipWidth+=.35f;
            s.eave=top-Mathf.Min(s.hipWidth*.72f,top*.42f);
            return true;
        }

        private void Building(int index,bool near)
        {
            if(!Prepare(index,out var s))return;
            var b=tile.Buildings[index];int style=b.style<16?b.style:15,n=ring.Count;
            float roof=s.eave-(s.hip?0:s.parapet);
            int breakEdge=BreakEdge(index,b,s,roof);
            if(breakEdge>=0)
            {
                ChainWalls();
                Vector2 p=ring[breakEdge],q=ring[(breakEdge+1)%n],d=(q-p).normalized;float l=(q-p).magnitude;
                var normal=new Vector2(d.y,-d.x);float start=(l-2.4f)*.5f;Vector2 a=p+d*start,c=a+d*2.4f;
                int room=(int)(s.seed%4);float roomWidth=5.6f,roomDepth=room==1?11.2f:5.6f;
                if(!FitsRoom((a+c)*.5f,d,normal,roomWidth,roomDepth)){room=(room+1)%4;if(room==1)room=2;roomDepth=5.6f;}
                if(!FitsRoom((a+c)*.5f,d,normal,roomWidth,roomDepth))room=-1;
                o.sections.Add(new CityBreakableSection.Spec{kind=CityBreakableSection.Kind.Facade,left=new Vector3(a.x,b.bottom,a.y),right=new Vector3(c.x,b.bottom,c.y),height=2.7f,thickness=.22f,room=room,roomWidth=roomWidth,roomDepth=roomDepth,tint=s.tint,wallU=walls[breakEdge].x+start,wallLength=walls[breakEdge].y,eave=s.eave,floor=s.floor,style=style,flags=WallFlags(index,b,style,p,q,d,l,normal)});
            }
            if(near){SolidBuilding(b,s,roof,breakEdge);if(!s.hip){RoofEdge(index,b,s,roof,style);Clutter(index,b,s,roof,style);}return;}

            var m=o.A;ChainWalls();
            for(int i=0;i<n;i++)
            {
                Vector2 p=ring[i],q=ring[(i+1)%n],d=q-p;float l=d.magnitude;d/=l;
                var normal=new Vector2(d.y,-d.x);
                if(Hidden(index,b,p,d,l,normal))continue;
                int flags=WallFlags(index,b,style,p,q,d,l,normal);
                m.Surface(s.tint,walls[i].y,s.eave,s.floor,style,flags);
                uint na=CityMeshBuffer.Normal(normal.x,0,normal.y); // flat: the shader picks windows by the normal
                float u=walls[i].x;
                if(i==breakEdge)
                {
                    float start=(l-2.4f)*.5f,end=start+2.4f,top=b.bottom+2.7f;
                    Vector2 a=p+d*start,c=p+d*end;
                    WallQuad(m,p,a,b.bottom,s.eave,na,u,u+start);
                    WallQuad(m,c,q,b.bottom,s.eave,na,u+end,u+l);
                    WallQuad(m,a,c,top,s.eave,na,u+start,u+end);
                }
                else WallQuad(m,p,q,b.bottom,s.eave,na,u,u+l);
            }
            m.Surface(s.tint,Mathf.Sqrt(s.area),b.top,s.floor,RoofStyle);
            if(s.hip)HipRoof(s,b.top);
            else
            {
                ears.Run(ring);int k=m.v.n;
                foreach(var p in ring)m.Vertex(p.x,roof,p.y,CityMeshBuffer.Up,p.x+ox,p.y+oz);
                var t=ears.triangles;for(int i=0;i<t.Count;i+=3)m.Tri(Walls,k+t[i],k+t[i+1],k+t[i+2]);
                if(b.bottom>.5f&&Overhangs(index,b.bottom))
                {
                    k=m.v.n;foreach(var p in ring)m.Vertex(p.x,b.bottom,p.y,CityMeshBuffer.Down,p.x+ox,p.y+oz);
                    for(int i=0;i<t.Count;i+=3)m.Tri(Walls,k+t[i],k+t[i+2],k+t[i+1]);
                }
            }
        }

        private int WallFlags(int index,in CityBuilding b,int style,Vector2 p,Vector2 q,Vector2 d,float l,Vector2 normal)
        {
            if(b.bottom>=.5f)return 0;
            if(l>4&&b.top<50&&style!=4&&style!=5&&style!=13&&(b.flags&CityBuilding.Raised)==0&&Touches(index,p+d*(l*.3f)+normal*1.2f)&&Touches(index,p+d*(l*.7f)+normal*1.2f))return PartyWall;
            if((b.flags&CityBuilding.Shop)!=0){var front=(p+q)*.5f+normal*6;if(net.OnRoad(front.x,front.y,0,5))return Shopfront;}
            return 0;
        }
        private static void WallQuad(CityMeshBuffer m,Vector2 p,Vector2 q,float bottom,float top,uint n,float u,float end)
        {
            if(top<=bottom+.01f||(q-p).sqrMagnitude<.001f)return;
            m.Quad(Walls,new Vector3(p.x,bottom,p.y),new Vector3(p.x,top,p.y),new Vector3(q.x,top,q.y),new Vector3(q.x,bottom,q.y),n,u,bottom,end,top);
        }
        // Stable selection for both detail and collision jobs. Only ground-floor external strips; roof and load-bearing collision remain.
        private int BreakEdge(int index,in CityBuilding b,in Shape s,float roof)
        {
            if(o.wallCount>=6||index%9!=0||b.bottom>.15f||s.hip||roof-b.bottom<3.2f||(b.flags&CityBuilding.Raised)!=0)return -1;
            int best=-1;float score=-1f;
            for(int i=0;i<ring.Count;i++)
            {
                Vector2 p=ring[i],q=ring[(i+1)%ring.Count];float len=(q-p).magnitude;
                if(len<5)continue;var d=(q-p)/len;var normal=new Vector2(d.y,-d.x);
                if(Hidden(index,b,p,d,len,normal))continue;
                var mid=(p+q)*.5f;
                if(Touches(index,mid+normal*.9f)||Touches(index,mid+d+normal*.9f)||Touches(index,mid-d+normal*.9f))continue;
                float rank=(net.OnRoad(mid.x+normal.x*5,mid.y+normal.y*5,0,5)?100:0)+len;
                if(rank>score){score=rank;best=i;}
            }
            if(best>=0)o.wallCount++;
            return best;
        }

        // A room must remain wholly inside its real NYC footprint, independent
        // of the source city's building dimensions. Sample the rectangle + edges.
        private bool FitsRoom(Vector2 at,Vector2 along,Vector2 outward,float width,float depth)
        {
            for(int z=0;z<=10;z++)for(int x=-4;x<=4;x++)
                if(!Inside(ring,at+along*(x*width/8)-outward*(.32f+z*depth/10)))return false;
            return true;
        }

        private Vector2 EdgeNormal(int i){var d=(ring[(i+1)%ring.Count]-ring[i]).normalized;return new Vector2(d.y,-d.x);}
        // Short facets of a round corner or a slightly bent wall count as one wall, so that windows do not restart on each.
        private bool Joined(int a,int b)
        {
            int n=ring.Count;Vector2 x=ring[(a+1)%n]-ring[a],y=ring[(b+1)%n]-ring[b];float lx=x.magnitude,ly=y.magnitude;
            return (x.x*y.x+x.y*y.y)/(lx*ly)>(Mathf.Min(lx,ly)<7?.9f:.985f);
        }
        private void ChainWalls()
        {
            int n=ring.Count;walls.Clear();for(int i=0;i<n;i++)walls.Add(Vector2.zero);
            int first=0;while(first<n&&Joined((first+n-1)%n,first))first++;
            if(first==n)first=0; // a full circle starts anywhere
            for(int i=0;i<n;)
            {
                int k=i;float length=0;
                do{int e=(first+k)%n;walls[e]=new Vector2(length,0);length+=(ring[(e+1)%n]-ring[e]).magnitude;k++;}while(k<n&&Joined((first+k-1)%n,(first+k)%n));
                for(;i<k;i++){int e=(first+i)%n;walls[e]=new Vector2(walls[e].x,length);}
            }
        }

        private void HipCorners(in Shape s,float top,out Vector3 a,out Vector3 b,out Vector3 c,out Vector3 d,out Vector3 e,out Vector3 f)
        {
            Vector2 u=s.hipAxis*s.hipLength,v=new Vector2(-s.hipAxis.y,s.hipAxis.x)*s.hipWidth,r=s.hipAxis*Mathf.Max(s.hipLength-s.hipWidth,0),q=s.hipCentre;float y=s.eave;
            a=new Vector3(q.x-u.x-v.x,y,q.y-u.y-v.y);b=new Vector3(q.x+u.x-v.x,y,q.y+u.y-v.y);c=new Vector3(q.x+u.x+v.x,y,q.y+u.y+v.y);d=new Vector3(q.x-u.x+v.x,y,q.y-u.y+v.y);
            e=new Vector3(q.x-r.x,top,q.y-r.y);f=new Vector3(q.x+r.x,top,q.y+r.y);
        }
        private void HipRoof(in Shape s,float top)
        {
            HipCorners(s,top,out var a,out var b,out var c,out var d,out var e,out var f);
            Slope(a,e,f,b);Slope(c,f,e,d);Slope(b,f,f,c);Slope(d,e,e,a);
            var m=o.A;int k=m.Vertex(a.x,a.y,a.z,CityMeshBuffer.Down,a.x+ox,a.z+oz);m.Vertex(b.x,b.y,b.z,CityMeshBuffer.Down,b.x+ox,b.z+oz);m.Vertex(c.x,c.y,c.z,CityMeshBuffer.Down,c.x+ox,c.z+oz);m.Vertex(d.x,d.y,d.z,CityMeshBuffer.Down,d.x+ox,d.z+oz);
            m.Tri(Walls,k,k+1,k+2);m.Tri(Walls,k,k+2,k+3);
        }
        private void Slope(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            var n=Vector3.Cross(b-a,d-a).normalized;uint p=CityMeshBuffer.Normal(n.x,n.y,n.z);var m=o.A;bool tip=(b-c).sqrMagnitude<1e-4f;
            int k=m.Vertex(a.x,a.y,a.z,p,a.x+ox,a.z+oz);m.Vertex(b.x,b.y,b.z,p,b.x+ox,b.z+oz);if(!tip)m.Vertex(c.x,c.y,c.z,p,c.x+ox,c.z+oz);m.Vertex(d.x,d.y,d.z,p,d.x+ox,d.z+oz);
            m.Tri(Walls,k,k+1,k+2);if(!tip)m.Tri(Walls,k,k+2,k+3);
        }

        private void SolidBuilding(in CityBuilding b,in Shape s,float roof,int breakEdge)
        {
            var c=o.solid;int n=ring.Count,k=c.v.n;
            foreach(var p in ring)c.v.Add(new Vector3(p.x,b.bottom,p.y));
            foreach(var p in ring)c.v.Add(new Vector3(p.x,roof,p.y));
            for(int i=0;i<n;i++)
            {
                int j=(i+1)%n;
                if(i!=breakEdge){c.Tri(k+i,k+n+i,k+n+j);c.Tri(k+i,k+n+j,k+j);continue;}
                Vector2 p=ring[i],q=ring[j],d=(q-p).normalized;float l=(q-p).magnitude;
                Vector2 a=p+d*((l-2.4f)*.5f),r=a+d*2.4f;
                void Quad(Vector2 x,Vector2 y,float lo,float hi){c.Quad(new Vector3(x.x,lo,x.y),new Vector3(x.x,hi,x.y),new Vector3(y.x,hi,y.y),new Vector3(y.x,lo,y.y));}
                Quad(p,a,b.bottom,roof);Quad(r,q,b.bottom,roof);Quad(a,r,b.bottom+2.7f,roof);
            }
            if(s.hip)
            {
                HipCorners(s,b.top,out var e0,out var e1,out var e2,out var e3,out var r0,out var r1);int h=c.v.n;
                c.v.Add(e0);c.v.Add(e1);c.v.Add(e2);c.v.Add(e3);c.v.Add(r0);c.v.Add(r1);
                c.Tri(h,h+4,h+5);c.Tri(h,h+5,h+1);c.Tri(h+2,h+5,h+4);c.Tri(h+2,h+4,h+3);c.Tri(h+1,h+5,h+2);c.Tri(h+3,h+4,h);
                return;
            }
            ears.Run(ring);var t=ears.triangles;
            for(int i=0;i<t.Count;i+=3)c.Tri(k+n+t[i],k+n+t[i+1],k+n+t[i+2]);
            if(b.bottom>2.5f)for(int i=0;i<t.Count;i+=3)c.Tri(k+t[i],k+t[i+2],k+t[i+1]);
        }

        // ---- near only: parapet, cornice, roof clutter ---------------------------------------------------------

        private void RoofEdge(int index,in CityBuilding b,in Shape s,float roof,int style)
        {
            var m=o.A;int n=ring.Count;float top=s.eave;
            bool glass=style==4||style==13;
            var cap=glass?Rgb(0x6F757A,90):Shade(s.tint,.86f);if(!glass)cap.a=25;
            bool cornice=(b.flags&CityBuilding.PreWar)!=0&&b.bottom<.5f&&top>5.5f&&top<34&&(style<=2||style==6||style==8);
            var trim=Shade(style==0?s.tint:Rgb(CorniceColors[(int)(Unit(s.seed,5)*CorniceColors.Length)%CorniceColors.Length]),.95f+.1f*Unit(s.seed,6));trim.a=30;
            float inset=s.area>40?.3f:.15f;
            if(s.parapet>0)
            {
                inner.Clear();for(int i=0;i<n;i++)inner.Add(ring[i]-Mitre(ring,i)*inset);
                m.Plain(cap);
                for(int i=0;i<n;i++)
                {
                    int j=(i+1)%n;Vector2 a=ring[i],d=ring[j],p=inner[i],q=inner[j];
                    if((q.x-p.x)*(d.x-a.x)+(q.y-p.y)*(d.y-a.y)<=0)continue; // the corner swallowed this short edge
                    bool one=CityTriangulator.Cross(a,p,q)<0,two=CityTriangulator.Cross(a,q,d)<0; // tight corners can fold one half
                    int k=m.Vertex(a.x,top,a.y,CityMeshBuffer.Up,0,0);m.Vertex(p.x,top,p.y,CityMeshBuffer.Up,0,1);m.Vertex(q.x,top,q.y,CityMeshBuffer.Up,1,1);m.Vertex(d.x,top,d.y,CityMeshBuffer.Up,1,0);
                    if(one)m.Tri(Trim,k,k+1,k+2);if(two)m.Tri(Trim,k,k+2,k+3);
                    var w=-EdgeNormal(i);
                    m.Quad(Trim,new Vector3(q.x,roof,q.y),new Vector3(q.x,top,q.y),new Vector3(p.x,top,p.y),new Vector3(p.x,roof,p.y),CityMeshBuffer.Normal(w.x,0,w.y));
                }
            }
            if(!cornice)return;
            m.Plain(trim);
            for(int i=0;i<n;i++)
            {
                Vector2 a=ring[i],d=ring[(i+1)%n]-a;float l=d.magnitude;if(l<3)continue;d/=l;
                var w=new Vector2(d.y,-d.x);var front=a+d*(l*.5f)+w*2;
                if(Touches(index,front)||!net.OnRoad(front.x+w.x*5,front.y+w.y*5,0,6))continue; // streets only, not courtyards
                var mid=a+d*(l*.5f);
                m.Box(Trim,new Vector3(mid.x+w.x*.27f,top-.3f,mid.y+w.y*.27f),d,l*.5f+.05f,.29f,.38f,1,1,CityMeshBuffer.Sides|CityMeshBuffer.Top|CityMeshBuffer.Under);
                m.Box(Trim,new Vector3(mid.x+w.x*.12f,top-.95f,mid.y+w.y*.12f),d,l*.5f,.13f,.65f,1,1,CityMeshBuffer.Sides|CityMeshBuffer.Under);
            }
        }

        private static Vector2 Mitre(List<Vector2> p,int i)
        {
            int n=p.Count;Vector2 a=(p[i]-p[(i+n-1)%n]).normalized,b=(p[(i+1)%n]-p[i]).normalized;
            var m=new Vector2(a.y+b.y,-a.x-b.x);float l=m.sqrMagnitude;
            return l<.35f?new Vector2(a.y,-a.x):m*(2/l); // very sharp corners are not mitred
        }

        private void Clutter(int index,in CityBuilding b,in Shape s,float roof,int style)
        {
            if(s.area<45||b.top<5||style==9)return;
            var m=o.A;
            Vector2 lo=ring[0],hi=lo;foreach(var p in ring){lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);}
            var axis=EdgeNormal(LongestEdge());axis=new Vector2(-axis.y,axis.x);
            if((b.flags&CityBuilding.Tank)!=0&&Spot(index,b.top,lo,hi,2.6f,s.seed,10,out var at))WaterTank(at,roof,s.seed);
            if(Spot(index,b.top,lo,hi,2.4f,s.seed,40,out at))
            {
                // Stair or lift bulkhead in the wall colour.
                var c=Shade(s.tint,.95f);c.a=20;m.Plain(c);float h=b.top>40?4.5f:2.7f,w=b.top>40?2.6f:1.6f;
                m.Box(Trim,new Vector3(at.x,roof,at.y),axis,w,1.4f+Unit(s.seed,41),h);
                m.Plain(Rgb(0x55524E,20));m.Box(Trim,new Vector3(at.x,roof+h,at.y),axis,w+.12f,1.55f+Unit(s.seed,41),.14f);
            }
            int units=Mathf.Min((int)(s.area/(style==4||style==5||style==13?90:170)*(.6f+Unit(s.seed,50))),style==7||style==14?10:7);
            for(int i=0;i<units;i++)
            {
                if(!Spot(index,b.top,lo,hi,1.7f,s.seed,60+i*12,out at))continue;
                float size=.55f+.6f*Unit(s.seed,300+i);var foot=new Vector3(at.x,roof+.2f,at.y);
                m.Plain(Shade(Rgb(0xA9ACAB,90),.8f+.25f*Unit(s.seed,320+i)));m.Box(Trim,foot,axis,size*1.25f,size,size*1.3f);
                m.Plain(Rgb(0x2E3032,60));m.Box(Trim,foot+Vector3.up*(size*1.3f),axis,size*.55f,size*.55f,.03f,1,1,CityMeshBuffer.Top);
            }
        }
        private int LongestEdge(){int best=0;float l=0;for(int i=0;i<ring.Count;i++){float d=(ring[(i+1)%ring.Count]-ring[i]).sqrMagnitude;if(d>l){l=d;best=i;}}return best;}

        // A free place on the roof: inside the outline with some margin and not under a taller part of the building.
        private bool Spot(int index,float top,Vector2 lo,Vector2 hi,float margin,uint seed,int salt,out Vector2 at)
        {
            at=default;
            for(int k=0;k<6;k++)
            {
                at=new Vector2(Mathf.Lerp(lo.x,hi.x,.12f+.76f*Unit(seed,salt+k*2)),Mathf.Lerp(lo.y,hi.y,.12f+.76f*Unit(seed,salt+k*2+1)));
                if(!Inside(ring,at))continue;
                bool clear=true;
                for(int i=0;i<ring.Count&&clear;i++){Vector2 a=ring[i],d=ring[(i+1)%ring.Count]-a,q=at-a;q-=d*Mathf.Clamp01((q.x*d.x+q.y*d.y)/d.sqrMagnitude);clear=q.sqrMagnitude>margin*margin;}
                if(clear&&!Covered(index,at,top+.5f,top+.5f))return true;
            }
            return false;
        }
        private static bool Inside(List<Vector2> p,Vector2 q)
        {
            bool inside=false;for(int i=0,j=p.Count-1;i<p.Count;j=i++)if(p[i].y>q.y!=p[j].y>q.y&&q.x<(p[j].x-p[i].x)*(q.y-p[i].y)/(p[j].y-p[i].y)+p[i].x)inside=!inside;
            return inside;
        }
        private void WaterTank(Vector2 at,float roof,uint seed)
        {
            var m=o.A;float r=1.5f+.5f*Unit(seed,20),h=2.9f+Unit(seed,21),legs=2.2f+1.6f*Unit(seed,22);
            m.Plain(Rgb(0x3B3A38,50));
            for(int i=0;i<4;i++)m.Post(Trim,new Vector3(at.x+((i&1)==0?-1:1)*r*.66f,roof,at.y+((i&2)==0?-1:1)*r*.66f),.13f,.13f,legs,3,false);
            m.Box(Trim,new Vector3(at.x,roof+legs-.2f,at.y),Vector2.right,r*.95f,r*.95f,.2f,1,1,CityMeshBuffer.Sides|CityMeshBuffer.Under);
            m.Plain(Shade(Rgb(0x7B5A3E,15),.8f+.35f*Unit(seed,23)));m.Post(Trim,new Vector3(at.x,roof+legs,at.y),r,r*.96f,h,10,false);
            m.Plain(Rgb(0x4A4540,20));m.Post(Trim,new Vector3(at.x,roof+legs+h,at.y),r*1.08f,.06f,r*.62f,10,false);
        }

        // ---- footprint index ---------------------------------------------------------------------------------

        private const float FootCell=16; private const int FootSide=44; // covers -96..608
        private readonly int[] footHead=new int[FootSide*FootSide];
        private Buf<int> footItem,footNext;
        private Vector4[] box=new Vector4[1024];

        private void IndexFootprints()
        {
            for(int i=0;i<footHead.Length;i++)footHead[i]=-1;footItem.n=footNext.n=0;
            var all=tile.Buildings;if(box.Length<all.Length)box=new Vector4[all.Length+256];
            for(int i=0;i<all.Length;i++)
            {
                var b=new Vector4(1e9f,1e9f,-1e9f,-1e9f);
                for(int k=0;k<all[i].count;k++){var p=tile.Ring[all[i].start+k];b.x=Mathf.Min(b.x,p.x);b.y=Mathf.Min(b.y,p.y);b.z=Mathf.Max(b.z,p.x);b.w=Mathf.Max(b.w,p.y);}
                box[i]=b;
                int x0=Mathf.Clamp(FootIndex(b.x),0,FootSide-1),x1=Mathf.Clamp(FootIndex(b.z),0,FootSide-1),z0=Mathf.Clamp(FootIndex(b.y),0,FootSide-1),z1=Mathf.Clamp(FootIndex(b.w),0,FootSide-1);
                for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++){footItem.Add(i);footNext.Add(footHead[z*FootSide+x]);footHead[z*FootSide+x]=footItem.n-1;}
            }
        }
        private static int FootIndex(float v)=>Mathf.FloorToInt((v+96)/FootCell);

        // Another building over this point whose top is at least minTop and whose bottom is at most maxBottom.
        private int Cover(int except,Vector2 q,float minTop,float maxBottom,bool tieToLower=false)
        {
            int cx=FootIndex(q.x),cz=FootIndex(q.y);if(cx<0||cz<0||cx>=FootSide||cz>=FootSide)return -1;
            for(int k=footHead[cz*FootSide+cx];k>=0;k=footNext.a[k])
            {
                int i=footItem.a[k];var b=box[i];
                if(i==except||q.x<b.x||q.y<b.y||q.x>b.z||q.y>b.w)continue;
                var c=tile.Buildings[i];if(c.top<minTop-.05f||c.bottom>maxBottom+.05f)continue;
                // Of two equal walls back to back one stays, or a slit between them would show the sky.
                if(tieToLower&&c.top<minTop+.05f&&i>except)continue;
                if(tieToLower&&(c.flags&CityBuilding.Hip)!=0)continue;
                var p=tile.Ring;bool inside=false;
                for(int s=c.start,e=s+c.count,a=s,z=e-1;a<e;z=a++)if(p[a].y>q.y!=p[z].y>q.y&&q.x<(p[z].x-p[a].x)*(q.y-p[a].y)/(p[z].y-p[a].y)+p[a].x)inside=!inside;
                if(inside)return i;
            }
            return -1;
        }
        private bool Covered(int except,Vector2 q,float minTop,float maxBottom)=>Cover(except,q,minTop,maxBottom)>=0;
        private bool Touches(int index,Vector2 q)=>Covered(index,q,3,.5f);
        internal bool InBuilding(float x,float z)=>Covered(-1,new Vector2(x,z),0,3);

        private bool Hidden(int index,in CityBuilding b,Vector2 p,Vector2 d,float l,Vector2 normal)
        {
            var q=p+normal*.15f;
            if(Cover(index,q+d*(l*.5f),b.top,b.bottom,true)<0)return false;
            float e=Mathf.Min(.15f,l*.1f);
            if(Cover(index,q+d*e,b.top,b.bottom,true)<0||Cover(index,q+d*(l-e),b.top,b.bottom,true)<0)return false;
            for(float s=4;s<l-2;s+=4)if(Cover(index,q+d*s,b.top,b.bottom,true)<0)return false;
            return true;
        }
        private int HostOf(int index)
        {
            Vector2 c=Vector2.zero;foreach(var p in ring)c+=p;c/=ring.Count;
            int i=Cover(index,c,tile.Buildings[index].bottom-1,0);return i>=0?i:Cover(index,ring[0]+(c-ring[0])*.1f,tile.Buildings[index].bottom-1,0);
        }
        private bool Overhangs(int index,float bottom)
        {
            Vector2 c=Vector2.zero;foreach(var p in ring)c+=p;c/=ring.Count;
            for(int i=0;i<ring.Count;i++)
            {
                var a=ring[i];var e=(a+ring[(i+1)%ring.Count])*.5f;
                if(!Covered(index,a+(c-a).normalized*.4f,bottom-.6f,bottom-.2f)||!Covered(index,e-EdgeNormal(i)*.3f,bottom-.6f,bottom-.2f))return true;
            }
            return false;
        }

        // ---- ground --------------------------------------------------------------------------------------------

        private static readonly float[] GroundHeight={0,BlockHeight,GrassHeight,.13f,.01f,.13f};

        private void Ground()
        {
            var m=o.B;
            foreach(var g in tile.Ground)
            {
                if(g.kind>CityGroundMesh.Sand)continue;
                // Beaches are plain vertex colour, like the concrete.
                bool sand=g.kind==CityGroundMesh.Sand;int part=sand?Concrete:g.kind;m.Plain(sand?Rgb(0xD2C19A,15):new Color32(255,255,255,255));
                float y=GroundHeight[g.kind];int first=m.v.n;
                foreach(var p in g.points)m.Vertex(p.x*.1f,y,p.y*.1f,CityMeshBuffer.Up,p.x*.1f+ox,p.y*.1f+oz);
                var t=g.triangles;for(int i=0;i<t.Length;i+=3)m.Tri(part,first+t[i],first+t[i+1],first+t[i+2]);
                // Kerbs, and the sea wall where land ends. Parks get a small edge too.
                if(g.kind==CityGroundMesh.Block)Rim(g,0,y,Pavement);
                else if(g.kind==CityGroundMesh.Grass)Rim(g,0,y,Grass);
                else if(sand)Rim(g,0,y,Concrete);
                else if(g.kind==CityGroundMesh.Base){m.Plain(Rgb(0x6F6B64,20));Rim(g,-2.5f,y,Concrete);}
            }
        }

        // Vertical strip along every edge that only one triangle uses, except cuts at the tile border.
        private void Rim(in CityGroundMesh g,float low,float high,int part)
        {
            edges.Clear();var t=g.triangles;
            for(int i=0;i<t.Length;i+=3)for(int k=0;k<3;k++)
            {
                long a=Key(g.points[t[i+k]]),b=Key(g.points[t[i+(k+1)%3]]);if(a==b)continue;
                if(!edges.Remove(b<<32|a))edges[a<<32|b]=0;
            }
            foreach(var e in edges.Keys)
            {
                int ax=(int)(e>>48)-16384,az=(int)(e>>32&0xffff)-16384,bx=(int)(e>>16&0xffff)-16384,bz=(int)(e&0xffff)-16384;
                if(ax==bx&&(ax<=0||ax>=5120)||az==bz&&(az<=0||az>=5120))continue;
                // Triangles run clockwise, so the open side is on the left of a to b; seen from there b is on the left.
                float x0=bx*.1f,z0=bz*.1f,x1=ax*.1f,z1=az*.1f,dx=x1-x0,dz=z1-z0,l=Mathf.Sqrt(dx*dx+dz*dz);
                o.B.Quad(part,new Vector3(x0,low,z0),new Vector3(x0,high,z0),new Vector3(x1,high,z1),new Vector3(x1,low,z1),CityMeshBuffer.Normal(dz/l,0,-dx/l),0,0,l,high-low);
            }
        }
        private static long Key(Vector2Int p)=>(long)(p.x+16384)<<16|(long)(p.y+16384);

        private void GroundCollision()
        {
            var c=o.solid;
            foreach(var g in tile.Ground)
            {
                if(g.kind!=CityGroundMesh.Block&&g.kind!=CityGroundMesh.Grass&&g.kind!=CityGroundMesh.Sand)continue;
                int first=c.v.n;float y=GroundHeight[g.kind];foreach(var p in g.points)c.v.Add(new Vector3(p.x*.1f,y,p.y*.1f));
                var t=g.triangles;for(int i=0;i<t.Length;i+=3)c.Tri(first+t[i],first+t[i+1],first+t[i+2]);
            }
        }

        // ---- trees ---------------------------------------------------------------------------------------------

        private const int Cards=9,Variants=4;
        // Per card: centre, right, up in units of the crown radius.
        private static readonly Vector3[,,] Crown=BuildCrowns();
        private static Vector3[,,] BuildCrowns()
        {
            var rnd=new System.Random(11);var r=new Vector3[Variants,Cards,3];float R()=>(float)rnd.NextDouble();
            for(int v=0;v<Variants;v++)for(int i=0;i<Cards;i++)
            {
                // Spread around the crown, every third card lying flat so that the tree also reads from above.
                float a=(i+R()*.6f)*2.4f,h=(i+.5f)/Cards*1.5f-.7f,w=Mathf.Sqrt(Mathf.Max(0,1-h*h*.8f))*.5f;
                var right=new Vector3(Mathf.Cos(a*1.7f+1),0,Mathf.Sin(a*1.7f+1));var side=new Vector3(-right.z,0,right.x);
                float tilt=i%3==0?1.35f:R()*.7f-.35f;
                var up=new Vector3(0,Mathf.Cos(tilt),0)+side*Mathf.Sin(tilt);float size=.78f+R()*.22f;
                r[v,i,0]=new Vector3(Mathf.Cos(a)*w,h*.62f,Mathf.Sin(a)*w);r[v,i,1]=right*size;r[v,i,2]=up*size;
            }
            return r;
        }

        // Cards are drawn from both sides by two windings, as the game's other trees are.
        private void Card(CityMeshBuffer m,Vector3 middle,Vector3 c,Vector3 right,Vector3 up)
        {
            int k=m.v.n;
            for(int i=0;i<4;i++)
            {
                var p=c+right*(i==0||i==1?-1:1)+up*(i==0||i==3?-1:1);var n=(p-middle+Vector3.up*(right.magnitude*.4f)).normalized;
                m.Vertex(p.x,p.y,p.z,CityMeshBuffer.Normal(n.x,n.y,n.z),i==0||i==1?0:1,i==0||i==3?0:1);
            }
            m.Tri(Leaves,k,k+1,k+2);m.Tri(Leaves,k,k+2,k+3);m.Tri(Leaves,k,k+2,k+1);m.Tri(Leaves,k,k+3,k+2);
        }

        private Vector3 TreeAt(int i,out uint seed,out float height,out Color32 tint)
        {
            var t=tile.Trees[i];seed=Hash(Mathf.RoundToInt(t.x*10)+tile.tx*5120,Mathf.RoundToInt(t.z*10)+tile.tz*5120,7);
            height=Mathf.Clamp(t.y,3,32);float k=.76f+.24f*Unit(seed,1);tint=new Color32((byte)(255*k*(.88f+.12f*Unit(seed,2))),(byte)(255*k*.97f),(byte)(225*k),255);
            return new Vector3(t.x,BlockHeight,t.z);
        }

        private void FarTrees()
        {
            var m=o.C;
            for(int i=0;i<tile.Trees.Length;i++)
            {
                var p=TreeAt(i,out uint seed,out float h,out var tint);m.Plain(tint);
                float r=h*.36f,a=Unit(seed,3)*Mathf.PI;var c=p+Vector3.up*(h*.6f);
                var x=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));var z=new Vector3(-x.z,0,x.x);
                Card(m,c,c,x*r,Vector3.up*(h*.4f));Card(m,c,c,z*r,Vector3.up*(h*.4f));Card(m,c,c+Vector3.up*(h*.08f),x*r,z*r);
            }
        }

        private void NearTrees(int quality)
        {
            var m=o.B;int cards=quality==0?5:tile.Trees.Length>1800?6:Cards;
            for(int i=0;i<tile.Trees.Length;i++)
            {
                var p=TreeAt(i,out uint seed,out float h,out var tint);
                m.Plain(Shade(Rgb(0xC0B3A4,20),.8f+.35f*Unit(seed,4)));m.Post(Trunk,p-Vector3.up*.15f,h*.028f+.05f,h*.014f+.03f,h*.55f,5,false);
                m.Plain(tint);int v=(int)(Unit(seed,5)*Variants)%Variants;float a=Unit(seed,6)*2*Mathf.PI,s=Mathf.Sin(a),q=Mathf.Cos(a),r=h*.37f;
                var c=p+Vector3.up*(h*.63f);
                for(int k=0;k<cards;k++)
                {
                    int card=k*Cards/cards;
                    Card(m,c,c+Turn(Crown[v,card,0],s,q)*r,Turn(Crown[v,card,1],s,q)*(r*.72f),Turn(Crown[v,card,2],s,q)*(r*.72f));
                }
            }
        }
        private static Vector3 Turn(Vector3 v,float s,float c)=>new Vector3(v.x*c-v.z*s,v.y,v.x*s+v.z*c);

        // ---- skyline -------------------------------------------------------------------------------------------

        // Boxes for size x size tiles: one mesh (merged), or one per tile with indices counted from its own first vertex.
        public void Skyline(CityPack pack,int cx,int cz,int size,bool merged,CityBuffers buffers)
        {
            o=buffers;o.Clear();var m=o.A;
            for(int slot=0;slot<size*size;slot++)
            {
                int dx=slot%size,dz=slot/size;
                try{pack.ReadSkyline(cx*size+dx,cz*size+dz,boxes);}catch(Exception){boxes.Clear();} // a damaged tile only loses its own boxes
                int start=m.v.n,startIndex=m.parts[0].n,first=merged?0:start;
                float wx=(cx*size+dx)*CityPack.TileSize,wz=(cz*size+dz)*CityPack.TileSize,lx=dx*CityPack.TileSize,lz=dz*CityPack.TileSize;
                for(int q=0;q<boxes.Count;q++)
                {
                    var b=boxes[q];int style=b.style<16?b.style:15;
                    var tint=Tint(SeedAt(boxes[BoxHost(q)].centre+new Vector2(wx,wz)),style);
                    Vector2 u=new Vector2(Mathf.Cos(b.angle),Mathf.Sin(b.angle)),v=new Vector2(-u.y,u.x);float w=b.size.x*.5f,d=b.size.y*.5f;
                    var c=b.centre+new Vector2(lx,lz);
                    Vector2 p0=c-u*w-v*d,p1=c+u*w-v*d,p2=c+u*w+v*d,p3=c-u*w+v*d;
                    BoxWall(m,first,p0,p1,-v,b,tint,style);BoxWall(m,first,p1,p2,u,b,tint,style);BoxWall(m,first,p2,p3,v,b,tint,style);BoxWall(m,first,p3,p0,-u,b,tint,style);
                    m.Surface(tint,w*2,b.top,3.5f,RoofStyle);int k=m.v.n-first;
                    m.Vertex(p0.x,b.top,p0.y,CityMeshBuffer.Up,p0.x-lx+wx,p0.y-lz+wz);m.Vertex(p3.x,b.top,p3.y,CityMeshBuffer.Up,p3.x-lx+wx,p3.y-lz+wz);m.Vertex(p2.x,b.top,p2.y,CityMeshBuffer.Up,p2.x-lx+wx,p2.y-lz+wz);m.Vertex(p1.x,b.top,p1.y,CityMeshBuffer.Up,p1.x-lx+wx,p1.y-lz+wz);
                    m.Tri(0,k,k+1,k+2);m.Tri(0,k,k+2,k+3);
                }
                o.ranges.Add(new CityBuffers.Range{vertex=start,vertexEnd=m.v.n,index=startIndex,indexEnd=m.parts[0].n,bounds=m.BoundsOf(start,m.v.n)});
            }
            m.Seal(!merged);
        }
        private int BoxHost(int i)
        {
            for(int guard=0;guard<8&&boxes[i].bottom>.5f;guard++)
            {
                int host=-1;
                for(int k=0;k<boxes.Count&&host<0;k++)
                {
                    if(k==i||boxes[k].bottom>=boxes[i].bottom||boxes[k].top<boxes[i].bottom-1)continue;
                    Vector2 q=boxes[i].centre-boxes[k].centre;float c=Mathf.Cos(boxes[k].angle),s=Mathf.Sin(boxes[k].angle);
                    if(Mathf.Abs(q.x*c+q.y*s)<boxes[k].size.x*.5f&&Mathf.Abs(q.y*c-q.x*s)<boxes[k].size.y*.5f)host=k;
                }
                if(host<0)break;i=host;
            }
            return i;
        }
        private static void BoxWall(CityMeshBuffer m,int first,Vector2 a,Vector2 b,Vector2 n,in CityBox box,Color32 tint,int style)
        {
            float l=(b-a).magnitude;m.Surface(tint,l,box.top,FloorHeights[style],style);uint q=CityMeshBuffer.Normal(n.x,0,n.y);int k=m.v.n-first;
            m.Vertex(a.x,box.bottom,a.y,q,0,box.bottom);m.Vertex(a.x,box.top,a.y,q,0,box.top);m.Vertex(b.x,box.top,b.y,q,l,box.top);m.Vertex(b.x,box.bottom,b.y,q,l,box.bottom);
            m.Tri(0,k,k+1,k+2);m.Tri(0,k,k+2,k+3);
        }
    }
}
