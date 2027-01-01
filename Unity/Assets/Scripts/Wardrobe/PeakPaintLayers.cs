using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// One transparent paint layer per outfit and surface. Files are small (256x256)
// and separate from progression; only Save commits draft edits.
public static class PeakPaintLayers
{
    public const int Size=256;
    class Layer{public Texture2D Texture;public bool HasPaint;}
    static readonly Dictionary<string,Layer> layers=new Dictionary<string,Layer>();
    static string PathFor(string key)=>Path.Combine(Application.persistentDataPath,"WardrobePaint",key+".png");
    static Layer Load(string key)
    {
        if(layers.TryGetValue(key,out var l))return l;
        l=new Layer{Texture=new Texture2D(Size,Size,TextureFormat.RGBA32,false){name="Paint "+key,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear}};
        l.Texture.SetPixels32(new Color32[Size*Size]);l.Texture.Apply();
        try{string p=PathFor(key);if(File.Exists(p)){byte[] b=File.ReadAllBytes(p);if(b.Length<Size*Size*8&&l.Texture.LoadImage(b,false)&&l.Texture.width==Size&&l.Texture.height==Size){l.HasPaint=Nonempty(l.Texture.GetPixels32());}else{UnityEngine.Object.Destroy(l.Texture);l.Texture=new Texture2D(Size,Size,TextureFormat.RGBA32,false);l.Texture.SetPixels32(new Color32[Size*Size]);l.Texture.Apply();}}}catch(Exception e){Debug.LogWarning("Paint load: "+e.Message);}
        layers.Add(key,l);return l;
    }
    static bool Nonempty(Color32[] p){foreach(var c in p)if(c.a>0)return true;return false;}
    public static Texture2D Get(string key)=>Load(key).Texture;
    public static bool HasPaint(string key)=>Load(key).HasPaint;
    public static Color32[] Snapshot(string key)=>Get(key).GetPixels32();
    public static void Replace(string key,Color32[] p)
    {
        if(p.Length!=Size*Size)throw new ArgumentException("Paint size");
        var l=Load(key);l.Texture.SetPixels32(p);l.Texture.Apply();l.HasPaint=Nonempty(p);
    }
    public static bool Save(string key)
    {
        try{string p=PathFor(key);Directory.CreateDirectory(Path.GetDirectoryName(p));if(!HasPaint(key)){if(File.Exists(p))File.Delete(p);return true;}string tmp=p+".tmp";File.WriteAllBytes(tmp,Get(key).EncodeToPNG());if(File.Exists(p))File.Replace(tmp,p,null);else File.Move(tmp,p);return true;}
        catch(Exception e){Debug.LogWarning("Paint save: "+e.Message);return false;}
    }
    public static void Stamp(Color32[] p,int x,int y,int radius,Color32 color,bool erase,bool mirror)
    {
        void Dot(int cx){for(int dy=-radius;dy<=radius;dy++)for(int dx=-radius;dx<=radius;dx++){int a=cx+dx,b=y+dy;if(a<0||a>=Size||b<0||b>=Size||dx*dx+dy*dy>radius*radius)continue;p[b*Size+a]=erase?new Color32(0,0,0,0):color;}}
        Dot(x);if(mirror)Dot(Size-1-x);
    }
    public static void Stroke(Color32[] p,Vector2Int a,Vector2Int b,int radius,Color32 color,bool erase,bool mirror)
    {
        int steps=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)/Mathf.Max(1,radius*.45f)));
        for(int i=0;i<=steps;i++){var k=Vector2.Lerp(a,b,i/(float)steps);Stamp(p,Mathf.RoundToInt(k.x),Mathf.RoundToInt(k.y),radius,color,erase,mirror);}
    }
    public static void Fill(Color32[] p,Color32 color){for(int i=0;i<p.Length;i++)p[i]=color;}
#if PEAK_AUTOTEST
    public static bool PolicySelfTest()
    {
        var p=new Color32[Size*Size];var red=new Color32(255,0,0,255);
        Stroke(p,new Vector2Int(20,20),new Vector2Int(50,20),4,red,false,true);
        if(p[20*Size+35].r!=255||p[20*Size+Size-1-35].r!=255||p[0].a!=0)return false;
        Stamp(p,35,20,3,red,true,true);if(p[20*Size+35].a!=0||p[20*Size+Size-1-35].a!=0)return false;
        Fill(p,red);return p[0].a==255&&p[p.Length-1].r==255;
    }
#endif
}
