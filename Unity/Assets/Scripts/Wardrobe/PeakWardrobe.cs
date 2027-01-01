using System.Collections.Generic;
using UnityEngine;

// Changes the restored hero's appearance without touching its mesh, rig, eye or hair materials.
public sealed class PeakWardrobe : MonoBehaviour
{
    class Binding { public Renderer Renderer;public Material[] Original,Palette;public bool Cape; }
    readonly List<Binding> bindings=new List<Binding>();
    int preview=-1;
    bool initialized;
    public int ShownSuit=>preview>=0?preview:PeakProgression.EquippedSuit;
    public static PeakWardrobe Attach(GameObject hero)
    {
        var wardrobe=hero.GetComponent<PeakWardrobe>();
        if(!wardrobe)wardrobe=hero.AddComponent<PeakWardrobe>();
        wardrobe.Initialize();return wardrobe;
    }
    void Initialize()
    {
        if(initialized)return;
        initialized=true;
        var shader=Shader.Find("Peak/SuitPalette");
        foreach(var renderer in GetComponentsInChildren<Renderer>(true))
        {
            bool torso=renderer.gameObject.name=="Torso";
            bool cape=renderer.gameObject.name=="HeroCape"||renderer.gameObject.name=="Recovered flowing cape";
            if(!torso&&!cape)continue;
            var original=renderer.sharedMaterials;var copy=new Material[original.Length];
            for(int i=0;i<copy.Length;i++)
            {
                if(!original[i])continue;
                copy[i]=new Material(original[i]);
                if(torso&&shader){var tex=original[i].mainTexture;copy[i].shader=shader;copy[i].mainTexture=tex;}
            }
            bindings.Add(new Binding{Renderer=renderer,Original=original,Palette=copy,Cape=cape});
        }
        PeakProgression.Changed+=ProgressionChanged;Apply();
        Debug.Log("PeakWardrobe: "+PeakProgression.SuitCount+" reconstructed palettes, "+bindings.Count+" material renderers bound, "+PeakProgression.SkillCount+" skill upgrades");
    }
    public void PreviewSuit(int index){if(index<0||index>=PeakProgression.SuitCount)return;preview=index;Apply();}
    public void CancelPreview(){preview=-1;Apply();}
    void ProgressionChanged(){preview=-1;Apply();}
    void Apply()
    {
        if(!initialized)return;int i=ShownSuit;var suit=PeakProgression.SuitAt(i);
        foreach(var b in bindings)
        {
            if(!b.Renderer)continue;
            if(i==0){b.Renderer.sharedMaterials=b.Original;continue;}
            foreach(var m in b.Palette)
            {
                if(!m)continue;
                if(b.Cape){m.color=suit.Cape;if(m.HasProperty("_LiningColor"))m.SetColor("_LiningColor",suit.Lining);}
                else if(m.HasProperty("_BodyColor")){m.SetColor("_BodyColor",suit.Body);m.SetColor("_AccentColor",suit.Accent);}
                else m.color=suit.Body;
            }
            b.Renderer.sharedMaterials=b.Palette;
        }
    }
    void OnDestroy()
    {
        PeakProgression.Changed-=ProgressionChanged;
        foreach(var b in bindings){if(b.Renderer)b.Renderer.sharedMaterials=b.Original;foreach(var m in b.Palette)if(m)Destroy(m);}
    }
}
