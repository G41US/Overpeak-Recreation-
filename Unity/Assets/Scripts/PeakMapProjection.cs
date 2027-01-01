using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// NYC map image is north-up: world x is map east, world z is map north.
public static class PeakMapProjection
{
    public static Vector2 ToUV(Rect area,Vector3 world) => new Vector2((world.x-area.xMin)/Mathf.Max(.001f,area.width),(world.z-area.yMin)/Mathf.Max(.001f,area.height));
    public static Vector3 ToWorld(Rect area,Vector2 uv)=>new Vector3(area.xMin+uv.x*area.width,0,area.yMin+uv.y*area.height);
    public static Rect View(Vector2 center,float span,bool clamp)
    {
        span=Mathf.Clamp(span,.0001f,1);var p=center-Vector2.one*span*.5f;
        if(clamp)p=new Vector2(Mathf.Clamp(p.x,0,1-span),Mathf.Clamp(p.y,0,1-span));
        return new Rect(p,Vector2.one*span);
    }
    public static Vector2 InView(Vector2 uv,Rect view)=> (uv-view.position)/view.width;
    // The minimap has the same world metres per UI unit on both axes, including its road overlay.
    public static float MetresAcross(float altitude,float speed)
        => Mathf.Lerp(380,1500,Mathf.Clamp01(Mathf.Max((altitude-20)/340,(speed-15)/95)));
}

// Owns touch/drag/click for the expanded map. A drag never creates a waypoint.
public sealed class PeakMapViewport : MonoBehaviour,IBeginDragHandler,IDragHandler,IEndDragHandler,IPointerClickHandler,IScrollHandler
{
    public Action<Vector2> Panned;
    public Action<Vector2> Selected;
    public Action<float> Zoomed;
    RectTransform rect;
    bool dragging;
    float lastDragEnd=-10;
    Vector2 last;
    void Awake(){rect=(RectTransform)transform;}
    bool Local(PointerEventData e,out Vector2 p)=>RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,e.position,e.pressEventCamera,out p);
    public void OnBeginDrag(PointerEventData e){dragging=Local(e,out last);}
    public void OnDrag(PointerEventData e)
    {
        if(!dragging||!Local(e,out var p))return;
        var size=rect.rect.size;Panned?.Invoke(new Vector2((p.x-last.x)/size.x,(p.y-last.y)/size.y));last=p;
    }
    public void OnEndDrag(PointerEventData e){dragging=false;lastDragEnd=Time.unscaledTime;}
    public void OnPointerClick(PointerEventData e)
    {
        if(dragging||Time.unscaledTime-lastDragEnd<.12f||!Local(e,out var p))return;
        var r=rect.rect;Selected?.Invoke(new Vector2(Mathf.Clamp01((p.x-r.xMin)/r.width),Mathf.Clamp01((p.y-r.yMin)/r.height)));
    }
    public void OnScroll(PointerEventData e){if(Mathf.Abs(e.scrollDelta.y)>.01f)Zoomed?.Invoke(Mathf.Sign(e.scrollDelta.y));}
}

// Mesh arrow explicitly points north at zero degrees; z-axis rotation of -yaw points east for yaw=90.
public sealed class PeakMapArrow : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper h)
    {
        h.Clear();float k=Mathf.Min(rectTransform.rect.width,rectTransform.rect.height)*.48f;
        void Tri(Vector2 a,Vector2 b,Vector2 c,Color col)
        {int j=h.currentVertCount;h.AddVert(a*k,col,Vector2.zero);h.AddVert(b*k,col,Vector2.zero);h.AddVert(c*k,col,Vector2.zero);h.AddTriangle(j,j+1,j+2);}
        var edge=new Color(.02f,.07f,.13f,1);
        Tri(new Vector2(0,1),new Vector2(-.82f,-.86f),new Vector2(0,-.40f),edge);
        Tri(new Vector2(0,1),new Vector2(0,-.40f),new Vector2(.82f,-.86f),edge);
        Tri(new Vector2(0,.76f),new Vector2(-.56f,-.56f),new Vector2(0,-.22f),color);
        Tri(new Vector2(0,.76f),new Vector2(0,-.22f),new Vector2(.56f,-.56f),color);
    }
}
