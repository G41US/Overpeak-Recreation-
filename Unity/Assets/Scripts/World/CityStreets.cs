using System;
using System.Collections.Generic;
using UnityEngine;

namespace OverPeak.World
{
    // Bridges and ramps, road paint and street furniture.
    internal sealed partial class CityMesher
    {
        private const float DeckThickness=1.1f,BarrierHeight=.95f,PaintLift=.03f;
        private static readonly Color32 White=new Color32(226,226,218,255),Yellow=new Color32(226,172,44,255);
        private readonly List<Vector3> line=new List<Vector3>();   // current road, metres from the tile origin
        private readonly List<float> along=new List<float>();      // distance of each point from the start
        private struct Cut { public float at,clear; public bool cross,signal; }
        private readonly List<Cut> cuts=new List<Cut>();

        private float Load(in CityRoad road,float step)
        {
            line.Clear();along.Clear();float s=0;
            for(int k=0;k<road.points.Length;k++)
            {
                var p=road.points[k]-new Vector3(ox,0,oz);
                if(line.Count>0)
                {
                    var from=line[line.Count-1];var d=p-from;d.y=0;float l=d.magnitude;if(l<.05f)continue;
                    int pieces=step>0?Mathf.Max(1,Mathf.CeilToInt(l/step)):1;
                    for(int i=1;i<=pieces;i++){line.Add(Vector3.Lerp(from,p,i/(float)pieces));along.Add(s+l*i/pieces);}
                    s+=l;
                }
                else{line.Add(p);along.Add(0);}
            }
            return s;
        }
        private static Vector2 Flat(Vector3 a,Vector3 b){float x=b.x-a.x,z=b.z-a.z,l=Mathf.Sqrt(x*x+z*z);return l<1e-5f?Vector2.up:new Vector2(x/l,z/l);}
        // Unit vector to the right of the road, stretched in bends so that strips keep their width.
        private Vector3 Right(int i)
        {
            Vector2 a=i>0?Flat(line[i-1],line[i]):Flat(line[0],line[1]),b=i<line.Count-1?Flat(line[i],line[i+1]):a;
            float x=a.y+b.y,z=-a.x-b.x,l=x*x+z*z;
            return l<1.2f?new Vector3(b.y,0,-b.x):new Vector3(x*2/l,0,z*2/l);
        }
        private Vector3 At(float s,out Vector2 dir)
        {
            int i=1;while(i<line.Count-1&&along[i]<s)i++;
            dir=Flat(line[i-1],line[i]);return Vector3.LerpUnclamped(line[i-1],line[i],(s-along[i-1])/Mathf.Max(along[i]-along[i-1],1e-4f));
        }

        // ---- elevated roads ------------------------------------------------------------------------------------

        private void Decks(bool collisionOnly)
        {
            for(int r=0;r<tile.Roads.Length;r++)
            {
                ref var road=ref tile.Roads[r];if(!road.elevated)continue;
                float length=Load(road,15);if(line.Count<2)continue;
                float half=Mathf.Max(road.width*.5f,1.2f);int last=line.Count-1;
                // Neighbouring pieces overlap a little so that bends between two roads show no gap.
                var d0=Flat(line[0],line[1]);var d1=Flat(line[last-1],line[last]);
                line[0]-=new Vector3(d0.x,0,d0.y)*.6f;line[last]+=new Vector3(d1.x,0,d1.y)*.6f;
                for(int i=0;i<last;i++)
                {
                    Vector3 p=line[i],q=line[i+1],rp=Right(i),rq=Right(i+1);
                    float yp=p.y+.02f,yq=q.y+.02f,bp=Mathf.Max(p.y-DeckThickness,-.1f),bq=Mathf.Max(q.y-DeckThickness,-.1f);
                    if(Mathf.Max(yp,yq)<.1f)continue; // lies on the street
                    Vector3 lp=p-rp*half,lq=q-rq*half,hp=p+rp*half,hq=q+rq*half;
                    // In a tight loop the inner edge would run backwards: let it stand still instead.
                    if((lq.x-lp.x)*(q.x-p.x)+(lq.z-lp.z)*(q.z-p.z)<=0)lp=lq=(lp+lq)*.5f;
                    if((hq.x-hp.x)*(q.x-p.x)+(hq.z-hp.z)*(q.z-p.z)<=0)hp=hq=(hp+hq)*.5f;
                    var mid=(p+q)*.5f;var side=(rp+rq)*.5f;
                    // No barrier where another deck joins at the same height, or traffic would have to drive through it.
                    bool raised=mid.y>.9f,leftWall=raised&&!net.OnRoad(mid.x-side.x*(half+.6f),mid.z-side.z*(half+.6f),mid.y,.2f,r),rightWall=raised&&!net.OnRoad(mid.x+side.x*(half+.6f),mid.z+side.z*(half+.6f),mid.y,.2f,r);
                    Vector3 Y(Vector3 v,float y){v.y=y;return v;}
                    bool leftBreak=false,rightBreak=false;
                    if(o.bridgeCount<3&&raised&&mid.y>2.5f&&Mathf.Abs(yp-yq)<.45f&&(q-p).sqrMagnitude>9&&(r+i)%3==0&&(leftWall||rightWall))
                    {
                        leftBreak=leftWall&&(!rightWall||(r+i)%2==0);rightBreak=!leftBreak&&rightWall;o.bridgeCount++;
                        o.sections.Add(new CityBreakableSection.Spec{kind=CityBreakableSection.Kind.BridgeGuardrail,left=leftBreak?Y(lq,yq):Y(hp,yp),right=leftBreak?Y(lp,yp):Y(hq,yq),height=BarrierHeight,thickness=.3f,tint=Rgb(0x9C978C,25)});
                    }
                    bool staticLeft=leftWall&&!leftBreak,staticRight=rightWall&&!rightBreak;
                    float wl=staticLeft?BarrierHeight:0,wr=staticRight?BarrierHeight:0;
                    if(collisionOnly)
                    {
                        var c=o.solid;
                        c.Quad(Y(lp,yp),Y(lq,yq),Y(hq,yq),Y(hp,yp));
                        c.Quad(Y(lq,bq),Y(lq,yq+wl),Y(lp,yp+wl),Y(lp,bp));c.Quad(Y(hp,bp),Y(hp,yp+wr),Y(hq,yq+wr),Y(hq,bq));
                        if(staticLeft)c.Quad(Y(lp,yp),Y(lp,yp+wl),Y(lq,yq+wl),Y(lq,yq));if(staticRight)c.Quad(Y(hq,yq),Y(hq,yq+wr),Y(hp,yp+wr),Y(hp,yp));
                        if(bp>.3f)c.Quad(Y(hp,bp),Y(hq,bq),Y(lq,bq),Y(lp,bp));
                        continue;
                    }
                    var m=o.B;m.Plain(new Color32(255,255,255,255));
                    Sheet(m,Asphalt,Y(lp,yp),Y(lq,yq),Y(hq,yq),Y(hp,yp),CityMeshBuffer.Up,half*2,(q-p).magnitude);
                    m.Plain(Rgb(0x9C978C,25));
                    m.Face(Concrete,Y(lq,bq),Y(lq,yq+wl),Y(lp,yp+wl),Y(lp,bp));m.Face(Concrete,Y(hp,bp),Y(hp,yp+wr),Y(hq,yq+wr),Y(hq,bq));
                    if(bp>.3f||bq>.3f){m.Plain(Rgb(0x7C7870,15));Sheet(m,Concrete,Y(hp,bp),Y(hq,bq),Y(lq,bq),Y(lp,bp),CityMeshBuffer.Down,half*2,(q-p).magnitude);m.Plain(Rgb(0x9C978C,25));}
                    if(staticLeft)Barrier(m,Y(lp,yp),Y(lq,yq),rp*.3f,rq*.3f);
                    if(staticRight)Barrier(m,Y(hq,yq),Y(hp,yp),rq*-.3f,rp*-.3f);
                }
                Pillars(r,length,half,collisionOnly);
            }
        }
        // Roughly level quad. In tight bends one half can fold over; that half is left out.
        private static void Sheet(CityMeshBuffer m,int part,Vector3 a,Vector3 b,Vector3 c,Vector3 d,uint normal,float width,float length)
        {
            float sign=normal==CityMeshBuffer.Up?1:-1;Vector2 P(Vector3 v)=>new Vector2(v.x,v.z);
            int k=m.Vertex(a.x,a.y,a.z,normal,0,0);m.Vertex(b.x,b.y,b.z,normal,0,length);m.Vertex(c.x,c.y,c.z,normal,width,length);m.Vertex(d.x,d.y,d.z,normal,width,0);
            if(CityTriangulator.Cross(P(a),P(b),P(c))*sign<0)m.Tri(part,k,k+1,k+2);if(CityTriangulator.Cross(P(a),P(c),P(d))*sign<0)m.Tri(part,k,k+2,k+3);
        }
        // Inner face and top of a side wall; `in0` and `in1` point towards the road.
        private static void Barrier(CityMeshBuffer m,Vector3 a,Vector3 b,Vector3 in0,Vector3 in1)
        {
            var up=Vector3.up*BarrierHeight;
            m.Face(Concrete,a+in0,a+in0+up,b+in1+up,b+in1);Sheet(m,Concrete,a+up,b+up,b+in1+up,a+in0+up,CityMeshBuffer.Up,.3f,1);
        }

        private void Pillars(int road,float length,float half,bool collisionOnly)
        {
            for(float s=Mathf.Min(15,length*.5f);s<length;s+=30)
            {
                var p=At(s,out var dir);float top=p.y-DeckThickness;if(top<3.2f)continue;
                var right=new Vector2(dir.y,-dir.x);bool pair=half>6.5f;float thick=Mathf.Clamp(half*.14f,.55f,1.1f);int placed=0;
                for(int k=pair?-1:0;k<=1;k+=pair?2:1)
                {
                    if(!pair&&k>0)break;
                    float x=p.x+right.x*half*.62f*k,z=p.z+right.y*half*.62f*k;
                    if(!net.OnLand(x,z)||net.OnRoad(x,z,0,thick,road)||InBuilding(x,z))continue;
                    placed++;var foot=new Vector3(x,0,z);
                    if(collisionOnly){ColliderBox(foot,right,thick,thick*.8f,top);continue;}
                    o.B.Plain(Rgb(0x8F8A80,20));o.B.Box(Concrete,foot,right,thick,thick*.8f,top);
                }
                if(placed>0&&!collisionOnly){o.B.Plain(Rgb(0x8F8A80,20));o.B.Box(Concrete,new Vector3(p.x,top-.9f,p.z),right,half*.86f,thick*.95f,.95f,1.05f,1,CityMeshBuffer.Sides|CityMeshBuffer.Under);}
            }
        }
        private void ColliderBox(Vector3 foot,Vector2 right,float halfWidth,float halfDepth,float height)
        {
            var r=new Vector3(right.x,0,right.y)*halfWidth;var f=new Vector3(-right.y,0,right.x)*halfDepth;var up=Vector3.up*height;
            Vector3 a=foot-r-f,b=foot+r-f,c=foot+r+f,d=foot-r+f;var s=o.solid;
            s.Quad(a,a+up,b+up,b);s.Quad(b,b+up,c+up,c);s.Quad(c,c+up,d+up,d);s.Quad(d,d+up,a+up,a);s.Quad(a+up,d+up,c+up,b+up);
        }

        // ---- paint and furniture --------------------------------------------------------------------------------

        private void Streets(int quality)
        {
            for(int r=0;r<tile.Roads.Length;r++)
            {
                ref var road=ref tile.Roads[r];if(road.roadClass==CityRoad.Path||road.width<4)continue;
                float length=Load(road,0);if(line.Count<2||length<6)continue;
                FindCuts(road,r,length);
                for(int i=1;i<cuts.Count;i++)Stretch(road,r,cuts[i-1],cuts[i],quality);
            }
        }

        // Lightweight lighting-only detail from the same road cuts and curb placement as the full street mesh.
        internal const int DistantLampCap=192;
        private void DistantLamps()
        {
            for(int r=0;r<tile.Roads.Length&&o.distantLampCount<DistantLampCap;r++)
            {
                ref var road=ref tile.Roads[r];if(road.roadClass==CityRoad.Path||road.width<4)continue;
                bool city=road.roadClass<=CityRoad.Avenue;
                if(!(city&&!road.elevated&&road.width*.5f>=2.8f||road.roadClass==CityRoad.Highway))continue;
                float length=Load(road,0);if(line.Count<2||length<6)continue;
                FindCuts(road,r,length);
                for(int i=1;i<cuts.Count&&o.distantLampCount<DistantLampCap;i++)
                {
                    float lo=cuts[i-1].at+cuts[i-1].clear+.4f,hi=cuts[i].at-cuts[i].clear-.4f;
                    if(hi-lo<5)continue;PlaceLamps(road,r,lo,hi,true);
                }
            }
        }
        private void PlaceLamps(in CityRoad road,int id,float lo,float hi,bool distant)
        {
            bool city=road.roadClass<=CityRoad.Avenue;float half=road.width*.5f,room=hi-lo;
            float step=road.roadClass==CityRoad.Highway?45:30;int count=Mathf.Max(1,Mathf.RoundToInt(room/step));bool both=half>=7&&city;
            for(int i=0;i<count;i++)
            {
                float s=lo+room*(i+.5f)/count;
                if(both||(i+id&1)==0)Lamp(s,1,half,id,city,distant);
                if(both||(i+id&1)==1)Lamp(s,-1,half,id,city,distant);
            }
        }

        // Where other roads meet this one, and how much room each crossing takes.
        private void FindCuts(in CityRoad road,int id,float length)
        {
            cuts.Clear();float half=road.width*.5f;int vertex=0;
            for(int k=0;k<road.points.Length;k++)
            {
                var local=road.points[k]-new Vector3(ox,0,oz);while(vertex<line.Count-1&&(line[vertex]-local).sqrMagnitude>1e-4f)vertex++;
                bool end=k==0||k==road.points.Length-1;var cut=new Cut{at=along[vertex]};
                int first=net.FirstArm(road.points[k]),count=0;Vector2 dir=Flat(line[Mathf.Max(vertex-1,0)],line[Mathf.Max(vertex-1,0)+1]);
                bool other=false;
                for(int a=first;a>=0;a=net.arms.a[a].next)
                {
                    var arm=net.arms.a[a];count++;if(arm.road==id)continue;
                    float sin=Mathf.Abs(dir.x*arm.dir.y-dir.y*arm.dir.x),cos=Mathf.Abs(dir.x*arm.dir.x+dir.y*arm.dir.y);
                    if(sin<.3f)continue;
                    cut.clear=Mathf.Max(cut.clear,Mathf.Min((arm.half+half*cos)/sin,26));
                    if(arm.cls<=CityRoad.Avenue){other=true;if(arm.cls==CityRoad.Avenue||road.roadClass==CityRoad.Avenue)cut.signal=true;}
                }
                cut.cross=other&&count>=3&&road.roadClass<=CityRoad.Avenue&&!road.elevated;cut.signal&=cut.cross;
                if(end||cut.clear>0)cuts.Add(cut);
            }
        }

        private void Stretch(in CityRoad road,int id,Cut a,Cut b,int quality)
        {
            float lo=a.at+a.clear+.4f,hi=b.at-b.clear-.4f,half=road.width*.5f,room=hi-lo;if(room<5)return;
            bool city=road.roadClass<=CityRoad.Avenue,crossA=a.cross&&room>16&&half>=2.8f,crossB=b.cross&&room>16&&half>=2.8f;
            if(crossA){Crosswalk(lo+.3f,half);if(!road.oneWay)Strip(lo+4.6f,lo+5.05f,-half*.5f-.1f,half-.5f,White);}
            if(crossB){Crosswalk(hi-3.3f,half);if(road.oneWay)Strip(hi-5.05f,hi-4.6f,0,road.width-.8f,White);else Strip(hi-5.05f,hi-4.6f,half*.5f+.1f,half-.5f,White);}
            float s0=lo+(crossA?5.6f:0),s1=hi-(crossB?5.6f:0);
            if(s1-s0>3)Lanes(road,s0,s1,half);
            if(crossA&&a.signal)Signal(lo+4.1f,-1,half,id);
            if(crossB&&b.signal)Signal(hi-4.1f,1,half,id);

            // Lamps every 30 m, on both sides of wide streets, otherwise alternating.
            bool lit=city&&!road.elevated&&half>=2.8f||road.roadClass==CityRoad.Highway;
            if(lit)PlaceLamps(road,id,lo,hi,false);
            if(!city||road.elevated)return;
            if(quality>0&&room>18)StreetFixtures(lo,hi,half,id,quality);
            if(room>40)Hydrant(lo+room*.5f+6,(id&1)==0?1:-1,half,id);
        }

        // Street utility covers and curb drains are tiny, shared-mesh details, not individual GameObjects.
        // Hard cap per 512m tile keeps their geometry independent of street density. Keep the existing road clear.
        internal const int StreetFixtureCap=56;
        private void StreetFixtures(float lo,float hi,float half,int id,int quality)
        {
            float length=hi-lo,spacing=quality==1?58:38;
            for(float s=lo+Mathf.Min(length*.42f,spacing*.5f);s<hi-5&&o.streetFixtures<StreetFixtureCap;s+=spacing)
            {
                var p=At(s,out var direction);var f=new Vector3(direction.x,0,direction.y);
                var r=new Vector3(direction.y,0,-direction.x);
                float side=(Hash(tile.tx,tile.tz,id+(int)s)&1)==0?1:-1;
                var drain=p+r*(half-.38f)*side;
                if(!net.OnRoad(drain.x,drain.z,drain.y,.3f,id)&&o.streetFixtures<StreetFixtureCap)
                {
                    drain.y+=.039f;
                    Stamp(drain,r,f,.30f,.44f,Rgb(0x373A39));
                    Stamp(drain+Vector3.up*.003f,r,f,.245f,.385f,Rgb(0x707470));
                    for(int k=-2;k<=2;k++)Stamp(drain+f*(k*.137f)+Vector3.up*.006f,r,f,.205f,.038f,Rgb(0x262C2D));
                    o.streetFixtures++;
                }
                var cover=p+r*(half*.66f)*-side;
                if(quality==2&&!net.OnRoad(cover.x,cover.z,cover.y,.4f,id)&&o.streetFixtures<StreetFixtureCap)
                {
                    cover.y+=.039f;
                    Stamp(cover,r,f,.58f,.53f,Rgb(0x454545)); // the local resurfaced asphalt
                    Disk(cover+Vector3.up*.003f,.39f,Rgb(0x272C30));
                    Disk(cover+Vector3.up*.006f,.32f,Rgb(0x656768));
                    for(int k=-2;k<=2;k++)Stamp(cover+f*(k*.093f)+Vector3.up*.009f,r,f,.22f,.014f,Rgb(0x383D40));
                    o.streetFixtures++;
                }
            }
        }
        private void Stamp(Vector3 at,Vector3 r,Vector3 f,float w,float h,Color32 color)
        {
            var m=o.B;m.Plain(color);
            r*=w;f*=h;
            m.Quad(Markings,at-r-f,at-r+f,at+r+f,at+r-f,CityMeshBuffer.Up);
        }
        private void Disk(Vector3 at,float radius,Color32 color)
        {
            const int sides=12;
            var m=o.B;m.Plain(color);int center=m.Vertex(at.x,at.y,at.z,CityMeshBuffer.Up,0,0);
            for(int i=0;i<sides;i++)
            {
                float a=-i*(2*Mathf.PI/sides);
                m.Vertex(at.x+Mathf.Cos(a)*radius,at.y,at.z+Mathf.Sin(a)*radius,CityMeshBuffer.Up,0,0);
            }
            for(int i=0;i<sides;i++)m.Tri(Markings,center,center+1+i,center+1+(i+1)%sides);
        }
        // A painted strip from s0 to s1, following the road, offset to its right.
        private void Strip(float s0,float s1,float offset,float width,Color32 color)
        {
            var m=o.B;m.Plain(color);float w=width*.5f;
            var p=At(s0,out var d);var r=new Vector3(d.y,0,-d.x);int i=1;while(i<line.Count-1&&along[i]<=s0)i++;
            while(true)
            {
                bool end=i>=line.Count-1||along[i]>=s1;
                Vector3 q,rq;if(end){q=At(s1,out d);rq=new Vector3(d.y,0,-d.x);}else{q=line[i];rq=Right(i);}
                var up=Vector3.up*(PaintLift+(p.y+q.y>.2f?.02f:0));
                float l=(q-p).magnitude;
                Vector3 a=p+r*(offset-w),b=q+rq*(offset-w),c=q+rq*(offset+w),e=p+r*(offset+w);
                // The inside of a tight bend would fold over.
if(l>.01f)Sheet(m,Markings,a+up,b+up,c+up,e+up,CityMeshBuffer.Up,width,l);
                if(end)return;p=q;r=rq;i++;
            }
        }
        private void Crosswalk(float s,float half)
        {
            int bars=Mathf.Max(3,(int)((half*2-.6f)/1.2f));
            for(int i=0;i<bars;i++)Strip(s,s+3,(i-(bars-1)*.5f)*1.2f,.6f,White);
        }
        private void Dashes(float s0,float s1,float offset)
        {
            int n=Mathf.Max(1,(int)((s1-s0)/12));float step=(s1-s0)/n;
            for(int i=0;i<n;i++)Strip(s0+step*(i+.5f)-1.5f,s0+step*(i+.5f)+1.5f,offset,.13f,White);
        }
        private void Lanes(in CityRoad road,float s0,float s1,float half)
        {
            bool city=road.roadClass<=CityRoad.Avenue;
            float shoulder=city?(half>=4.5f?2.3f:.3f):.7f,lane=city?3.2f:3.6f;
            if(!city){Strip(s0,s1,half-.5f,.14f,White);Strip(s0,s1,-half+.5f,.14f,road.oneWay?Yellow:White);}
            if(road.oneWay)
            {
                float use=half*2-shoulder*2;int n=Mathf.Max(1,Mathf.RoundToInt(use/lane));
                for(int i=1;i<n;i++)Dashes(s0,s1,-half+shoulder+use*i/n);
                return;
            }
            if(half<4)return;
            Strip(s0,s1,-.15f,.12f,Yellow);Strip(s0,s1,.15f,.12f,Yellow);
            float each=half-shoulder;int lanes=Mathf.Max(1,Mathf.RoundToInt(each/lane));
            for(int i=1;i<lanes;i++){Dashes(s0,s1,each*i/lanes);Dashes(s0,s1,-each*i/lanes);}
        }

        // Kerb-side position on the pavement; false when it would stand in another road or a building.
        private bool Kerb(float s,int side,float beyond,int id,out Vector3 p,out Vector2 dir,out Vector3 right)
        {
            p=At(s,out dir);right=new Vector3(dir.y,0,-dir.x)*side;p+=right*beyond;
            if(net.OnRoad(p.x,p.z,p.y,.3f,id)||p.y<1&&InBuilding(p.x,p.z))return false;
            if(p.y<.1f)p.y=BlockHeight;return true;
        }
        private void Lamp(float s,int side,float half,int id,bool city,bool distant=false)
        {
            if(!Kerb(s,side,half+(city?.55f:-.15f),id,out var p,out var dir,out var right))return;
            if(distant&&o.distantLampCount>=DistantLampCap)return;
            var m=distant?o.D:o.B;float h=city?8.2f:10.5f,arm=city?1.9f:2.6f;
            // Only the near lamp can become independent breakable geometry.
            if(!distant&&AddBreakableLamp(p,right,h,arm,dir,side))return;
            m.Plain(Rgb(0x4B5450,110));
            m.Post(Metal,p,.13f,.07f,h,distant?4:5,false);if(!distant)m.Box(Metal,p,dir,.2f,.2f,.55f,.8f,.8f);
            var tip=p+Vector3.up*(h+.25f)-right*arm;var axis=new Vector2(right.x,right.z);
            m.Box(Metal,p+Vector3.up*h-right*(arm*.5f),axis,arm*.5f,.045f,.1f);
            m.Box(Metal,tip-Vector3.up*.2f,axis,.42f,.16f,.14f,.8f,.7f);
            m.Plain(new Color32(255,232,196,255));
            Vector3 x=right*.34f,z=new Vector3(dir.x,0,dir.y)*.13f*side,c=tip-Vector3.up*.215f;
            m.Quad(Glow,c-x+z,c-x-z,c+x-z,c+x+z,CityMeshBuffer.Down);
            // The same emissive cap on both LODs avoids lamps vanishing from above.
            Vector3 top=tip+Vector3.up*.03f;
            m.Quad(Glow,top-x+z,top+x+z,top+x-z,top-x-z,CityMeshBuffer.Up);
            var sideNormal=CityMeshBuffer.Normal(dir.x,0,dir.y);
            m.Quad(Glow,c-x,c-x+Vector3.up*.18f,c+x+Vector3.up*.18f,c+x,sideNormal);
            if(distant)
            {
                // Static radial light pool on the real street, no Light object or shadow map per lamp.
                Vector3 at=p-right*arm;at.y=Mathf.Max(.045f,At(s,out _).y+.055f);
                Vector3 across=right*Mathf.Min(5.8f,half*.74f+1),alongRoad=new Vector3(dir.x,0,dir.y)*8;
                o.E.Plain(new Color32(255,187,104,255));
                // UV1 is the same center on all four vertices. Split integer metres and
                // fractional metres into half4, avoiding half precision drift near tile edges.
                o.E.uv1=LampPoolCenterUV(at);
                o.E.Quad(0,at-across-alongRoad,at-across+alongRoad,at+across+alongRoad,at+across-alongRoad,CityMeshBuffer.Up);
                o.distantLampCount++;
            }
            else o.lamps.Add(new Vector3(c.x+ox,c.y-.15f,c.z+oz));
        }
        internal static ulong LampPoolCenterUV(Vector3 at)
        {
            float x=Mathf.Floor(at.x),z=Mathf.Floor(at.z);
            return (ulong)CityMeshBuffer.Half(x)|((ulong)CityMeshBuffer.Half(z)<<16)|((ulong)CityMeshBuffer.Half(at.x-x)<<32)|((ulong)CityMeshBuffer.Half(at.z-z)<<48);
        }
#if PEAK_AUTOTEST
        internal static bool TestLampPoolCenterUV()
        {
            float Half(ushort h)
            {
                int exponent=(h>>10)&31;float sign=(h&0x8000)!=0?-1:1;
                if(exponent==0)return 0;return sign*Mathf.Pow(2,exponent-15)*(1+(h&1023)/1024f);
            }
            foreach(var p in new[]{new Vector3(-8.1257f,0,511.8753f),new Vector3(512.0259f,0,-.9993f),new Vector3(.004f,0,-.063f),new Vector3(30,0,40)})
            {
                ulong u=LampPoolCenterUV(p);
                float x=Half((ushort)u)+Half((ushort)(u>>32)),z=Half((ushort)(u>>16))+Half((ushort)(u>>48));
                if(Mathf.Abs(x-p.x)>.001f||Mathf.Abs(z-p.z)>.001f)return false;
            }
            return true;
        }
#endif
        private bool AddBreakableLamp(Vector3 foot,Vector3 right,float height,float arm,Vector2 dir,int side)
        {
            int count=0;foreach(var spec in o.sections)if(spec.kind==CityBreakableSection.Kind.StreetLamp)count++;
            if(count>=CityBreakableSection.LampsPerTile)return false;
            o.sections.Add(new CityBreakableSection.Spec{kind=CityBreakableSection.Kind.StreetLamp,left=foot,right=foot+right,height=height,thickness=arm,tint=Rgb(0x4B5450,110)});
            Vector3 tip=foot+Vector3.up*(height+.25f)-right*arm;
            o.lamps.Add(new Vector3(tip.x+ox,tip.y-.365f,tip.z+oz));
            return true;
        }
        private void Hydrant(float s,int side,float half,int id)
        {
            if(!Kerb(s,side,half+.5f,id,out var p,out var dir,out _))return;
            var m=o.B;m.Plain(Rgb(0x2B2D2F,90));m.Post(Metal,p,.13f,.12f,.55f,6,false);
            m.Plain(Rgb(0xB9BCBE,120));m.Post(Metal,p+Vector3.up*.55f,.15f,.04f,.2f,6,true);m.Box(Metal,p+Vector3.up*.34f,dir,.22f,.06f,.12f);
        }
        // Mast arm over the lanes of arriving traffic, heads facing it.
        private void Signal(float s,int towards,float half,int id)
        {
            if(!Kerb(s,towards,half+.6f,id,out var p,out var dir,out var right))return;
            var m=o.B;var face=new Vector3(dir.x,0,dir.y)*-towards;float arm=Mathf.Min(half,6.5f);
            m.Plain(Rgb(0x3F4A44,100));m.Post(Metal,p,.11f,.08f,6.4f,6,true);
            var axis=new Vector2(right.x,right.z);m.Box(Metal,p+Vector3.up*6.1f-right*(arm*.5f),axis,arm*.5f,.05f,.11f);
            for(int i=0;i<2;i++)
            {
                var c=p-right*(i==0?arm*.95f:0)+Vector3.up*(i==0?5.2f:3.1f)+face*(i==0?0:.22f);
                m.Plain(Rgb(0xC9A21E,90));m.Box(Metal,c,axis,.17f,.15f,.95f,1,1,CityMeshBuffer.Sides|CityMeshBuffer.Top|CityMeshBuffer.Under);
                for(int k=0;k<3;k++)
                {
                    // Metadata lives in the existing half4 attribute (style 63 is a signal lens).
                    // The shared shader uses exactly the same 44-second clock as traffic.
                    m.Surface(k==0?new Color32(66,223,104,255):k==1?new Color32(255,194,28,255):new Color32(232,32,27,255),
                        PeakTrafficPolicy.EastWest(new Vector3(dir.x,0,dir.y))?2:1,k+1,0,63);
                    var q=c+face*.16f+Vector3.up*(.06f+k*.3f);var rx=right*.1f;
                    m.Quad(Glow,q-rx,q-rx+Vector3.up*.22f,q+rx+Vector3.up*.22f,q+rx,CityMeshBuffer.Normal(face.x,0,face.z));
                }
            }
        }
        private static readonly uint[] CarColors={0x1B1C1F,0xE6E6E4,0x8E9296,0x54585D,0x22324D,0x7C1E1E,0xB8BCC0,0x2F3A33,0xE9B21A};
    }
}
