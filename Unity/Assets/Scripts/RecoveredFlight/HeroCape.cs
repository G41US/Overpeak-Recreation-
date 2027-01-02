using System;
using UnityEngine;

// Cloth cape. A coarse control sheet is simulated in the frame of his upper back, the original mesh rides on it,
// and both are kept behind capsules fitted to the skinned body.
public sealed class HeroCape
{
    const int W=21,H=24,N=W*H,Pinned=2,Window=4,Parts=4,Part=(W-1)/Parts,Busy=7;
    const float Top=.05f,Hem=1.47f,SheetGap=.024f,MeshGap=.015f,Reach=1.3f,Spacing=.06f,Yoke=.35f,BendDown=.14f,BendAcross=.06f;
    struct Link{public int a,b;public float rest,k;}
    struct Probe{public int a,b,c;public float u,v,w,k,gap;}
    struct Cap{public int ba,bb;public Vector3 pa,pb,a0,b0,a1,b1,a,e,f,exit;public int arm;public bool slip;public float ra,dr,ee,ff,ed;public Vector3 lo,hi;}

    // Body capsules in bind space: bone,x,y,z,radius twice, then 1 when mirrored to the right side.
    // The later ones win where two disagree, so cloth squeezed by his head or arms still ends up outside the torso.
    static readonly float[] Body={
        4,0f,1.607f,-.026f,.1f,5,0f,1.61f,-.015f,.102f,0, // neck
        5,0f,1.756f,-.028f,.108f,5,0f,1.796f,-.046f,.12f,0, // head
        5,0f,1.735f,-.174f,.088f,5,0f,1.71f,.061f,.05f,0, // skull
        8,-.182f,1.475f,-.086f,.118f,8,-.281f,1.341f,-.086f,.077f,1, // uparm
        8,-.242f,1.345f,-.026f,.058f,9,-.35f,1.195f,-.095f,.043f,1, // elbow
        9,-.296f,1.28f,-.07f,.066f,9,-.4f,1.045f,-.018f,.05f,1, // forearm
        10,-.407f,1.011f,.006f,.038f,10,-.453f,.878f,.034f,.036f,1, // hand
        15,-.399f,.869f,-.039f,.032f,20,-.447f,.834f,.077f,.037f,1, // fingers
        10,-.409f,.933f,.069f,.044f,12,-.436f,.919f,.092f,.055f,1, // thumb
        3,0f,1.495f,.047f,.075f,0,0f,1.242f,-.001f,.163f,0, // spine
        3,-.115f,1.441f,-.072f,.152f,1,-.098f,1.364f,.004f,.139f,1, // lat
        3,-.07f,1.524f,-.112f,.09f,7,-.099f,1.522f,-.094f,.095f,1, // trap
        1,-.083f,1.345f,-.081f,.116f,0,-.016f,1.014f,.057f,.122f,1, // hipside
        0,-.109f,.966f,-.166f,.052f,55,-.016f,.958f,-.071f,.128f,1, // butt
        0,-.048f,1.102f,-.035f,.117f,55,-.106f,.817f,-.034f,.124f,1, // buttlow
        55,-.066f,.967f,.002f,.124f,55,-.148f,.621f,-.039f,.088f,1, // thigh
        55,-.099f,.732f,-.11f,.038f,56,-.14f,.539f,-.057f,.078f,1, // knee
        56,-.174f,.444f,-.109f,.085f,56,-.192f,.088f,-.117f,.048f,1, // calf
        57,-.194f,.045f,-.13f,.064f,58,-.261f,.031f,.034f,.068f,1, // foot
    };

    readonly Vector3[] rest,mesh,normals,skinned,faces,raw;
    readonly int[] weld,tri,first;readonly BoneWeight[] weights;readonly Matrix4x4[] bind,skin=new Matrix4x4[65];
    readonly bool[] used=new bool[65];
    readonly Cap[] caps;readonly Link[] links;readonly ulong[] near=new ulong[H*Parts];
    readonly Vector3[] x=new Vector3[N],last=new Vector3[N],v=new Vector3[N],carry=new Vector3[N],shape=new Vector3[N];
    readonly Vector3[] pin0=new Vector3[W*Pinned],pin1=new Vector3[W*Pinned];
    readonly int[] pinTri=new int[W*Pinned*3];readonly float[] pinBary=new float[W*Pinned*3],hang=new float[N];
    readonly int[] cell,under,yoke;readonly float[] share,ruffle;readonly float[] wu,wv,follow,gap,snug,lift;readonly ulong[] hug;readonly ulong head;readonly Probe[] probes;
    readonly float[] rowSin=new float[H*2],rowCos=new float[H*2],colSin=new float[W*2],colCos=new float[W*2];
    Vector3 lastVelocity,air,back,up,behind,hinge,leftExit,rightExit;float time,phase,heading;bool live;

    public Vector3[] Positions=>mesh;
    public Vector3[] Normals=>normals;
    public float WakeStrength{get;private set;}
#if PEAK_AUTOTEST
    public bool TestBoundedMovingCloth()
    {
        float hemMotion=0;for(int i=N-W;i<N;i++)hemMotion+=v[i].magnitude;
        foreach(var p in mesh)if(float.IsNaN(p.sqrMagnitude)||float.IsInfinity(p.sqrMagnitude)||p.sqrMagnitude>36)return false;
        return hemMotion/W>.005f;
    }
#endif

    public HeroCape(Vector3[] rest,int[] triangles,BoneWeight[] weights,Matrix4x4[] bind)
    {
        int count=rest.Length;this.rest=rest;this.weights=weights;this.bind=bind;
        mesh=new Vector3[count];normals=new Vector3[count];skinned=new Vector3[count];faces=new Vector3[count];raw=new Vector3[count];
        weld=new int[count];tri=new int[triangles.Length];first=new int[count];
        var seen=new System.Collections.Generic.Dictionary<Vector3Int,int>();
        for(int i=0;i<count;i++)
        {
            var key=Vector3Int.RoundToInt(rest[i]*1e5f);
            if(!seen.TryGetValue(key,out weld[i]))seen[key]=weld[i]=i;
        }
        for(int i=0;i<tri.Length;i++)tri[i]=weld[triangles[i]];
        // The sheet is the largest connected piece; the clasps only follow the skeleton.
        for(int i=0;i<count;i++)first[i]=weld[i];
        int Root(int i){while(first[i]!=i)i=first[i]=first[first[i]];return i;}
        for(int i=0;i<tri.Length;i+=3){first[Root(tri[i])]=Root(tri[i+1]);first[Root(tri[i+1])]=Root(tri[i+2]);}
        var size=new int[count];int sheet=0;
        for(int i=0;i<count;i++)if(++size[Root(i)]>size[sheet])sheet=Root(i);
        for(int i=0;i<count;i++)first[i]=Root(i)==sheet?1:0;

        // Flat coordinates: across (x) and down the sheet (s). Below the shoulders it is single valued there.
        var down=new Vector3(0,-.67f,-.743f).normalized;var origin=new Vector3(0,1.55f,-.1f);
        var s=new float[count];for(int i=0;i<count;i++)s[i]=Vector3.Dot(rest[i]-origin,down);
        var left=new float[H];var right=new float[H];
        for(int j=0;j<H;j++)
        {
            float at=Row(j);left[j]=9;right[j]=-9;
            for(int t=0;t<tri.Length;t++)
            {
                int a=tri[t],b=tri[t%3==2?t-2:t+1];if(first[a]==0||(s[a]-at)*(s[b]-at)>0||s[a]==s[b])continue;
                float cx=Mathf.Lerp(rest[a].x,rest[b].x,(at-s[a])/(s[b]-s[a]));left[j]=Mathf.Min(left[j],cx);right[j]=Mathf.Max(right[j],cx);
            }
        }
        for(int j=0;j<H;j++)for(int i=0;i<W;i++)
        {
            float px=Mathf.Lerp(left[j],right[j],i/(W-1f)),ps=Row(j),best=-9;int n=j*W+i;
            for(int t=0;t<tri.Length;t+=3)
            {
                int a=tri[t],b=tri[t+1],c=tri[t+2];if(first[a]==0||s[a]<-.1f)continue;
                float ax=rest[a].x,bx=rest[b].x-ax,cx=rest[c].x-ax,bs=s[b]-s[a],cs=s[c]-s[a],area=bx*cs-cx*bs;
                if(Mathf.Abs(area)<1e-9f)continue;
                float u=((px-ax)*cs-cx*(ps-s[a]))/area,w=(bx*(ps-s[a])-(px-ax)*bs)/area,inside=Mathf.Min(u,Mathf.Min(w,1-u-w));
                if(inside<=best)continue;
                best=inside;shape[n]=rest[a]+(rest[b]-rest[a])*u+(rest[c]-rest[a])*w;
                if(j<Pinned){int k=n*3;pinTri[k]=a;pinTri[k+1]=b;pinTri[k+2]=c;pinBary[k]=1-u-w;pinBary[k+1]=u;pinBary[k+2]=w;}
            }
        }
        var list=new System.Collections.Generic.List<Link>();
        void Tie(int a,int b,float k)=>list.Add(new Link{a=a,b=b,rest=(shape[a]-shape[b]).sqrMagnitude,k=k});
        for(int j=Pinned;j<H;j++)for(int i=0;i<W;i++)
        {
            int n=j*W+i;Tie(n-W,n,1);hang[n]=hang[n-W]+(shape[n]-shape[n-W]).magnitude;
            if(i>0){Tie(n-1,n,1);Tie(n-W-1,n,.35f);Tie(n-W,n-1,.35f);}
        }
        for(int j=Pinned;j<H;j++)for(int i=0;i<W;i++)
        {
            int n=j*W+i;Tie(n-2*W,n,-BendDown);if(j>5)Tie(n-4*W,n,-.05f);if(i>1)Tie(n-2,n,-BendAcross);if(i>3)Tie(n-4,n,-.015f);
        }
        links=list.ToArray();

        cell=new int[count];under=new int[count];wu=new float[count*4];wv=new float[count*4];follow=new float[count];gap=new float[count];snug=new float[count];hug=new ulong[count];lift=new float[count];
        for(int i=0;i<count;i++)
        {
            follow[i]=first[i]==0?0:Smooth(s[i]/Row(1));if(follow[i]<=0)continue;
            float r=s[i]<Row(1)?s[i]/Row(1):1+(s[i]-Row(1))*(H-2)/(Hem-Row(1));int j=Mathf.Clamp((int)r,0,H-2);
            float l=Mathf.LerpUnclamped(left[j],left[j+1],r-j),c=(rest[i].x-l)/(Mathf.LerpUnclamped(right[j],right[j+1],r-j)-l)*(W-1);
            int col=Mathf.Clamp((int)c,0,W-2);
            under[i]=j*Parts+col/Part;cell[i]=Spline(r-j,j,H,wv,i*4)*W+Spline(c-col,col,W,wu,i*4);
            lift[i]=Vector3.Dot(rest[i]-Blend(shape,i),Vector3.Cross(shape[j*W+col+1]-shape[j*W+col],shape[j*W+col+W]-shape[j*W+col]).normalized);
        }

        int made=0;for(int i=0;i<Body.Length;i+=11)made+=Body[i+10]>0?2:1;
        caps=new Cap[made];made=0;
        for(int i=0;i<Body.Length;i+=11)for(int side=0;side<=(Body[i+10]>0?1:0);side++)
        {
            int Bone(float b)=>side==0?(int)b:b>=55?(int)b+5:b>=7?(int)b+24:(int)b;
            float m=side==0?1:-1;
            caps[made++]=new Cap{ba=Bone(Body[i]),pa=new Vector3(Body[i+1]*m,Body[i+2],Body[i+3]),ra=Body[i+4],
                bb=Bone(Body[i+5]),pb=new Vector3(Body[i+6]*m,Body[i+7],Body[i+8]),dr=Body[i+9]-Body[i+4],arm=Body[i]>=8&&Body[i]<=30?(side==0?1:-1):0};
        }
        for(int c=0;c<caps.Length;c++){used[caps[c].ba]=used[caps[c].bb]=true;if(caps[c].bb==5)head|=1ul<<c;}
        used[3]=true;
        for(int i=0;i<count;i++)
        {
            var w=weights[i];if(w.weight0>0)used[w.boneIndex0]=true;if(w.weight1>0)used[w.boneIndex1]=true;
            if(w.weight2>0)used[w.boneIndex2]=true;if(w.weight3>0)used[w.boneIndex3]=true;
        }
        // Cloth that the artist laid tight on a shoulder may stay as tight on that one capsule as it is at rest.
        for(int i=0;i<count;i++)
        {
            gap[i]=snug[i]=MeshGap;
            for(int c=0;c<caps.Length;c++)
            {
                Vector3 e=caps[c].pb-caps[c].pa,q=rest[i]-caps[c].pa;float t=Mathf.Clamp01(Vector3.Dot(q,e)/(Vector3.Dot(e,e)+1e-9f));
                t=(q-e*t).magnitude-caps[c].ra-caps[c].dr*t;
                if(t<snug[i]){gap[i]=snug[i];snug[i]=t;hug[i]=1ul<<c;}else gap[i]=Mathf.Min(gap[i],t);
            }
        }
        var edge=new System.Collections.Generic.List<int>();share=new float[count];ruffle=new float[count];
        for(int t=0;t<tri.Length;t+=3)
        {
            int a=tri[t],b=tri[t+1],c=tri[t+2];if(first[a]==0||Mathf.Min(s[a],Mathf.Min(s[b],s[c]))>Yoke)continue;
            edge.Add(a);edge.Add(b);edge.Add(c);share[a]+=2;share[b]+=2;share[c]+=2;
        }
        yoke=edge.ToArray();for(int i=0;i<count;i++)if(s[i]>Yoke)share[i]=0;
        // Some triangles are longer than his arm is thick, so the cloth between the vertices is checked as well.
        var points=new System.Collections.Generic.List<Probe>();var done=new System.Collections.Generic.HashSet<long>();
        void Probe(int a,int b,int c,float u,float v)
        {
            float w=1-u-v;points.Add(new Probe{a=a,b=b,c=c,u=u,v=v,w=w,k=1/(u*u+v*v+w*w),gap=Mathf.Min(snug[a],Mathf.Min(snug[b],snug[c]))});
        }
        for(int t=0;t<tri.Length;t+=3)
        {
            int a=tri[t],b=tri[t+1],c=tri[t+2];if(first[a]==0||s[a]<0||s[b]<0||s[c]<0)continue;
            for(int e=0;e<3;e++)
            {
                if(done.Add((long)Math.Min(a,b)*count+Math.Max(a,b)))
                {
                    int n=(int)((rest[a]-rest[b]).magnitude/Spacing);for(int i=1;i<=n;i++)Probe(a,b,a,0,i/(n+1f));
                }
                int q=a;a=b;b=c;c=q;
            }
            if(Vector3.Cross(rest[b]-rest[a],rest[c]-rest[a]).magnitude>Spacing*Spacing)Probe(a,b,c,1/3f,1/3f);
        }
        probes=points.ToArray();
    }
    static float Row(int j)=>j<1?0:Top+(Hem-Top)*(j-1)/(H-2f);
    static float Smooth(float t){t=Mathf.Clamp01(t);return t*t*(3-2*t);}
    // Catmull-Rom weights on a window of four control points kept inside the sheet; the missing outer point is extrapolated.
    static int Spline(float t,int i,int n,float[] w,int o)
    {
        float a=t*(-.5f+t*(1-.5f*t)),b=1+t*t*(-2.5f+1.5f*t),c=t*(.5f+t*(2-1.5f*t)),d=t*t*(-.5f+.5f*t);
        if(t<0||t>1){a=d=0;b=1-t;c=t;}
        if(i==0){w[o]=b+2*a;w[o+1]=c-a;w[o+2]=d;w[o+3]=0;return 0;}
        if(i==n-2){w[o]=0;w[o+1]=a;w[o+2]=b-d;w[o+3]=c+2*d;return n-4;}
        w[o]=a;w[o+1]=b;w[o+2]=c;w[o+3]=d;return i-1;
    }
    Vector3 Blend(Vector3[] g,int i)
    {
        float px=0,py=0,pz=0;int o=i*4,n=cell[i];float u0=wu[o],u1=wu[o+1],u2=wu[o+2],u3=wu[o+3];
        for(int j=0;j<Window;j++,n+=W)
        {
            float k=wv[o+j];Vector3 a=g[n],b=g[n+1],c=g[n+2],d=g[n+3];
            px+=k*(u0*a.x+u1*b.x+u2*c.x+u3*d.x);py+=k*(u0*a.y+u1*b.y+u2*c.y+u3*d.y);pz+=k*(u0*a.z+u1*b.z+u2*c.z+u3*d.z);
        }
        return new Vector3(px,py,pz);
    }

    public void Reset(Matrix4x4[] bones)
    {
        Pose(bones);heading=Heading();lastVelocity=air=Vector3.zero;time=phase=WakeStrength=0;
        for(int i=0;i<N;i++){x[i]=skin[3].MultiplyPoint3x4(shape[i]);v[i]=carry[i]=Vector3.zero;}
        Array.Copy(pin1,pin0,pin1.Length);
        for(int c=0;c<caps.Length;c++){caps[c].a0=caps[c].a1;caps[c].b0=caps[c].b1;}
        live=true;
        for(int i=0;i<90;i++)Substep(1/90f,1,Vector3.zero,Vector3.zero,float.NegativeInfinity,0);
        Output(float.NegativeInfinity);
    }

    public void Step(float dt,Matrix4x4[] bones,Vector3 moved,Vector3 velocity,float floor)
    {
        if(!(dt>0))return;
        if(!live)Reset(bones);
        Pose(bones);
        // The sheet and the last body pose turn with his heading, so a sudden about-face never sweeps him through the cloth.
        // The heading is eased, or the twist of every running stride would throw the cape about.
        float gap=Mathf.Repeat(Heading()-heading+Mathf.PI,Mathf.PI*2)-Mathf.PI,slack=Mathf.Clamp(gap*Mathf.Exp(-dt*9),-.3f,.3f);
        float turn=gap-slack,cos=Mathf.Cos(turn),sin=Mathf.Sin(turn);heading=Mathf.Repeat(heading+turn,Mathf.PI*2);
        Vector3 Turned(Vector3 p)=>new Vector3(p.x*cos+p.z*sin,p.y,p.z*cos-p.x*sin);
        for(int i=0;i<N;i++)
        {
            Vector3 p=Turned(x[i]),u=(p-x[i])/dt;
            v[i]=Turned(v[i])-Limit(u-carry[i],2.5f)*.4f;carry[i]=u;x[i]=p;
        }
        for(int i=0;i<pin0.Length;i++)pin0[i]=Turned(pin0[i]);
        for(int c=0;c<caps.Length;c++){caps[c].a0=Turned(caps[c].a0);caps[c].b0=Turned(caps[c].b0);}
        var push=Limit(velocity-lastVelocity,12*Mathf.Min(dt,.03f));lastVelocity=velocity;push.y=Mathf.Min(push.y,0);
        push-=up*Mathf.Min(0,Vector3.Dot(push,up)); // a sudden stop may not throw it over his head
        for(int i=Pinned*W;i<N;i++)v[i]-=push;

        float speed=velocity.magnitude,flow=PeakFlightResponse.ClothFlow(speed);
        WakeStrength=flow;
        time=Mathf.Repeat(time+dt,1000);phase=Mathf.Repeat(phase+dt*(2.2f+flow*.62f+PeakFlightResponse.Wake(speed)*.7f),Mathf.PI*200);
        var wind=speed>.01f?velocity*(-flow/speed):Vector3.zero;
        // Air from below lifts it behind an upright body; air from behind may not blow it over his head.
        float upright=Mathf.Clamp01(up.y),fall=Mathf.Max(0,wind.y)*upright;wind.y-=fall*.6f;
        wind-=up*(Mathf.Max(0,Vector3.Dot(wind,up))*(1-upright)*1.5f);
        // Local weather drives only ambient gust amplitude, not the fitted cloth geometry or constraints.
        // Values are reconstructed tuning, not claimed original simulation constants.
        var city=CityGame.Instance;float gust=1;
        if(city&&city.Look)gust=city.Look.CurrentWeather==CityLook.Weather.Storm?2.6f:city.Look.CurrentWeather==CityLook.Weather.Rain?1.8f:city.Look.CurrentWeather==CityLook.Weather.Cloudy?1.3f:1;
        // At high speed the hero wake dominates; limit crosswind so it cannot flip the cape over his head.
        float ambient=1+(gust-1)*(1-Mathf.Clamp01(speed/75));
        wind+=back*((.9f+.5f*Mathf.Sin(time*.9f)+.3f*Mathf.Sin(time*2.3f+1))*upright*upright*ambient+flow*(.03f+.009f*flow)+fall*.7f)
            +new Vector3(.3f*Mathf.Sin(time*.7f+2),0,.3f*Mathf.Cos(time*.53f))*ambient;
        // His wake dies slowly: after a sudden stop it still carries the cape out behind him instead of dropping it in a heap.
        air+=(wind-air)*(1-Mathf.Exp(-dt*(Vector3.Dot(wind-air,air)<0?3:14)));
        int steps=Mathf.Clamp(Mathf.CeilToInt(dt*119),1,8);float h=Mathf.Min(dt,.08f)/steps;
        for(int i=1;i<=steps;i++)Substep(h,i/(float)steps,air,moved/steps,floor,flow);
        Array.Copy(pin1,pin0,pin1.Length);
        for(int c=0;c<caps.Length;c++){caps[c].a0=caps[c].a1;caps[c].b0=caps[c].b1;}
        Output(floor);
    }

    // Where he faces: his chest when upright, the top of his head when he lies in the air.
    float Heading()
    {
        Vector3 to=up-back;return Mathf.Atan2(to.x,to.z);
    }
    static Vector3 Limit(Vector3 a,float most){float l=a.sqrMagnitude;return l>most*most?a*(most/Mathf.Sqrt(l)):a;}

    void Pose(Matrix4x4[] bones)
    {
        for(int i=0;i<used.Length;i++)if(used[i])skin[i]=bones[i]*bind[i];
        for(int i=0;i<rest.Length;i++)
        {
            if(follow[i]>=1)continue;
            var w=weights[i];var p=skin[w.boneIndex0].MultiplyPoint3x4(rest[i])*w.weight0;
            if(w.weight1>0)p+=skin[w.boneIndex1].MultiplyPoint3x4(rest[i])*w.weight1;
            if(w.weight2>0)p+=skin[w.boneIndex2].MultiplyPoint3x4(rest[i])*w.weight2;
            if(w.weight3>0)p+=skin[w.boneIndex3].MultiplyPoint3x4(rest[i])*w.weight3;
            skinned[i]=p;
        }
        for(int i=0;i<pin1.Length;i++){int k=i*3;pin1[i]=Skinned(pinTri[k])*pinBary[k]+Skinned(pinTri[k+1])*pinBary[k+1]+Skinned(pinTri[k+2])*pinBary[k+2];}
        for(int c=0;c<caps.Length;c++){caps[c].a1=skin[caps[c].ba].MultiplyPoint3x4(caps[c].pa);caps[c].b1=skin[caps[c].bb].MultiplyPoint3x4(caps[c].pb);}
        // Nothing may swing over his shoulders: the limit opens downwards as he leans, so the cape can still hang behind a crouch.
        up=(skin[3].MultiplyVector(Vector3.up)+skin[0].MultiplyVector(Vector3.up)).normalized;
        back=-(skin[3].MultiplyVector(Vector3.forward)+skin[0].MultiplyVector(Vector3.forward)).normalized;
        leftExit=ArmExit(8,-1);rightExit=ArmExit(32,1);
        float tilt=.9f+1.9f*(1-Mathf.Max(up.y,.1f));
        behind=back*Mathf.Cos(tilt)-up*Mathf.Sin(tilt);hinge=skin[3].MultiplyPoint3x4(new Vector3(0,1.53f,-.1f));
    }
    // Cloth leaves the body at his back, but an arm thrown backwards passes outside the cape: there it leaves towards the spine.
    Vector3 ArmExit(int arm,int side)
    {
        var reach=skin[arm+2].MultiplyPoint3x4(new Vector3(side*.41f,1,0))-skin[arm].MultiplyPoint3x4(new Vector3(side*.19f,1.48f,-.07f));
        float w=Smooth((Vector3.Dot(reach,back)*2-.35f)*2.5f);
        return w>0?(back*(1-w)+Vector3.Cross(up,back)*(w*side)).normalized:back;
    }
    Vector3 Skinned(int i)=>follow[i]<1?skinned[i]:skin[3].MultiplyPoint3x4(rest[i]);

    void Substep(float h,float at,Vector3 wind,Vector3 slide,float floor,float flow)
    {
        for(int i=0;i<pin0.Length;i++)x[i]=Vector3.LerpUnclamped(pin0[i],pin1[i],at);
        Ready(at);
        // A raised arm can swallow the seam where the cape leaves the shoulders; the sheet then starts from beside the arm.
        for(int i=W;i<W*Pinned;i++)Clear(ref x[i],~head,0,ref last[i]);
        for(int j=0;j<H;j++)
        {
            float a=j*.42f-phase,b=j*.23f-phase*.61f;
            rowSin[j]=Mathf.Sin(a);rowCos[j]=Mathf.Cos(a);rowSin[j+H]=Mathf.Sin(b);rowCos[j+H]=Mathf.Cos(b);
        }
        for(int i=0;i<W;i++)
        {
            float a=i*.38f+time*.6f,b=-i*.62f+time*.4f;
            colSin[i]=Mathf.Sin(a);colCos[i]=Mathf.Cos(a);colSin[i+W]=Mathf.Sin(b);colCos[i+W]=Mathf.Cos(b);
        }
        float still=2.8f+flow*.2f,ripple=.5f+flow*(.6f+flow*.06f),damp=Mathf.Exp(-h*.8f),push=.6f+.11f*flow,drag=.5f+flow*.05f,weight=11.5f*(1-flow*.02f);
        for(int j=Pinned;j<H;j++)for(int i=0;i<W;i++)
        {
            int n=j*W+i;
            var face=Vector3.Cross(x[i<W-1?n+1:n]-x[i>0?n-1:n],x[j<H-1?n+W:n]-x[n-W]);face*=1/Mathf.Sqrt(face.sqrMagnitude+1e-12f);
            float wave=rowSin[j]*colCos[i]+rowCos[j]*colSin[i]+.7f*(rowSin[j+H]*colCos[i+W]+rowCos[j+H]*colSin[i+W]);
            Vector3 rush=wind-v[n];float across=rush.x*face.x+rush.y*face.y+rush.z*face.z;
            across=(wind.x*face.x+wind.y*face.y+wind.z*face.z)*push+(across-(wind.x*face.x+wind.y*face.y+wind.z*face.z))*still+wave*ripple*(.25f+.75f*j/(H-1));
            v[n]=(v[n]+new Vector3(across*face.x+rush.x*drag,across*face.y+rush.y*drag-weight,across*face.z+rush.z*drag)*h)*damp;
            last[n]=x[n];x[n]+=v[n]*h;
        }
        for(int pass=0;pass<2;pass++)
        {
            for(int i=0;i<links.Length;i++)
            {
                ref Link l=ref links[i];ref Vector3 a=ref x[l.a];ref Vector3 b=ref x[l.b];
                float dx=b.x-a.x,dy=b.y-a.y,dz=b.z-a.z,len=dx*dx+dy*dy+dz*dz,k=l.k;
                if(k<0){if(len>=l.rest)continue;k=len<l.rest*.36f?.5f:-k;}
                k*=.5f-l.rest/(len+l.rest);dx*=k;dy*=k;dz*=k; // first order of (length-rest)/length/2, without the root
                if(l.a<Pinned*W){b.x-=dx*2;b.y-=dy*2;b.z-=dz*2;continue;}
                a.x+=dx;a.y+=dy;a.z+=dz;b.x-=dx;b.y-=dy;b.z-=dz;
            }
            for(int n=Pinned*W;n<N;n++)
            {
                Vector3 r=x[n]-x[W+n%W];float l=r.sqrMagnitude,m=hang[n];
                if(l>m*m)x[n]-=r*(1-m/Mathf.Sqrt(l));
                r=x[n]-hinge;l=Vector3.Dot(r,behind);
                if(l<0)
                {
                    // Swing it down about his shoulders at its own length; a plain projection would crumple it.
                    Vector3 flat=r-behind*l;x[n]=hinge+flat*Mathf.Min(1.5f,Mathf.Sqrt(r.sqrMagnitude/(flat.sqrMagnitude+1e-6f)));l=Vector3.Dot(x[n]-last[n],behind);if(l>0)last[n]+=behind*l;
                }
            }
            if(pass==0)continue;
            Near();
            for(int j=Pinned;j<H;j++)for(int i=0,n=j*W;i<W;i++,n++)
            {
                ulong m=near[j*Parts+Math.Min(i/Part,Parts-1)];if(m!=0)Clear(ref x[n],m,SheetGap,ref last[n]);
                if(x[n].y<floor+.016f)
                {
                    x[n].y=floor+.016f;last[n].y=Mathf.Min(last[n].y,x[n].y);last[n].y=x[n].y;
                    last[n].x+=(x[n].x-last[n].x+slide.x*.5f)*.35f;last[n].z+=(x[n].z-last[n].z+slide.z*.5f)*.35f;
                }
            }
        }
        for(int n=Pinned*W;n<N;n++)v[n]=Limit((x[n]-last[n])/h,14);
    }

    void Ready(float at)
    {
        for(int c=0;c<caps.Length;c++)
        {
            ref Cap k=ref caps[c];k.a=Vector3.LerpUnclamped(k.a0,k.a1,at);Vector3 b=Vector3.LerpUnclamped(k.b0,k.b1,at);
            k.e=b-k.a;k.ee=1/(k.e.sqrMagnitude+1e-9f);
            k.exit=k.arm==0?back:k.arm>0?leftExit:rightExit;k.slip=k.exit==back;
            k.ed=Vector3.Dot(k.e,k.exit);k.f=k.e-k.exit*k.ed;k.ff=1/(k.f.sqrMagnitude+1e-5f);
            float r=Mathf.Max(k.ra,k.ra+k.dr)+.06f;var far=k.exit*-Reach;
            k.lo=Vector3.Min(Vector3.Min(k.a,b),Vector3.Min(k.a+far,b+far))-new Vector3(r,r,r);
            k.hi=Vector3.Max(Vector3.Max(k.a,b),Vector3.Max(k.a+far,b+far))+new Vector3(r,r,r);
        }
    }
    void Near()
    {
        for(int j=0;j<near.Length;j++)
        {
            int o=j/Parts*W+j%Parts*Part;Vector3 lo=x[o],hi=lo;
            for(int i=1;i<=Part;i++){ref Vector3 p=ref x[o+i];if(p.x<lo.x)lo.x=p.x;if(p.y<lo.y)lo.y=p.y;if(p.z<lo.z)lo.z=p.z;if(p.x>hi.x)hi.x=p.x;if(p.y>hi.y)hi.y=p.y;if(p.z>hi.z)hi.z=p.z;}
            ulong m=0;
            for(int c=0;c<caps.Length;c++)
            {
                ref Cap k=ref caps[c];
                if(lo.x<k.hi.x&&hi.x>k.lo.x&&lo.y<k.hi.y&&hi.y>k.lo.y&&lo.z<k.hi.z&&hi.z>k.lo.z)m|=1ul<<c;
            }
            near[j]=m;
        }
    }

    // Pushes a point out of the capsules. Each capsule is solid all the way to his front, so cloth that ends up inside
    // or on the wrong side always comes out at his back, or round the side when that is much nearer.
    void Clear(ref Vector3 p,ulong mask,float margin,ref Vector3 before,bool behind=true)
    {
        for(int c=0;c<caps.Length&&mask!=0;c++,mask>>=1)
        {
            while((mask&15)==0){mask>>=4;c+=4;}
            if((mask&1)==0)continue;
            ref Cap k=ref caps[c];bool plain=!behind||(head>>c&1)!=0;
            float qx=p.x-k.a.x,qy=p.y-k.a.y,qz=p.z-k.a.z,t=(qx*k.e.x+qy*k.e.y+qz*k.e.z)*k.ee;t=t<0?0:t>1?1:t;
            float nx=qx-k.e.x*t,ny=qy-k.e.y*t,nz=qz-k.e.z*t,r=k.ra+k.dr*t+margin,out1;
            if(plain||nx*k.exit.x+ny*k.exit.y+nz*k.exit.z>=0)
            {
                float l=nx*nx+ny*ny+nz*nz;if(l>=r*r)continue;
                l=Mathf.Sqrt(l)+1e-9f;nx/=l;ny/=l;nz/=l;out1=r-l;
            }
            else
            {
                float depth=qx*k.exit.x+qy*k.exit.y+qz*k.exit.z;
                float sx=qx-k.exit.x*depth,sy=qy-k.exit.y*depth,sz=qz-k.exit.z*depth;
                t=(sx*k.f.x+sy*k.f.y+sz*k.f.z)*k.ff;t=t<0?0:t>1?1:t;depth-=t*k.ed;
                nx=sx-k.f.x*t;ny=sy-k.f.y*t;nz=sz-k.f.z*t;r=k.ra+k.dr*t+margin;
                float l=nx*nx+ny*ny+nz*nz;if(l>=r*r||depth<-Reach)continue;
                float through=Mathf.Sqrt(r*r-l)-depth;l=Mathf.Sqrt(l)+1e-9f;
                if(through<=0)continue;
                if(k.slip&&r-l<Mathf.Min(through,r<.13f&&through>.45f?r:r*.35f)){nx/=l;ny/=l;nz/=l;out1=r-l;}else{nx=k.exit.x;ny=k.exit.y;nz=k.exit.z;out1=through;}
            }
            p.x+=nx*out1;p.y+=ny*out1;p.z+=nz*out1;
            // No bounce, and a little grip along the suit.
            float gx=p.x-before.x,gy=p.y-before.y,gz=p.z-before.z,g=gx*nx+gy*ny+gz*nz;
            gx-=nx*g;gy-=ny*g;gz-=nz*g;if(g<0)g=0;
            before.x+=nx*g+gx*.12f;before.y+=ny*g+gy*.12f;before.z+=nz*g+gz*.12f;
        }
    }

    void Snug(ref Vector3 p,ulong mask,int i,ref Vector3 spare)
    {
        bool free=follow[i]>=1; // the collar belongs on the front of his shoulders too
        if(free&&snug[i]>=MeshGap){Clear(ref p,mask,MeshGap,ref spare);return;}
        var was=p;if(!free)mask&=~head;
        Clear(ref p,mask&~hug[i],gap[i],ref spare,free);Clear(ref p,mask&hug[i],snug[i],ref spare,free);
        if(!free)p=was+Limit(p-was,.035f);
    }

    // Points that a raised arm pushed far apart are eased towards their neighbours, or the shoulders would bristle.
    bool Iron()
    {
        bool any=false;
        for(int i=0;i<mesh.Length;i++)if(share[i]>0){ruffle[i]=.6f*Mathf.Clamp01(((mesh[i]-raw[i]).sqrMagnitude-.0002f)*1500);any|=ruffle[i]>0;}
        for(int pass=0;any&&pass<4;pass++)
        {
            Array.Clear(faces,0,faces.Length);
            for(int t=0;t<yoke.Length;t+=3)
            {
                int a=yoke[t],b=yoke[t+1],c=yoke[t+2];Vector3 pa=mesh[a],pb=mesh[b],pc=mesh[c];
                faces[a]+=pb+pc;faces[b]+=pa+pc;faces[c]+=pa+pb;
            }
            for(int i=0;i<mesh.Length;i++)if(share[i]>0&&ruffle[i]>0)mesh[i]=Vector3.LerpUnclamped(mesh[i],faces[i]*(1/share[i]),ruffle[i]);
        }
        return any;
    }
    void Between(int rows,ref Vector3 spare)
    {
        for(int i=0;i<probes.Length;i++)
        {
            ref Probe q=ref probes[i];int ra=under[q.a],rb=under[q.b],rc=under[q.c];if(ra>=rows*Parts)continue;
            ulong mask=near[ra]|near[ra+Parts]|near[rb]|near[rb+Parts]|near[rc]|near[rc+Parts];if(mask==0)continue;
            ref Vector3 a=ref mesh[q.a];ref Vector3 b=ref mesh[q.b];ref Vector3 c=ref mesh[q.c];
            var p=new Vector3(a.x*q.w+b.x*q.v+c.x*q.u,a.y*q.w+b.y*q.v+c.y*q.u,a.z*q.w+b.z*q.v+c.z*q.u);var was=p;
            Clear(ref p,mask,q.gap,ref spare);if(p.x==was.x&&p.y==was.y&&p.z==was.z)continue;
            p=(p-was)*q.k;a+=p*q.w;b+=p*q.v;if(q.u>0)c+=p*q.u;
        }
    }

    void Output(float floor)
    {
        Near();var spare=Vector3.zero;ulong top=0;for(int j=0;j<2*Parts;j++)top|=near[j];
        for(int i=0;i<mesh.Length;i++)
        {
            if(weld[i]!=i)continue;
            float f=follow[i];
            if(f<=0){mesh[i]=raw[i]=skinned[i];if(first[i]!=0)Snug(ref mesh[i],top,i,ref spare);continue;}
            var p=Blend(x,i);int n=cell[i]+W+1;
            if(lift[i]!=0){var face=Vector3.Cross(x[n+1]-x[n],x[n+W]-x[n]);p+=face*(lift[i]/Mathf.Sqrt(face.sqrMagnitude+1e-12f));}
            if(f<1)p=Vector3.LerpUnclamped(skinned[i],p,f);
            raw[i]=p;int row=under[i];Snug(ref p,near[row]|near[row+Parts],i,ref spare);
            mesh[i]=p;
        }
        Between(H,ref spare);
        if(Iron())
        {
            for(int i=0;i<mesh.Length;i++)if(follow[i]>=1&&weld[i]==i&&under[i]<Busy*Parts)Snug(ref mesh[i],near[under[i]]|near[under[i]+Parts],i,ref spare);
            Between(Busy,ref spare);
        }
        for(int i=0;i<mesh.Length;i++){if(weld[i]!=i)mesh[i]=mesh[weld[i]];else if(mesh[i].y<floor+.008f)mesh[i].y=floor+.008f;}
        Array.Clear(faces,0,faces.Length);
        for(int t=0;t<tri.Length;t+=3)
        {
            int a=tri[t],b=tri[t+1],c=tri[t+2];var face=Vector3.Cross(mesh[b]-mesh[a],mesh[c]-mesh[a]);
            faces[a]+=face;faces[b]+=face;faces[c]+=face;
        }
        for(int i=0;i<normals.Length;i++){var face=faces[weld[i]];normals[i]=face*(1/Mathf.Sqrt(face.sqrMagnitude+1e-20f));}
    }
}
