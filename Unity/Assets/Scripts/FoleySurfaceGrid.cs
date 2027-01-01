using System;
using UnityEngine;
using OverPeak.World;

public enum FoleySurface : byte { Unknown, Hard, Dirt, Sand, Water }

// Compact 64x64, 8-metre cells from the actual NYC terrain triangles, generated on the existing worker.
// Audio-only; never changes collision geometry. One 4KiB map per resident near tile.
public static class FoleySurfaceGrid
{
    const int Side=64,CellDm=80;
    static double Cross(double ax,double ay,double bx,double by,double px,double py)=>(bx-ax)*(py-ay)-(by-ay)*(px-ax);
    static int Grid(int dm)=>Math.Max(0,Math.Min(Side-1,(int)Math.Floor(dm/(double)CellDm)));
    public static byte[] Build(CityTile data)
    {
        var cells=new byte[Side*Side];if(data==null||data.Ground==null)return cells;
        // Ground Base first, then Block, Grass/Garden, Water, Sand. Priority mirrors CityMesher layers.
        for(int kind=CityGroundMesh.Base;kind<=CityGroundMesh.Sand;kind++)foreach(var part in data.Ground)
        {
            if(part.kind!=kind)continue;
            byte value=(byte)(kind<=CityGroundMesh.Block?FoleySurface.Hard:
                kind<=CityGroundMesh.Garden?FoleySurface.Dirt:kind==CityGroundMesh.Water?FoleySurface.Water:FoleySurface.Sand);
            for(int k=0;k+2<part.triangles.Length;k+=3)
            {
                Vector2Int a=part.points[part.triangles[k]],b=part.points[part.triangles[k+1]],c=part.points[part.triangles[k+2]];
                double orientation=Cross(a.x,a.y,b.x,b.y,c.x,c.y);if(Math.Abs(orientation)<.1)continue;
                int x0=Grid(Math.Min(a.x,Math.Min(b.x,c.x))),x1=Grid(Math.Max(a.x,Math.Max(b.x,c.x)));
                int z0=Grid(Math.Min(a.y,Math.Min(b.y,c.y))),z1=Grid(Math.Max(a.y,Math.Max(b.y,c.y)));
                for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
                {
                    double px=x*CellDm+CellDm*.5,py=z*CellDm+CellDm*.5;
                    if(Cross(a.x,a.y,b.x,b.y,px,py)*orientation<0||Cross(b.x,b.y,c.x,c.y,px,py)*orientation<0||Cross(c.x,c.y,a.x,a.y,px,py)*orientation<0)continue;
                    cells[z*Side+x]=value;
                }
            }
        }
        return cells;
    }
    public static FoleySurface Read(byte[] cells,float localX,float localZ)
    {
        if(cells==null||cells.Length!=Side*Side)return FoleySurface.Unknown;
        return (FoleySurface)cells[Grid((int)(localZ*10))*Side+Grid((int)(localX*10))];
    }
    public static bool SelfTest()
    {
        var p=new CityGroundMesh{kind=CityGroundMesh.Grass,points=new[]{new Vector2Int(0,0),new Vector2Int(5120,0),new Vector2Int(5120,5120),new Vector2Int(0,5120)},triangles=new[]{0,1,2,0,2,3}};
        var s=new CityGroundMesh{kind=CityGroundMesh.Sand,points=new[]{new Vector2Int(0,0),new Vector2Int(160,0),new Vector2Int(0,160)},triangles=new[]{0,1,2}};
        var grid=Build(new CityTile{Ground=new[]{p,s}});
        return Read(grid,4,4)==FoleySurface.Sand&&Read(grid,100,100)==FoleySurface.Dirt&&Read(null,0,0)==FoleySurface.Unknown;
    }
}
