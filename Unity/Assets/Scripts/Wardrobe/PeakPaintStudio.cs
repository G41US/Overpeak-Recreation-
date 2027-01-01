using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// Self-contained overlay on the parent's already paused wardrobe page.
// A draft previews on the equipped/previewed hero; Back discards unsaved edits.
public sealed class PeakPaintStudio : MonoBehaviour
{
    PeakWardrobe wardrobe;Action close;
    bool cape,erase,mirror,closed;
    int brush=9;Color32 color=new Color32(215,42,57,255);
    Color32[] original,pixels;string key;Texture2D guide;
    RawImage preview,guideImage;Text status,surface;Image swatch;Text mode,mirrorText;
    Slider red,green,blue;Font font;RectTransform panel;
    public static PeakPaintStudio Open(PeakWardrobe wardrobe,Transform parent,Action onClose)
    {
        if(!wardrobe||!parent)return null;
        var obj=new GameObject("Suit paint studio",typeof(RectTransform),typeof(Image),typeof(PeakPaintStudio));
        obj.transform.SetParent(parent,false);var ui=obj.GetComponent<PeakPaintStudio>();
        ui.wardrobe=wardrobe;ui.close=onClose;ui.Create();return ui;
    }
    RectTransform Box(string name,Transform parent,Vector2 p,Vector2 s)
    {
        var o=new GameObject(name,typeof(RectTransform));o.transform.SetParent(parent,false);var t=o.GetComponent<RectTransform>();
        t.anchorMin=t.anchorMax=new Vector2(.5f,.5f);t.pivot=new Vector2(.5f,.5f);t.anchoredPosition=p;t.sizeDelta=s;return t;
    }
    Text Label(string name,Transform parent,string title,Vector2 p,Vector2 size,int px=17)
    {
        var t=Box(name,parent,p,size).gameObject.AddComponent<Text>();t.font=font;t.fontSize=px;t.color=Color.white;t.alignment=TextAnchor.MiddleCenter;t.text=title;t.raycastTarget=false;return t;
    }
    Button ButtonAt(string label,Vector2 p,Vector2 size,Action action)
    {
        var t=Box(label,panel,p,size);var image=t.gameObject.AddComponent<Image>();image.color=new Color(.15f,.21f,.31f,1);
        var button=t.gameObject.AddComponent<Button>();button.targetGraphic=image;
        Label("Text",t,label,Vector2.zero,size,16);button.onClick.AddListener(()=>action());return button;
    }
    Slider ColorSlider(string name,Vector2 p,float value,Action<float> changed)
    {
        var t=Box(name,panel,p,new Vector2(115,22));var bg=t.gameObject.AddComponent<Image>();bg.color=new Color(.21f,.25f,.32f,1);
        var fill=Box("Fill",t,Vector2.zero,new Vector2(115,12));var fi=fill.gameObject.AddComponent<Image>();fi.color=name=="R"?new Color(.8f,.2f,.2f):name=="G"?new Color(.2f,.8f,.2f):new Color(.2f,.4f,.9f);
        var handle=Box("Handle",t,Vector2.zero,new Vector2(12,22));var hi=handle.gameObject.AddComponent<Image>();hi.color=Color.white;
        var slider=t.gameObject.AddComponent<Slider>();slider.fillRect=fill;slider.handleRect=handle;slider.targetGraphic=hi;slider.minValue=0;slider.maxValue=255;slider.wholeNumbers=true;slider.value=value;slider.onValueChanged.AddListener(v=>changed(v));return slider;
    }
    void Create()
    {
        font=Resources.Load<Font>("UI/Medium");if(!font)font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        panel=(RectTransform)transform;panel.anchorMin=panel.anchorMax=new Vector2(.5f,.5f);panel.sizeDelta=new Vector2(560,420);panel.anchoredPosition=Vector2.zero;
        GetComponent<Image>().color=new Color(.045f,.065f,.095f,.99f);
        Label("Title",panel,"CUSTOM PAINT STUDIO",new Vector2(0,185),new Vector2(530,36),21);
        var frame=Box("UV canvas",panel,new Vector2(-126,5),new Vector2(256,256));var bg=frame.gameObject.AddComponent<Image>();bg.color=new Color(.27f,.29f,.33f);
        var g=Box("UV guide",frame,Vector2.zero,new Vector2(256,256));guideImage=g.gameObject.AddComponent<RawImage>();guideImage.raycastTarget=false;
        var art=Box("Paint layer",frame,Vector2.zero,new Vector2(256,256));preview=art.gameObject.AddComponent<RawImage>();preview.raycastTarget=true;
        var pointer=art.gameObject.AddComponent<PeakPaintPointer>();pointer.studio=this;pointer.rect=art;
        surface=Label("Surface",panel,"",new Vector2(-125,-150),new Vector2(260,25),15);
        status=Label("Status",panel,"",new Vector2(0,-173),new Vector2(530,21),14);
        ButtonAt("Body / Cape",new Vector2(135,130),new Vector2(170,34),ToggleSurface);
        mode=ButtonAt("Brush",new Vector2(89,90),new Vector2(76,32),()=>{erase=!erase;mode.text=erase?"Erase":"Brush";}).GetComponentInChildren<Text>();
        mirrorText=ButtonAt("Mirror off",new Vector2(182,90),new Vector2(98,32),()=>{mirror=!mirror;mirrorText.text=mirror?"Mirror on":"Mirror off";}).GetComponentInChildren<Text>();
        swatch=Box("Current colour",panel,new Vector2(201,30),new Vector2(38,38)).gameObject.AddComponent<Image>();swatch.color=color;
        red=ColorSlider("R",new Vector2(115,54),color.r,v=>{color.r=(byte)v;swatch.color=color;});
        green=ColorSlider("G",new Vector2(115,27),color.g,v=>{color.g=(byte)v;swatch.color=color;});
        blue=ColorSlider("B",new Vector2(115,0),color.b,v=>{color.b=(byte)v;swatch.color=color;});
        ButtonAt("Size −",new Vector2(89,-35),new Vector2(76,28),()=>{brush=Mathf.Max(2,brush-3);status.text="Brush radius: "+brush;});
        ButtonAt("Size +",new Vector2(182,-35),new Vector2(98,28),()=>{brush=Mathf.Min(40,brush+3);status.text="Brush radius: "+brush;});
        ButtonAt("Fill",new Vector2(89,-70),new Vector2(76,30),()=>{PeakPaintLayers.Fill(pixels,color);UpdatePreview();});
        ButtonAt("Reset",new Vector2(182,-70),new Vector2(98,30),()=>{Array.Clear(pixels,0,pixels.Length);UpdatePreview();});
        ButtonAt("Pick colour",new Vector2(135,-108),new Vector2(170,30),()=>{pick=true;status.text="Tap the painted canvas to sample a colour";});
        ButtonAt("Save",new Vector2(89,-145),new Vector2(76,32),Save);
        ButtonAt("Back",new Vector2(182,-145),new Vector2(98,32),Exit);
        Select(false);
    }
    Texture2D CreateGuide(bool cape)
    {
        int n=PeakPaintLayers.Size;var t=new Texture2D(n,n,TextureFormat.RGBA32,false);var p=new Color32[n*n];
        for(int y=0;y<n;y++)for(int x=0;x<n;x++){byte b=(byte)(((x/16+y/16)%2==0)?68:83);if(x==n/2||y==n/2)b=112;p[y*n+x]=new Color32(b,b,b,255);}
        var uv=wardrobe.PaintUv(cape);
        void Line(Vector2 a,Vector2 b)
        {
            // Ignore multi-tile UV edges. A bounded guide is a visual aid, not a texture remap.
            if(Mathf.Abs(a.x-b.x)>.5f||Mathf.Abs(a.y-b.y)>.5f)return;
            int count=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(a,b)*n));
            for(int j=0;j<=count;j++){var v=Vector2.Lerp(a,b,j/(float)count);int x=Mathf.Clamp((int)(v.x*n),0,n-1),y=Mathf.Clamp((int)(v.y*n),0,n-1);p[y*n+x]=new Color32(114,128,150,255);}
        }
        for(int i=0;i+2<uv.Length;i+=3){Line(uv[i],uv[i+1]);Line(uv[i+1],uv[i+2]);Line(uv[i+2],uv[i]);}
        t.SetPixels32(p);t.Apply();return t;
    }
    bool pick,drawing;Vector2Int last;
    void Select(bool newCape)
    {
        cape=newCape;if(guide)Destroy(guide);guide=CreateGuide(cape);guideImage.texture=guide;key=wardrobe.SurfaceKey(cape);pixels=PeakPaintLayers.Snapshot(key);original=(Color32[])pixels.Clone();preview.texture=wardrobe.CurrentPaint(cape);
        surface.text=PeakProgression.SuitAt(wardrobe.ShownSuit).Name+" • "+(cape?"Cape":"Body")+" UV";status.text="Paint is applied to the 3D suit. Save to keep it.";
    }
    void ToggleSurface()
    {
        if(!wardrobe.HasPaintSurface(!cape)){status.text="This outfit has no "+(!cape?"cape":"body")+" surface.";return;}
        if(!Equal(pixels,original)){status.text="Save this layer before switching, or Back to discard.";return;}Select(!cape);
    }
    static bool Equal(Color32[] a,Color32[] b){if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(!a[i].Equals(b[i]))return false;return true;}
    void UpdatePreview(){PeakPaintLayers.Replace(key,pixels);wardrobe.RefreshPaint();}
    public void Draw(Vector2 uv,bool start)
    {
        int n=PeakPaintLayers.Size;var next=new Vector2Int(Mathf.Clamp((int)(uv.x*n),0,n-1),Mathf.Clamp((int)(uv.y*n),0,n-1));
        if(start&&pick){pick=false;var c=pixels[next.y*n+next.x];if(c.a!=0){color=c;red.value=c.r;green.value=c.g;blue.value=c.b;swatch.color=c;}status.text="Colour selected";drawing=false;return;}
        if(!start&&!drawing)return;if(start){drawing=true;last=next;}
        PeakPaintLayers.Stroke(pixels,last,next,brush,color,erase,mirror);last=next;UpdatePreview();
    }
    public void EndStroke(){drawing=false;}
    void Save(){if(PeakPaintLayers.Save(key)){original=(Color32[])pixels.Clone();status.text="Saved to this outfit.";}else status.text="Could not save. Your draft remains open.";}
    void Exit(){if(!closed){closed=true;if(!Equal(pixels,original)){PeakPaintLayers.Replace(key,original);wardrobe.RefreshPaint();}Destroy(gameObject);close?.Invoke();}}
    void OnDestroy(){if(!closed&&original!=null&&wardrobe){PeakPaintLayers.Replace(key,original);wardrobe.RefreshPaint();}if(guide)Destroy(guide);}
}
public sealed class PeakPaintPointer : MonoBehaviour,IPointerDownHandler,IDragHandler,IPointerUpHandler
{
    public PeakPaintStudio studio;public RectTransform rect;
    void At(PointerEventData e,bool start){if(RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,e.position,e.pressEventCamera,out var p))studio.Draw(new Vector2((p.x-rect.rect.xMin)/rect.rect.width,(p.y-rect.rect.yMin)/rect.rect.height),start);}
    public void OnPointerDown(PointerEventData e)=>At(e,true);
    public void OnDrag(PointerEventData e)=>At(e,false);
    public void OnPointerUp(PointerEventData e)=>studio.EndStroke();
}
