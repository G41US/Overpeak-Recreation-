using System;
using System.Collections.Generic;
using UnityEngine;

namespace OverPeak.World
{
    // Roads around one tile (its own and the neighbours'), for junctions, "is this on a carriageway" and "is this land".
    // Coordinates are metres from the origin of the tile.
    internal sealed class CityRoadNet
    {
        private const float Cell=32,Margin=96; private const int Side=22; // covers -96..608
        private struct Segment { public Vector3 a,b; public float half; public int road,cls; }
        public struct Arm { public Vector2 dir; public float half; public int road,cls,next; }
        private Buf<Segment> segments; private Buf<int> cellSegment,cellNext;
        private readonly int[] cellHead=new int[Side*Side];
        private readonly Dictionary<long,int> nodes=new Dictionary<long,int>();
        public Buf<Arm> arms;
        private int roads; private float ox,oz;
        private readonly CityTile[] around=new CityTile[9];

        public static bool AtGrade(float y)=>y<.6f;

        // around: 3x3 tiles, index (dx+1)+(dz+1)*3, nulls allowed. The middle tile's roads get numbers 0..n-1.
        public void Build(CityTile centre,Func<int,int,CityTile> context)
        {
            segments.n=cellSegment.n=cellNext.n=arms.n=roads=0;nodes.Clear();for(int i=0;i<cellHead.Length;i++)cellHead[i]=-1;
            ox=centre.tx*CityPack.TileSize;oz=centre.tz*CityPack.TileSize;
            AddRoads(centre);
            for(int i=0;i<9;i++){var t=i==4?centre:context(centre.tx+i%3-1,centre.tz+i/3-1);around[i]=t;if(i!=4&&t!=null)AddRoads(t);}
        }

        private static long Key(Vector3 p)=>((long)Mathf.RoundToInt(p.x*10)<<36)^((long)(Mathf.RoundToInt(p.z*10)&0xfffffff)<<8)^(Mathf.RoundToInt(p.y/4)&255);

        private void AddRoads(CityTile tile)
        {
            foreach(var road in tile.Roads)
            {
                int id=roads++;var p=road.points;
                if(road.roadClass==CityRoad.Path)continue;
                for(int k=0;k<p.Length;k++)
                {
                    float x=p[k].x-ox,z=p[k].z-oz;
                    if(x>-Margin&&x<CityPack.TileSize+Margin&&z>-Margin&&z<CityPack.TileSize+Margin)
                    {
                        if(k>0)AddArm(p[k],p[k-1],road,id);
                        if(k<p.Length-1)AddArm(p[k],p[k+1],road,id);
                    }
                    if(k==0)continue;
                    var s=new Segment{a=new Vector3(p[k-1].x-ox,p[k-1].y,p[k-1].z-oz),b=new Vector3(x,p[k].y,z),half=road.width*.5f,road=id,cls=road.roadClass};
                    float reach=s.half+8;
                    int x0=Index(Mathf.Min(s.a.x,s.b.x)-reach),x1=Index(Mathf.Max(s.a.x,s.b.x)+reach),z0=Index(Mathf.Min(s.a.z,s.b.z)-reach),z1=Index(Mathf.Max(s.a.z,s.b.z)+reach);
                    if(x1<0||z1<0||x0>=Side||z0>=Side)continue;
                    segments.Add(s);
                    for(int cz=Mathf.Max(z0,0);cz<=Mathf.Min(z1,Side-1);cz++)for(int cx=Mathf.Max(x0,0);cx<=Mathf.Min(x1,Side-1);cx++)
                    {cellSegment.Add(segments.n-1);cellNext.Add(cellHead[cz*Side+cx]);cellHead[cz*Side+cx]=cellSegment.n-1;}
                }
            }
        }
        private static int Index(float v)=>Mathf.FloorToInt((v+Margin)/Cell);
        private void AddArm(Vector3 at,Vector3 to,in CityRoad road,int id)
        {
            var d=new Vector2(to.x-at.x,to.z-at.z);float l=d.magnitude;if(l<.05f)return;
            long key=Key(at);int next=nodes.TryGetValue(key,out int head)?head:-1;
            arms.Add(new Arm{dir=d/l,half=road.width*.5f,road=id,cls=road.roadClass,next=next});nodes[key]=arms.n-1;
        }
        public int FirstArm(Vector3 worldPoint)=>nodes.TryGetValue(Key(worldPoint),out int head)?head:-1;

        // True when the point lies within margin of another carriageway at about the same height.
        public bool OnRoad(float x,float z,float y,float margin,int exceptRoad=-1)
        {
            int cx=Index(x),cz=Index(z);if(cx<0||cz<0||cx>=Side||cz>=Side)return false;
            for(int k=cellHead[cz*Side+cx];k>=0;k=cellNext.a[k])
            {
                ref var s=ref segments.a[cellSegment.a[k]];if(s.road==exceptRoad)continue;
                float dx=s.b.x-s.a.x,dz=s.b.z-s.a.z,t=Mathf.Clamp01(((x-s.a.x)*dx+(z-s.a.z)*dz)/Mathf.Max(dx*dx+dz*dz,1e-4f));
                float ex=s.a.x+dx*t-x,ez=s.a.z+dz*t-z,r=s.half+margin;
                if(ex*ex+ez*ez<r*r&&Mathf.Abs(s.a.y+(s.b.y-s.a.y)*t-y)<2.5f)return true;
            }
            return false;
        }

        public bool OnLand(float x,float z)
        {
            int dx=Mathf.FloorToInt(x/CityPack.TileSize),dz=Mathf.FloorToInt(z/CityPack.TileSize);
            if(dx<-1||dx>1||dz<-1||dz>1)return false;
            var tile=around[dx+1+(dz+1)*3];if(tile==null||tile.Ground==null)return false;
            float px=(x-dx*CityPack.TileSize)*10,pz=(z-dz*CityPack.TileSize)*10;
            foreach(var m in tile.Ground)
            {
                if(m.kind!=CityGroundMesh.Base)continue;
                for(int i=0;i<m.triangles.Length;i+=3)
                {
                    var a=m.points[m.triangles[i]];var b=m.points[m.triangles[i+1]];var c=m.points[m.triangles[i+2]];
                    float u=(b.x-a.x)*(pz-a.y)-(b.y-a.y)*(px-a.x),v=(c.x-b.x)*(pz-b.y)-(c.y-b.y)*(px-b.x),w=(a.x-c.x)*(pz-c.y)-(a.y-c.y)*(px-c.x);
                    if(u<=0&&v<=0&&w<=0)return true;
                }
            }
            return false;
        }
    }
}
