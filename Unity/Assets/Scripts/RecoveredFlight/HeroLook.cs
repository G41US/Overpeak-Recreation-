using System;
using System.Collections.Generic;
using UnityEngine;

// Materials, small generated textures and per-vertex shading data of the hero. His shape, colours and painted suit stay the recovered ones.
public static class HeroLook
{
    static readonly Color SkinTone=new Color(.70f,.465f,.365f),HairTone=new Color(.13f,.088f,.066f),CapeRed=new Color(.43f,.026f,.038f);
    static readonly Vector3 Skull=new Vector3(0,1.79f,-.035f),SkullSize=new Vector3(.078f,.097f,.12f);
    static Texture2D weave,pores,strands,suitMap;

    public static Material Make(string part,int index,Texture2D suit,Texture2D eyes)
    {
        string name=part=="Skin"?index==1?"HeroEye":"HeroSkin":part=="Hair"?"HeroHair":part=="Torso"?"HeroSuit":"HeroCape";
        var m=new Material(Find("Peak/"+name)){name="Hero "+part+index};
        if(name=="HeroEye"){m.mainTexture=eyes;return m;}
        if(part=="Skin"||part=="Hair")
        {
            if(!strands)strands=Texture("Hero strands",Strands(256,128),256,2);
            m.SetTexture("_Strands",strands);m.SetColor("_Hair",HairTone);
            if(part=="Skin"){if(!pores)pores=Texture("Hero pores",Pores(256),256,4);m.SetTexture("_Pores",pores);m.color=SkinTone;}
            return m;
        }
        if(!weave)weave=Texture("Hero weave",Weave(128),128,8);
        m.SetTexture("_Weave",weave);
        if(part=="Torso"){if(!suitMap)suitMap=Relief(suit);m.mainTexture=suit;m.SetTexture("_Relief",suitMap);}
        else m.color=CapeRed;
        return m;
    }
    public static void Release()
    {
        foreach(var t in new[]{weave,pores,strands,suitMap})if(t)UnityEngine.Object.Destroy(t);
        weave=pores=strands=suitMap=null;
    }
    static Shader Find(string name)=>Shader.Find(name)??throw new InvalidOperationException("Hero shader missing: "+name);

    // ---- vertex data. Skin: r hair roots, g blood, b occlusion, a lips. Eyes and suit: b occlusion.
    public static void Prepare(string[] names,Vector3[][] verts,Vector3[][] normals,Vector2[][] uvs,int[][] tris,out Color[][] colors)
    {
        colors=new Color[names.Length][];
        int skin=Array.IndexOf(names,"Skin"),hair=Array.IndexOf(names,"Hair"),torso=Array.IndexOf(names,"Torso");
        float[] roots=null;
        if(skin>=0&&hair>=0)
        {
            roots=Roots(verts[skin],uvs[skin],tris[skin],verts[hair],tris[hair]);
            // The skull gives way a little, or it pokes through between the locks.
            for(int i=0;i<roots.Length;i++)if(roots[i]>0){var d=verts[skin][i]-Skull;verts[skin][i]-=d.normalized*(.009f*Mathf.Clamp01(roots[i]*1.6f-.6f));}
        }
        for(int p=0;p<names.Length;p++)
        {
            var v=verts[p];var c=colors[p]=new Color[v.Length];
            if(p==hair)
            {
                // Flat locks lit as one rounded head of hair.
                for(int i=0;i<v.Length;i++){var d=v[i]-Skull;if(d.y<0)d.y*=.35f;normals[p][i]=(new Vector3(d.x/Sq(SkullSize.x),d.y/Sq(SkullSize.y),d.z/Sq(SkullSize.z)).normalized*.8f+normals[p][i]*.2f).normalized;c[i]=Color.white;}
                continue;
            }
            var twin=Twins(v);Weld(v,normals[p],tris[p],twin);
            var hollow=Hollows(v,normals[p],tris[p],twin);
            for(int i=0;i<v.Length;i++)c[i]=new Color(0,0,hollow[i],0);
            if(p==skin)Flesh(v,uvs[p],roots,torso>=0?verts[torso]:new Vector3[0],c);
        }
    }
    static float Sq(float x)=>x*x;
    static float Step(float a,float b,float x){x=Mathf.Clamp01((x-a)/(b-a));return x*x*(3-2*x);}

    // Ring lists of the vertices that share a place (texture seams).
    static int[] Twins(Vector3[] v)
    {
        var next=new int[v.Length];var seen=new Dictionary<long,int>(v.Length);
        for(int i=0;i<v.Length;i++)
        {
            long key=((long)Mathf.RoundToInt(v[i].x*20000)&0x1FFFFF)<<42|((long)Mathf.RoundToInt(v[i].y*20000)&0x1FFFFF)<<21|((long)Mathf.RoundToInt(v[i].z*20000)&0x1FFFFF);
            if(seen.TryGetValue(key,out int first)){next[i]=next[first];next[first]=i;}else{seen.Add(key,i);next[i]=i;}
        }
        return next;
    }
    static void Weld(Vector3[] v,Vector3[] n,int[] tri,int[] twin)
    {
        var sum=new Vector3[v.Length];
        for(int t=0;t<tri.Length;t+=3)
        {
            Vector3 a=v[tri[t]],b=v[tri[t+1]],c=v[tri[t+2]],f=Vector3.Cross(b-a,c-a).normalized;
            sum[tri[t]]+=f*Corner(b-a,c-a);sum[tri[t+1]]+=f*Corner(c-b,a-b);sum[tri[t+2]]+=f*Corner(a-c,b-c);
        }
        var result=new Vector3[v.Length];
        for(int i=0;i<v.Length;i++)
        {
            var s=sum[i];for(int j=twin[i];j!=i;j=twin[j])if(Vector3.Dot(sum[j],n[i])>.17f*sum[j].magnitude)s+=sum[j]; // the two sides of a cuff stay apart
            result[i]=s.sqrMagnitude>1e-8f?s.normalized:n[i];
        }
        Array.Copy(result,n,n.Length);
    }
    static float Corner(Vector3 a,Vector3 b)=>Mathf.Acos(Mathf.Clamp(Vector3.Dot(a.normalized,b.normalized),-1,1));

    // Occlusion from the bend of the surface: creases, nostrils, the inside of the ear, between fingers.
    static float[] Hollows(Vector3[] v,Vector3[] n,int[] tri,int[] twin)
    {
        var x=new float[v.Length];
        Spread(v.Length,tri,twin,x,(i,j)=>Mathf.Max(0,Vector3.Dot(n[i],(v[j]-v[i]).normalized)));
        for(int pass=0;pass<2;pass++){var y=(float[])x.Clone();Spread(v.Length,tri,twin,x,(i,j)=>y[j]);for(int i=0;i<x.Length;i++)x[i]=(x[i]+y[i])*.5f;}
        for(int i=0;i<x.Length;i++)x[i]=Mathf.Clamp(1.06f-x[i]*2.2f,.25f,1);
        return x;
    }
    // Average of f over the neighbours of every vertex, equal on both sides of a seam.
    static void Spread(int count,int[] tri,int[] twin,float[] into,Func<int,int,float> f)
    {
        var sum=new float[count];var hits=new int[count];
        for(int t=0;t<tri.Length;t+=3)for(int k=0;k<3;k++)
        {
            int i=tri[t+k],a=tri[t+(k+1)%3],b=tri[t+(k+2)%3];sum[i]+=f(i,a)+f(i,b);hits[i]+=2;
        }
        for(int i=0;i<count;i++)
        {
            float s=sum[i];int h=hits[i];for(int j=twin[i];j!=i;j=twin[j]){s+=sum[j];h+=hits[j];}
            into[i]=h>0?s/h:0;
        }
    }

    // Which skin lies under the hair. The head's own texture map is a neat fan around the face, so the hairline is read off in it.
    static float[] Roots(Vector3[] v,Vector2[] uv,int[] tri,Vector3[] hair,int[] hairTri)
    {
        const int Bins=64;int faces=hairTri.Length/3;
        var w=new float[v.Length];var a=new Vector3[faces];var e1=new Vector3[faces];var e2=new Vector3[faces];var q=new Vector3[faces];var near=new float[Bins];var far=new float[Bins];
        for(int f=0;f<faces;f++){a[f]=hair[hairTri[f*3]];e1[f]=hair[hairTri[f*3+1]]-a[f];e2[f]=hair[hairTri[f*3+2]]-a[f];a[f]=Skull-a[f];q[f]=Vector3.Cross(a[f],e1[f]);}
        for(int i=0;i<Bins;i++)near[i]=9;
        for(int i=0;i<v.Length;i++)
        {
            if(!Scalp(uv[i]))continue;
            var d=v[i]-Skull;float height=0;
            for(int f=0;f<faces;f++)
            {
                var c=Vector3.Cross(d,e2[f]);float det=Vector3.Dot(e1[f],c);if(det>-1e-9f&&det<1e-9f)continue;
                det=1/det;float s=Vector3.Dot(a[f],c)*det,t=Vector3.Dot(d,q[f])*det,r=Vector3.Dot(e2[f],q[f])*det;
                if(s>=0&&t>=0&&s+t<=1&&r<1.7f&&r>height)height=r;
            }
            if(height<.985f)continue; // a lock that dips under the skin does not draw the hairline
            w[i]=1;int bin=Bin(uv[i],Bins);float from=Radius(uv[i]);near[bin]=Mathf.Min(near[bin],from);far[bin]=Mathf.Max(far[bin],from);
        }
        // Gaps between locks belong to the hair too, and so do notches in the hairline.
        var line=(float[])near.Clone();
        for(int b=0;b<Bins;b++)
        {
            float sum=0;int hits=0;for(int o=-4;o<=4;o++){float x=near[(b+o+Bins)%Bins];if(x<9){sum+=x;hits++;}}
            if(hits>=6)line[b]=Mathf.Min(near[b],sum/hits+.004f);
        }
        near=line;
        for(int i=0;i<v.Length;i++)if(w[i]==0&&Scalp(uv[i]))
        {
            int b=Bin(uv[i],Bins),l=(b+Bins-1)%Bins,r=(b+1)%Bins;float d=Radius(uv[i]);
            if(d>Mathf.Min(near[b],Mathf.Max(near[l],near[r]))&&d<Mathf.Max(far[b],Mathf.Min(far[l],far[r])))w[i]=1;
        }
        var twin=Twins(v);var y=(float[])w.Clone();Spread(v.Length,tri,twin,w,(i,j)=>y[j]);
        for(int i=0;i<w.Length;i++)w[i]=(w[i]+y[i])*.5f;
        return w;
    }
    static Vector2 Fan(Vector2 uv)=>uv-new Vector2(.516f,.7f);
    static float Radius(Vector2 uv)=>Fan(uv).magnitude;
    static int Bin(Vector2 uv,int bins){var p=Fan(uv);return Mathf.Min(bins-1,(int)((Mathf.Atan2(p.x,p.y)/(2*Mathf.PI)+.5f)*bins));}
    static float Half(Vector2 uv)=>.516f-Mathf.Abs(uv.x-.516f); // both halves of the face as one
    static bool Scalp(Vector2 uv)=>uv.y>.45f&&Ear(uv)>1.05f;
    static float Ear(Vector2 uv)=>new Vector2((Half(uv)-.282f)/.030f,(uv.y-.675f)/.062f).magnitude;
    static float Spot(Vector2 uv,float x,float y,float r)=>Step(1,0,(new Vector2(Half(uv),uv.y)-new Vector2(x,y)).magnitude/r);

    static void Flesh(Vector3[] v,Vector2[] uv,float[] roots,Vector3[] suit,Color[] c)
    {
        // Collar and cuffs: where the suit begins it shades the skin.
        var rim=new List<Vector3>();
        foreach(var s in suit)if(s.y>1.47f&&Mathf.Abs(s.x)<.16f||Mathf.Abs(s.x)>.3f&&s.y>.93f&&s.y<1.06f)rim.Add(s);
        var lids=new List<Vector3>();
        for(int i=0;i<v.Length;i++)if(uv[i].y>.45f&&Mathf.Abs(Half(uv[i])-.455f)<.05f&&Mathf.Abs(uv[i].y-.747f)<.016f)lids.Add(v[i]);
        for(int i=0;i<v.Length;i++)
        {
            var u=uv[i];var k=c[i];bool head=u.y>.45f,hand=v[i].y<1.1f,eye=u.x<.17f&&u.y>.36f&&u.y<.43f&&v[i].y>1.7f;
            if(eye){k.b=Mathf.Lerp(.35f,1,Step(.0005f,.007f,Nearest(v[i],lids)));c[i]=k;continue;}
            if(head)
            {
                k.r=roots==null?0:roots[i];
                k.g=Mathf.Clamp01(.75f*Spot(u,.516f,.705f,.05f)+.55f*Spot(u,.425f,.685f,.075f)+.8f*Step(1.25f,.7f,Ear(u))+.35f*Spot(u,.516f,.60f,.05f)+.35f*Spot(u,.455f,.745f,.05f));
                k.a=Step(1.12f,.86f,new Vector2((u.x-.516f)/.038f,(u.y-.636f)/(u.y>.636f?.0195f:.0185f)).magnitude);
            }
            else if(hand&&u.x>.4f&&u.x<.7f)k.g=.25f+.5f*Step(.58f,.45f,u.x);
            if(head)k.b*=1-.8f*Mathf.Max(Spot(u,.5025f,.687f,.014f),Step(1.1f,.7f,new Vector2((u.x-.516f)/.031f,(u.y-.637f)/.006f).magnitude)); // nostrils, line of the mouth
            if(hand||v[i].y<1.63f)k.b*=Mathf.Lerp(.45f,1,Step(0,.03f,Nearest(v[i],rim)));
            c[i]=k;
        }
    }
    static float Nearest(Vector3 p,List<Vector3> points)
    {
        float best=1;foreach(var q in points){float d=(p-q).sqrMagnitude;if(d<best)best=d;}
        return Mathf.Sqrt(best);
    }

    // ---- textures, all tiling. Height becomes a slope in rg, so that the smaller mip levels flatten by themselves.
    static Texture2D Texture(string name,Color32[] pixels,int width,int aniso)
    {
        var t=new Texture2D(width,pixels.Length/width,TextureFormat.RGBA32,true,true){name=name,wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=aniso};
        t.SetPixels32(pixels);t.Apply(true,true);return t;
    }
    static Color32[] Slopes(float[] h,float[] extra,int n,float strength)
    {
        var c=new Color32[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            float dx=h[y*n+(x+1)%n]-h[y*n+(x+n-1)%n],dy=h[(y+1)%n*n+x]-h[(y+n-1)%n*n+x];
            c[y*n+x]=new Color32(Byte(.5f-dx*strength),Byte(.5f-dy*strength),Byte(h[y*n+x]),Byte(extra[y*n+x]));
        }
        return c;
    }
    static byte Byte(float x)=>(byte)(Mathf.Clamp01(x)*255+.5f);
    static float Hash(int x,int y){unchecked{uint h=(uint)(x*374761393+y*668265263);h=(h^(h>>13))*1274126177u;return ((h^(h>>16))&0xFFFF)/65535f;}}
    static float Noise(float x,float y,int px,int py) // repeats after px, py cells; x and y from zero up
    {
        int i=(int)x,j=(int)y;float u=x-i,v=y-j;u=u*u*(3-2*u);v=v*v*(3-2*v);
        int a=i%px,b=(a+1)%px,c=j%py,d=(c+1)%py;
        return Mathf.Lerp(Mathf.Lerp(Hash(a,c),Hash(b,c),u),Mathf.Lerp(Hash(a,d),Hash(b,d),u),v);
    }
    internal static Color32[] Weave(int n)
    {
        const int Threads=16;var h=new float[n*n];var e=new float[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            float u=(x+.5f)*Threads/n,v=(y+.5f)*Threads/n;int i=(int)u,j=(int)v;bool warp=((i+j)&1)==0;
            float across=Mathf.Sin(Mathf.PI*(warp?u-i:v-j)),along=Mathf.Sin(Mathf.PI*(warp?v-j:u-i));
            h[y*n+x]=across*(.45f+.45f*along)*(.85f+.15f*Hash(warp?i:j,warp?7:9));e[y*n+x]=Hash(i,j+31);
        }
        return Slopes(h,e,n,.8f);
    }
    internal static Color32[] Pores(int n)
    {
        var h=new float[n*n];var e=new float[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++)
        {
            float u=(float)x/n,v=(float)y/n,p=Noise(u*56,v*56,56,56),q=Noise(u*24+3*p,v*24,24,24);
            h[y*n+x]=.62f+.25f*(q-.5f)-.5f*p*p*p*p;
            e[y*n+x]=.6f*Noise(u*3,v*3,3,3)+.4f*Noise(u*9+5,v*9,9,9);
        }
        return Slopes(h,e,n,1.6f);
    }
    // r = lightness of a strand, g = how far its highlight is shifted, b = how short it ends
    internal static Color32[] Strands(int w,int h)
    {
        var c=new Color32[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            float v=(float)y/h,u=(float)x/w+.012f*(Noise(v*3,.5f,3,1)-.5f),fine=Noise(u*110,v*2,110,2),curl=Noise(u*26,v*2+7,26,2);
            c[y*w+x]=new Color32(Byte(.15f+.45f*fine+.4f*curl),Byte(.5f*Noise(u*60,v*4,60,4)+.5f*curl),Byte(.65f*Noise(u*17+.3f,.5f,17,1)+.35f*Noise(u*70,.5f,70,1)),255);
        }
        return c;
    }
    // The suit's texture is not readable, so the relief is drawn by the graphics chip and read back once.
    static Texture2D Relief(Texture2D suit)
    {
        int w=suit.width,h=suit.height;var m=new Material(Find("Hidden/PeakHeroRelief"));var rt=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        var before=RenderTexture.active;Graphics.Blit(suit,rt,m);RenderTexture.active=rt;
        var t=new Texture2D(w,h,TextureFormat.RGBA32,true,true){name="Hero suit relief",wrapMode=suit.wrapMode,filterMode=FilterMode.Trilinear,anisoLevel=4};
        t.ReadPixels(new Rect(0,0,w,h),0,0,false);t.Apply(true,true);
        RenderTexture.active=before;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.Destroy(m);return t;
    }
}
