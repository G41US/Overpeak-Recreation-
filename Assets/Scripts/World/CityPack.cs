using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace OverPeak.World
{
    public struct CityRoad
    {
        public const int Street=0,Avenue=1,Highway=2,Ramp=3,Path=4;
        public Vector3[] points; // world space, y = deck height
        public float width;      // kerb to kerb
        public int roadClass;
        public bool oneWay,elevated;
        public string name;
    }

    public struct CityBuilding
    {
        public const int Raised=1,Hip=2,Shop=4,PreWar=8,Tank=16;
        public int start,count; // range in CityTile.Ring
        public int style,flags,floors;
        public float top,bottom;
    }

    public struct CityGroundMesh
    {
        public const int Base=0,Block=1,Grass=2,Garden=3,Water=4,Sand=5;
        public int kind;
        public Vector2Int[] points; // decimetres from the tile origin
        public int[] triangles;
    }

    public sealed class CityTile
    {
        public int tx,tz;
        public CityBuilding[] Buildings;
        public Vector2[] Ring;      // building corners, metres from the tile origin, counter-clockwise from above
        public CityRoad[] Roads;
        public Vector3[] Trees;     // x, height, z; metres from the tile origin
        public CityGroundMesh[] Ground;
    }

    public struct CityBox { public Vector2 centre,size; public float angle,top,bottom; public int style; }

    // Reads Resources/NYC/city.bytes. Everything except Load is thread safe: the bytes are never written.
    public sealed class CityPack
    {
        public const float TileSize=512f;
        private struct Entry { public int detail,detailLength,rawLength,skyline,skylineLength; }
        private readonly Dictionary<Vector2Int,Entry> table=new Dictionary<Vector2Int,Entry>();
        private byte[] data;
        private string[] names;

        public static CityPack Load(byte[] data,string names)
        {
            if(data==null||data.Length<8||data[0]!='N'||data[1]!='Y'||data[2]!='C'||data[3]!='1')throw new InvalidDataException("city.bytes is not a NYC1 pack");
            var pack=new CityPack{data=data,names=(names??"").Replace("\r","").Split('\n')};
            int count=BitConverter.ToInt32(data,4);
            if(count<0||8+(long)count*24>data.Length)throw new InvalidDataException("city.bytes table is cut off");
            for(int i=0,o=8;i<count;i++,o+=24)
            {
                var e=new Entry{detail=BitConverter.ToInt32(data,o+4),detailLength=BitConverter.ToInt32(data,o+8),rawLength=BitConverter.ToInt32(data,o+12),skyline=BitConverter.ToInt32(data,o+16),skylineLength=BitConverter.ToInt32(data,o+20)};
                pack.table[new Vector2Int(BitConverter.ToInt16(data,o),BitConverter.ToInt16(data,o+2))]=e;
            }
            return pack;
        }

        public int TileCount=>table.Count;
        public IEnumerable<Vector2Int> Tiles=>table.Keys;
        public bool Has(int tx,int tz)=>table.TryGetValue(new Vector2Int(tx,tz),out var e)&&e.detailLength>0;
        public bool HasSkyline(int tx,int tz)=>table.TryGetValue(new Vector2Int(tx,tz),out var e)&&e.skylineLength>0;
        public string Name(int i)=>i>0&&i<names.Length?names[i]:"";
        public static int TileOf(float metres)=>Mathf.FloorToInt(metres/TileSize);

        private byte[] Inflate(int offset,int length,int rawLength)
        {
            if(offset<0||length<0||(long)offset+length>data.Length)throw new InvalidDataException("block outside the pack");
            using(var deflate=new DeflateStream(new MemoryStream(data,offset,length,false),CompressionMode.Decompress))
            {
                if(rawLength<=0||rawLength>64<<20){using(var all=new MemoryStream(length*3)){deflate.CopyTo(all);return all.ToArray();}}
                var raw=new byte[rawLength];
                for(int n=0;n<rawLength;){int got=deflate.Read(raw,n,rawLength-n);if(got<=0)throw new InvalidDataException("block is cut off");n+=got;}
                return raw;
            }
        }

        private struct Reader
        {
            public byte[] b; public int i;
            public int U8()=>b[i++];
            public int Var(){int v=0,s=0;while(true){int c=b[i++];v|=(c&127)<<s;if(c<128)return v;s+=7;if(s>28)c=0;if(s>35)throw new InvalidDataException("bad varint");}}
            public int Zz(){int v=Var();return (int)((uint)v>>1)^-(v&1);}
            // Each item takes at least one byte, so a larger count is corrupt and must not reach an allocation.
            public int Count(){int n=Var();if(n<0||n>b.Length-i)throw new InvalidDataException("bad count");return n;}
        }

        public CityTile ReadDetail(int tx,int tz)=>Read(tx,tz,false);
        // Roads and land only: what a neighbouring tile needs to know to draw its own junctions and pillars.
        internal CityTile ReadContext(int tx,int tz)=>Read(tx,tz,true);

        private CityTile Read(int tx,int tz,bool contextOnly)
        {
            if(!table.TryGetValue(new Vector2Int(tx,tz),out var e)||e.detailLength<=0)return null;
            var r=new Reader{b=Inflate(e.detail,e.detailLength,e.rawLength)};
            var tile=new CityTile{tx=tx,tz=tz};
            float ox=tx*TileSize,oz=tz*TileSize;

            int n=r.Count();
            var buildings=new CityBuilding[n];var ring=new List<Vector2>(contextOnly?0:n*8);
            for(int i=0;i<n;i++)
            {
                int vertices=r.U8();
                var c=new CityBuilding{start=ring.Count,count=vertices,style=r.U8(),flags=r.U8(),top=r.Var()*.1f,bottom=r.Var()*.1f,floors=r.U8()};
                int x=0,z=0;
                for(int k=0;k<vertices;k++){x+=r.Zz();z+=r.Zz();if(!contextOnly)ring.Add(new Vector2(x*.1f,z*.1f));}
                buildings[i]=c;
            }
            if(!contextOnly){tile.Buildings=buildings;tile.Ring=ring.ToArray();}

            n=r.Count();tile.Roads=new CityRoad[n];
            for(int i=0;i<n;i++)
            {
                var road=new CityRoad{roadClass=r.U8(),width=r.U8()*.2f};
                int flags=r.U8();road.name=Name(r.Var());road.oneWay=(flags&1)!=0;road.elevated=(flags&2)!=0;
                var p=new Vector3[r.U8()];int x=0,z=0;
                for(int k=0;k<p.Length;k++){x+=r.Zz();z+=r.Zz();p[k]=new Vector3(ox+x*.1f,0,oz+z*.1f);}
                if(road.elevated)for(int k=0;k<p.Length;k++)p[k].y=r.Var()*.1f;
                road.points=p;tile.Roads[i]=road;
            }

            n=r.Count();tile.Trees=new Vector3[n];
            for(int i=0,x=0,z=0;i<n;i++){x+=r.Zz();z+=r.Zz();tile.Trees[i]=new Vector3(x*.1f,r.U8()*.2f,z*.1f);}

            n=r.Count();tile.Ground=new CityGroundMesh[n];
            for(int i=0;i<n;i++)
            {
                var m=new CityGroundMesh{kind=r.U8()};
                m.points=new Vector2Int[r.Count()];int x=0,z=0;
                for(int k=0;k<m.points.Length;k++){x+=r.Zz();z+=r.Zz();m.points[k]=new Vector2Int(x,z);}
                m.triangles=new int[r.Count()*3];
                for(int k=0;k<m.triangles.Length;k++){int v=r.Var();if((uint)v>=(uint)m.points.Length)throw new InvalidDataException("bad ground index");m.triangles[k]=v;}
                for(int loops=r.Count();loops>0;loops--)for(int k=r.Count();k>0;k--)r.Var(); // kerbs come from the open edges of the mesh
                tile.Ground[i]=m;
            }
            return tile;
        }

        internal void ReadSkyline(int tx,int tz,List<CityBox> boxes)
        {
            boxes.Clear();
            if(!table.TryGetValue(new Vector2Int(tx,tz),out var e)||e.skylineLength<=0)return;
            var r=new Reader{b=Inflate(e.skyline,e.skylineLength,0)};
            int x=0,z=0;
            for(int n=r.Count();n>0;n--)
            {
                x+=r.Zz();z+=r.Zz();
                var box=new CityBox{centre=new Vector2(x*.1f,z*.1f)};
                box.size=new Vector2(r.Var()*.1f,r.Var()*.1f);box.angle=r.U8()*Mathf.PI/256;box.top=r.Var()*.1f;box.bottom=r.Var()*.1f;box.style=r.U8();
                boxes.Add(box);
            }
        }
    }
}
