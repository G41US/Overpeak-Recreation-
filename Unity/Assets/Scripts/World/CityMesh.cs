using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace OverPeak.World
{
    // One layout for every city mesh: 36 bytes, attribute order must stay position, normal, colour, uv0, uv1.
    [StructLayout(LayoutKind.Sequential,Pack=4)]
    public struct CityVertex
    {
        public Vector3 position;
        public uint normal;   // snorm8x4
        public Color32 color;
        public Vector2 uv;
        public ulong uv1;     // half4
    }

    public struct Buf<T>
    {
        public T[] a; public int n;
        public void Add(T item){if(a==null)a=new T[256];if(n==a.Length)Array.Resize(ref a,n*2);a[n++]=item;}
    }

    // Plain arrays filled on a worker, reused between jobs, copied into a Mesh on the main thread.
    public sealed class CityMeshBuffer
    {
        public const int MaxParts=6;
        public Buf<CityVertex> v;
        public readonly Buf<int>[] parts=new Buf<int>[MaxParts];
        public Color32 color; public ulong uv1;
        // After Seal: all parts in one index array (16 bit when it fits).
        public ushort[] index16; public int[] index32;
        public readonly int[] partStart=new int[MaxParts];
        public int indexCount; public bool wide; public Bounds bounds;

        public void Clear(){v.n=0;indexCount=0;for(int i=0;i<MaxParts;i++)parts[i].n=0;}

        public static ushort Half(float f)
        {
            int b=BitConverter.SingleToInt32Bits(f),sign=(b>>16)&0x8000,e=((b>>23)&255)-112;
            if(e<=0)return (ushort)sign;            // nothing here needs half denormals
            if(e>=31)return (ushort)(sign|0x7bff);
            int m=(b&0x7fffff)+0x1000;              // round to nearest; a carry may move into the exponent
            return (ushort)(sign|Math.Min((e<<10)+(m>>13),0x7bff));
        }
        public static uint Normal(float x,float y,float z)=>(uint)((byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(x,-1,1)*127)|(byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(y,-1,1)*127)<<8|(byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(z,-1,1)*127)<<16);
        public static readonly uint Up=Normal(0,1,0),Down=Normal(0,-1,0);

        // style 32 = roof; flags 4 shopfront, 8 party wall
        public void Surface(Color32 c,float length,float height,float floor,int style,int flags=0)
        {
            color=c;uv1=Half(length)|(ulong)Half(height)<<16|(ulong)Half(floor)<<32|(ulong)Half(style+flags/256f)<<48;
        }
        public void Plain(Color32 c){color=c;uv1=0;}
        public int Vertex(float x,float y,float z,uint normal,float u,float w)
        {
            CityVertex q;q.position.x=x;q.position.y=y;q.position.z=z;q.normal=normal;q.color=color;q.uv.x=u;q.uv.y=w;q.uv1=uv1;
            v.Add(q);return v.n-1;
        }
        public void Tri(int part,int a,int b,int c){ref var t=ref parts[part];t.Add(a);t.Add(b);t.Add(c);}
        // Corners clockwise seen from the front: bottom left, top left, top right, bottom right.
        public void Quad(int part,Vector3 a,Vector3 b,Vector3 c,Vector3 d,uint n,float u0=0,float v0=0,float u1=1,float v1=1)
        {
            int k=Vertex(a.x,a.y,a.z,n,u0,v0);Vertex(b.x,b.y,b.z,n,u0,v1);Vertex(c.x,c.y,c.z,n,u1,v1);Vertex(d.x,d.y,d.z,n,u1,v0);
            Tri(part,k,k+1,k+2);Tri(part,k,k+2,k+3);
        }
        // Quad with its own normal and uv in metres.
        public void Face(int part,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            var n=Vector3.Cross(c-a,d-b);float l=n.magnitude;if(l<1e-6f)return;n*=1/l;
            Quad(part,a,b,c,d,Normal(n.x,n.y,n.z),0,0,(d-a).magnitude,(b-a).magnitude);
        }
        public const int Sides=1,Top=2,Under=4;
        // Upright box. right = unit direction of the width axis; the top can be narrower (cars, tapered posts).
        public void Box(int part,Vector3 foot,Vector2 right,float halfWidth,float halfDepth,float height,float topWidth=1,float topDepth=1,int faces=Sides|Top)
        {
            var r=new Vector3(right.x,0,right.y);var f=new Vector3(-right.y,0,right.x);var up=new Vector3(0,height,0);
            Vector3 r0=r*halfWidth,f0=f*halfDepth,r1=r0*topWidth+up,f1=f0*topDepth;
            Vector3 a=foot-r0-f0,b=foot+r0-f0,c=foot+r0+f0,d=foot-r0+f0;
            Vector3 e=foot+r1-f1-r0*(2*topWidth),g=foot+r1-f1,h=foot+r1+f1,i=foot+r1+f1-r0*(2*topWidth);
            if((faces&Sides)!=0){Face(part,a,e,g,b);Face(part,b,g,h,c);Face(part,c,h,i,d);Face(part,d,i,e,a);}
            if((faces&Top)!=0)Face(part,e,i,h,g);if((faces&Under)!=0)Face(part,d,a,b,c);
        }
        // Upright round post, tank or cone with smooth sides.
        public void Post(int part,Vector3 foot,float r0,float r1,float height,int sides,bool cap)
        {
            int first=v.n;float slope=(r0-r1)/height,k=1/Mathf.Sqrt(1+slope*slope);
            for(int i=0;i<=sides;i++)
            {
                float a=i*2*Mathf.PI/sides,c=Mathf.Cos(a),s=Mathf.Sin(a),u=a*r0;uint n=Normal(c*k,slope*k,s*k);
                Vertex(foot.x+c*r0,foot.y,foot.z+s*r0,n,u,0);Vertex(foot.x+c*r1,foot.y+height,foot.z+s*r1,n,u,height);
            }
            for(int i=0;i<sides;i++){int q=first+i*2;Tri(part,q,q+1,q+3);Tri(part,q,q+3,q+2);}
            if(!cap)return;
            int top=v.n;for(int i=0;i<sides;i++){float a=i*2*Mathf.PI/sides,c=Mathf.Cos(a)*r1,s=Mathf.Sin(a)*r1;Vertex(foot.x+c,foot.y+height,foot.z+s,Up,c,s);}
            for(int i=2;i<sides;i++)Tri(part,top,top+i,top+i-1);
        }

        // small: the indices are known to fit 16 bits although the buffer holds more vertices (several meshes in one buffer).
        public void Seal(bool small=false)
        {
            indexCount=0;for(int p=0;p<MaxParts;p++){partStart[p]=indexCount;indexCount+=parts[p].n;}
            wide=v.n>65535&&!small;
            if(wide){if(index32==null||index32.Length<indexCount)index32=new int[indexCount+indexCount/4];}
            else if(index16==null||index16.Length<indexCount)index16=new ushort[indexCount+indexCount/4];
            for(int p=0;p<MaxParts;p++)
            {
                var t=parts[p].a;int n=parts[p].n,o=partStart[p];
                if(wide){if(n>0)Array.Copy(t,0,index32,o,n);}else for(int i=0;i<n;i++)index16[o+i]=(ushort)t[i];
            }
            bounds=BoundsOf(0,v.n);
        }
        public Bounds BoundsOf(int first,int end)
        {
            if(end<=first)return new Bounds();
            Vector3 lo=v.a[first].position,hi=lo;
            for(int i=first+1;i<end;i++)
            {
                var q=v.a[i].position;
                if(q.x<lo.x)lo.x=q.x;if(q.y<lo.y)lo.y=q.y;if(q.z<lo.z)lo.z=q.z;if(q.x>hi.x)hi.x=q.x;if(q.y>hi.y)hi.y=q.y;if(q.z>hi.z)hi.z=q.z;
            }
            return new Bounds((lo+hi)*.5f,hi-lo);
        }
    }

    public sealed class CityColliderBuffer
    {
        public Buf<Vector3> v; public Buf<int> t;
        public void Clear(){v.n=t.n=0;}
        public void Tri(int a,int b,int c){t.Add(a);t.Add(b);t.Add(c);}
        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d){int k=v.n;v.Add(a);v.Add(b);v.Add(c);v.Add(d);Tri(k,k+1,k+2);Tri(k,k+2,k+3);}
    }

    // Ear clipping for simple counter-clockwise rings of up to a few hundred corners.
    public sealed class CityTriangulator
    {
        public readonly List<int> triangles=new List<int>(); // clockwise seen from above
        private int[] next=new int[64],prev=new int[64];
        public static float Cross(Vector2 a,Vector2 b,Vector2 c)=>(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);

        public void Run(List<Vector2> p)
        {
            triangles.Clear();int n=p.Count;if(n<3)return;
            if(next.Length<n){next=new int[n*2];prev=new int[n*2];}
            for(int i=0;i<n;i++){next[i]=(i+1)%n;prev[i]=(i+n-1)%n;}
            int ear=0,left=n,tried=0;
            while(left>3)
            {
                int a=prev[ear],c=next[ear];
                // After a full lap without an ear the ring touches or crosses itself: cut anyway so that the roof has no hole.
                if(tried>left*2||IsEar(p,a,ear,c,tried>left))
                {
                    if(Cross(p[a],p[ear],p[c])>0){triangles.Add(a);triangles.Add(c);triangles.Add(ear);}
                    next[a]=c;prev[c]=a;left--;tried=0;ear=next[c]; // skipping one corner avoids thin fans
                }
                else{ear=c;tried++;}
            }
            int x=prev[ear],y=next[ear];
            if(Cross(p[x],p[ear],p[y])>0){triangles.Add(x);triangles.Add(y);triangles.Add(ear);}
        }
        private bool IsEar(List<Vector2> p,int a,int b,int c,bool loose)
        {
            Vector2 A=p[a],B=p[b],C=p[c];
            if(Cross(A,B,C)<=(loose?-1e-3f:1e-4f))return false;
            for(int k=next[c];k!=a;k=next[k])
            {
                var q=p[k];if(Cross(p[prev[k]],q,p[next[k]])>0)continue; // only reflex corners can be inside an ear
                if(q==A||q==B||q==C)continue;
                if(Cross(A,B,q)>=0&&Cross(B,C,q)>=0&&Cross(C,A,q)>=0)return false;
            }
            return true;
        }
    }
}
