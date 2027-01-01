using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

// Original outfit renderer geometry retargeted to the existing 65-bone hero.
// The source uses unavailable material/shader definitions: palette/material shading is reconstructed.
[DefaultExecutionOrder(120)]
public sealed class PeakWardrobe : MonoBehaviour
{
    [Serializable] class Catalog {public Outfit[] outfits;}
    [Serializable] class Outfit {public string id; public int source,parts; public bool hair,body,cape;}
    [Serializable] class Pack {public Part[] parts;}
    [Serializable] class Part {public string name;public int renderer,source;public bool cape;public float[] pos,norm,uv,weights;public int[] bones,tri,cuts;public SourceMaterial[] materials;}
    [Serializable] class SourceMaterial {public int source;public string texture;}
    class Binding {public Renderer Renderer;public Material[] Original,Palette;public bool Cape;}
    class Extra {public GameObject Object;public Mesh Mesh;public Material[] Materials;public bool Cape;public Vector3[] Rest,Working;public float Bend;}
    readonly List<Binding> bindings=new List<Binding>();
    readonly List<Extra> extras=new List<Extra>();
    readonly Dictionary<string,Outfit> catalog=new Dictionary<string,Outfit>();
    SkinnedMeshRenderer baseBody;Renderer baseHair,baseSkin;Material[] originalSkin,skinCopies;
    int preview=-1,loaded=-2;bool initialized;
    public int ShownSuit=>preview>=0?preview:PeakProgression.EquippedSuit;
    public int ActiveOriginalParts=>extras.Count;
    public int TemplateCount=>catalog.Count;
    public static PeakWardrobe Attach(GameObject hero){var w=hero.GetComponent<PeakWardrobe>();if(!w)w=hero.AddComponent<PeakWardrobe>();w.Initialize();return w;}
    void Initialize()
    {
        if(initialized)return;initialized=true;
        var text=Resources.Load<TextAsset>("Wardrobe/Geometry/catalog");
        if(text)foreach(var outfit in JsonUtility.FromJson<Catalog>(text.text).outfits)catalog.Add(outfit.id,outfit);
        foreach(var renderer in GetComponentsInChildren<Renderer>(true))
        {
            bool torso=renderer.gameObject.name=="Torso",cape=renderer.gameObject.name=="HeroCape"||renderer.gameObject.name=="Recovered flowing cape";
            if(renderer.gameObject.name=="Hair")baseHair=renderer;if(renderer.gameObject.name=="Skin"){baseSkin=renderer;originalSkin=renderer.sharedMaterials;skinCopies=new Material[originalSkin.Length];for(int k=0;k<skinCopies.Length;k++)skinCopies[k]=new Material(originalSkin[k]);}
            if(torso)baseBody=renderer as SkinnedMeshRenderer;
            if(!torso&&!cape)continue;
            var original=renderer.sharedMaterials;var copy=new Material[original.Length];
            for(int i=0;i<copy.Length;i++){if(!original[i])continue;copy[i]=new Material(original[i]);if(torso)copy[i].SetFloat("_Palette",1);}
            bindings.Add(new Binding{Renderer=renderer,Original=original,Palette=copy,Cape=cape});
        }
        PeakProgression.Changed+=ProgressionChanged;Apply();
        Debug.Log("PeakWardrobe: "+catalog.Count+" original outfit templates, "+bindings.Count+" classic material renderers bound");
    }
    public void PreviewSuit(int index){if(index<0||index>=PeakProgression.SuitCount)return;preview=index;Apply();}
    public void CancelPreview(){preview=-1;Apply();}
    void ProgressionChanged(){preview=-1;Apply();}
    public bool HasPaintSurface(bool cape)
    {
        foreach(var b in bindings)if(b.Cape==cape&&b.Renderer&&b.Renderer.enabled)return true;
        foreach(var x in extras)if(x.Cape==cape&&x.Object)return true;
        return false;
    }
    public string SurfaceKey(bool cape)=>PeakProgression.SuitAt(ShownSuit).Id+(cape?"_cape":"_body");
    public Texture2D CurrentPaint(bool cape)=>PeakPaintLayers.Get(SurfaceKey(cape));
    public void RefreshPaint()=>ApplyPaint();
    static Vector3 V(float[] a,int k)=>new Vector3(a[k],a[k+1],a[k+2]);
    void ClearExtras()
    {
        foreach(var x in extras){if(x.Object){x.Object.SetActive(false);Destroy(x.Object);}if(x.Mesh)Destroy(x.Mesh);foreach(var m in x.Materials)if(m)Destroy(m);}
        extras.Clear();
    }
    void Apply()
    {
        if(!initialized)return;int i=ShownSuit;var suit=PeakProgression.SuitAt(i);
        if(loaded!=i)
        {
            ClearExtras();loaded=i;catalog.TryGetValue(suit.Id,out Outfit outfit);
            bool ok=outfit!=null&&baseBody;
            if(ok&&outfit.parts>0)
            {
                try{var data=Resources.Load<TextAsset>("Wardrobe/Geometry/"+suit.Id);if(!data)throw new InvalidOperationException("missing outfit");using var compressed=new MemoryStream(data.bytes);using var gz=new GZipStream(compressed,CompressionMode.Decompress);using var reader=new StreamReader(gz);var pack=JsonUtility.FromJson<Pack>(reader.ReadToEnd());foreach(var part in pack.parts)Build(part,suit);Resources.UnloadAsset(data);}
                catch(Exception ex){Debug.LogError("Outfit "+suit.Id+": "+ex.Message);ClearExtras();ok=false;}
            }
            if(baseHair)baseHair.enabled=!ok||outfit.hair;
            if(baseSkin)
            {
                if(suit.Id=="blank"||suit.Id=="bleak"||suit.Id=="cosmic")
                {
                    skinCopies[0].color=suit.Id=="blank"?new Color(.025f,.025f,.025f):suit.Id=="bleak"?new Color(.74f,.74f,.74f):new Color(.14f,.22f,.34f);
                    skinCopies[0].SetColor("_Hair",skinCopies[0].color);
                    baseSkin.sharedMaterials=skinCopies;
                }
                else baseSkin.sharedMaterials=originalSkin;
            }
            foreach(var b in bindings)if(b.Renderer)b.Renderer.enabled=!ok||(b.Cape?outfit.cape:outfit.body);
        }
        foreach(var b in bindings)
        {
            if(!b.Renderer)continue;
            if(i==0){b.Renderer.sharedMaterials=b.Original;continue;}
            foreach(var m in b.Palette)
            {
                if(!m)continue;
                if(b.Cape)m.color=suit.Cape;
                else if(m.HasProperty("_BodyColor")){m.SetColor("_BodyColor",suit.Body);m.SetColor("_AccentColor",suit.Accent);}
                else m.color=suit.Body;
            }
            b.Renderer.sharedMaterials=b.Palette;
        }
        ApplyPaint();
    }
    void Build(Part p,PeakProgression.Suit suit)
    {
        int n=p.pos.Length/3;if(n==0||p.norm.Length!=n*3||p.weights.Length!=n*4||p.bones.Length!=n*4||p.uv.Length!=n*2)throw new InvalidOperationException("invalid part "+p.name);
        var m=new Mesh{name="Original 0.72 "+p.name+" #"+p.source,indexFormat=n>65000?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};
        var obj=new GameObject(m.name);obj.transform.SetParent(baseBody.transform.parent,false);
        var mats=new Material[p.cuts.Length];var extra=new Extra{Object=obj,Mesh=m,Materials=mats,Cape=p.cape};extras.Add(extra);
        var pos=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];var weights=new BoneWeight[n];
        for(int i=0;i<n;i++){int k=i*4;pos[i]=V(p.pos,i*3);normals[i]=V(p.norm,i*3);uv[i]=new Vector2(p.uv[i*2],p.uv[i*2+1]);weights[i]=new BoneWeight{boneIndex0=p.bones[k],boneIndex1=p.bones[k+1],boneIndex2=p.bones[k+2],boneIndex3=p.bones[k+3],weight0=p.weights[k],weight1=p.weights[k+1],weight2=p.weights[k+2],weight3=p.weights[k+3]};}
        m.vertices=pos;m.normals=normals;m.uv=uv;m.boneWeights=weights;m.bindposes=baseBody.sharedMesh.bindposes;m.subMeshCount=p.cuts.Length;
        int at=0;for(int k=0;k<p.cuts.Length;k++)
        {
            m.SetTriangles(p.tri,at,p.cuts[k],k,false);at+=p.cuts[k];
            var shader=Shader.Find("Peak/OutfitCloth");if(!shader)throw new InvalidOperationException("OutfitCloth shader missing");
            var material=mats[k]=new Material(shader){name="Reconstructed original material #"+p.materials[k].source};
            int source=p.materials[k].source;
            material.color=p.cape?suit.Cape:source==262||source==280||source==274||source==269?suit.Accent:suit.Body;
            if(source==276||source==277||source==280){material.SetFloat("_Metallic",.6f);material.SetFloat("_Glossiness",.62f);}
            if(!string.IsNullOrEmpty(p.materials[k].texture)){var t=Resources.Load<Texture2D>("Wardrobe/Geometry/"+p.materials[k].texture);if(t){material.mainTexture=t;material.SetFloat("_MaskMode",1);material.SetColor("_AccentColor",p.cape?suit.Lining:suit.Accent);}}
        }
        m.RecalculateBounds();
        if(p.cape){extra.Rest=pos;extra.Working=(Vector3[])pos.Clone();m.MarkDynamic();}
        var skin=obj.AddComponent<SkinnedMeshRenderer>();skin.sharedMesh=m;skin.bones=baseBody.bones;skin.rootBone=baseBody.rootBone;skin.sharedMaterials=mats;skin.quality=SkinQuality.Bone4;skin.localBounds=new Bounds(Vector3.up,Vector3.one*5);skin.updateWhenOffscreen=true;
    }
    // Original cape shapes have different sheet lengths; a bounded secondary bend keeps
    // the retargeted sheet anchored at the shoulders without changing hood/collar geometry.
    // The classic hero retains its existing full cloth simulator.
    void LateUpdate()
    {
        if(Time.deltaTime<=0)return;var player=GetComponent<PeakPlayer>();if(!player)return;
        foreach(var x in extras)
        {
            if(!x.Cape||x.Rest==null)continue;
            float speed=player.Speed;
            x.Bend=Mathf.Lerp(x.Bend,Mathf.Lerp(.72f,.06f,Mathf.Clamp01(speed/45f)),1-Mathf.Exp(-6f*Time.deltaTime));
            for(int i=0;i<x.Rest.Length;i++)
            {
                var v=x.Rest[i];float d=Mathf.Clamp01((-v.z-.13f)/.8f);float p=d*d*x.Bend;
                var pivot=new Vector3(v.x,1.52f,-.09f);
                v=pivot+Quaternion.Euler(-p*48f,0,0)*(v-pivot);
                v.x+=Mathf.Sin(Time.time*3.5f+d*4)*.025f*d*d;
                x.Working[i]=v;
            }
            x.Mesh.vertices=x.Working;x.Mesh.RecalculateNormals();
        }
    }
    public Vector2[] PaintUv(bool cape)
    {
        var points=new List<Vector2>();
        void Collect(Mesh m){if(!m)return;var uv=m.uv;var tri=m.triangles;for(int i=0;i+2<tri.Length;i+=3){points.Add(uv[tri[i]]);points.Add(uv[tri[i+1]]);points.Add(uv[tri[i+2]]);}}
        foreach(var b in bindings)if(b.Cape==cape&&b.Renderer&&b.Renderer.enabled){if(b.Renderer is SkinnedMeshRenderer skin)Collect(skin.sharedMesh);else if(b.Renderer.TryGetComponent<MeshFilter>(out var f))Collect(f.sharedMesh);}
        foreach(var x in extras)if(x.Cape==cape)Collect(x.Mesh);
        return points.ToArray();
    }
    void ApplyPaint()
    {
        if(!initialized)return;
        foreach(var b in bindings)
        {
            if(!b.Renderer||!b.Renderer.enabled)continue;
            var paint=PeakPaintLayers.Get(SurfaceKey(b.Cape));bool on=PeakPaintLayers.HasPaint(SurfaceKey(b.Cape));
            // Use an owned copy for even the default suit. The base material objects remain unmodified.
            if(ShownSuit==0&&!on){b.Renderer.sharedMaterials=b.Original;continue;}
            for(int k=0;k<b.Palette.Length;k++)
            {
                var m=b.Palette[k];if(!m)continue;
                string shaderName=b.Cape?"Peak/PaintedHeroCape":"Peak/PaintedHeroSuit";
                var shader=Shader.Find(shaderName);if(shader)m.shader=shader;
                if(!b.Cape)m.SetFloat("_Palette",ShownSuit==0?0:1);
                if(b.Cape)m.color=ShownSuit==0?b.Original[k].color:PeakProgression.SuitAt(ShownSuit).Cape;
                m.SetTexture("_PaintTex",paint);m.SetFloat("_PaintEnabled",on?1:0);
            }
            b.Renderer.sharedMaterials=b.Palette;
        }
        foreach(var x in extras)
        {
            var key=SurfaceKey(x.Cape);var paint=PeakPaintLayers.Get(key);bool on=PeakPaintLayers.HasPaint(key);
            foreach(var m in x.Materials){m.SetTexture("_PaintTex",paint);m.SetFloat("_PaintEnabled",on?1:0);}
        }
    }
#if PEAK_AUTOTEST
    public bool VerifyOriginalOutfits()
    {
        if(catalog.Count!=14||!baseBody)return false;
        int previous=preview;int total=0;bool valid=true;
        try
        {
            for(int i=0;i<PeakProgression.SuitCount;i++)
            {
                PreviewSuit(i);var suit=PeakProgression.SuitAt(i);
                if(!catalog.TryGetValue(suit.Id,out var entry)||extras.Count!=entry.parts){valid=false;break;}
                total+=extras.Count;
                foreach(var x in extras)
                {
                    if(!x.Object.TryGetComponent<SkinnedMeshRenderer>(out var skin)||skin.bones.Length!=65||skin.sharedMesh.vertexCount<100){valid=false;break;}
                    if(x.Mesh.bindposes.Length!=65){valid=false;break;}
                }
            }
        }
        finally{preview=previous;Apply();}
        return valid&&total==19&&PeakPaintLayers.PolicySelfTest();
    }
#endif
    void OnDestroy()
    {
        PeakProgression.Changed-=ProgressionChanged;ClearExtras();if(baseSkin)baseSkin.sharedMaterials=originalSkin;if(skinCopies!=null)foreach(var m in skinCopies)if(m)Destroy(m);
        foreach(var b in bindings){if(b.Renderer)b.Renderer.sharedMaterials=b.Original;foreach(var m in b.Palette)if(m)Destroy(m);}
    }
}
