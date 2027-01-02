using System.Collections.Generic;
using UnityEngine;

// At most eight active per-instance, readable meshes; shared traffic art is never mutated.
// On a pooled car's return the original mesh is restored and its private dent mesh disposed.
[DisallowMultipleComponent]
public sealed class VehiclePanelDamage : MonoBehaviour
{
    public const int InstanceBudget=8;
    static int live;
    public static int ActiveMeshCount=>live;
    public int DeformedVertices{get;private set;}
    public int Stage{get;private set;}
    MeshFilter filter;Mesh original,copy;Vector3[] baseline,vertices;
    readonly List<Vector4> wheels=new List<Vector4>();
    public bool Apply(Vector3 point,Vector3 direction,float healthFraction)
    {
        int next=healthFraction<=.35f?2:healthFraction<=.8f?1:0;
        if(next<=Stage)return false;
        Stage=next;bool glass=next==2;
        // Body geometry in the MIT Strada runtime mesh is readable; a wheel channel tags
        // wheel vertices. If a source model isn't readable, we still emit localized chips.
        if(!copy&&live<InstanceBudget)
        {
            float nearest=float.MaxValue;
            foreach(var f in GetComponentsInChildren<MeshFilter>(false))
            {
                var m=f.sharedMesh;if(!m||!m.isReadable||m.vertexCount<24||m.vertexCount>80000)continue;
                var r=f.GetComponent<Renderer>();if(!r||!r.enabled)continue;
                float score=(r.bounds.ClosestPoint(point)-point).sqrMagnitude;
                // Prefer the main car shell over a wheel/mirror/trailer.
                if(m.bounds.size.y<.5f||m.bounds.size.z<1.3f)score+=25;
                if(score>=nearest)continue;
                nearest=score;filter=f;original=m;
            }
            if(filter&&original)
            {
                copy=Instantiate(original);copy.name="Dented instance "+original.name;baseline=original.vertices;vertices=copy.vertices;
                if(original.name.StartsWith("Strada_")||original.name.StartsWith("Verona")||original.name.StartsWith("Viaggio"))original.GetUVs(1,wheels);
                filter.sharedMesh=copy;live++;
            }
        }
        if(copy&&filter)
        {
            var local=filter.transform.InverseTransformPoint(point);
            var inward=filter.transform.InverseTransformDirection(direction).normalized;
            if(inward.sqrMagnitude<.1f)inward=Vector3.forward;
            var bounds=original.bounds;
            // Contact might be on the simplified vehicle collider rather than the shell.
            local=bounds.ClosestPoint(local);
            float nearest=float.MaxValue;int best=-1;
            for(int i=0;i<baseline.Length;i++)
            {
                if(wheels.Count==baseline.Length&&wheels[i].w>.5f)continue;
                float d=(baseline[i]-local).sqrMagnitude;if(d>=nearest)continue;nearest=d;best=i;
            }
            if(best>=0)
            {
                var at=baseline[best];float radius=Mathf.Clamp(bounds.size.magnitude*.15f,.35f,.90f),deep=next==2?.24f:.12f;
                // Pull the local dent toward the car centre if hit direction is ambiguous.
                Vector3 toCenter=(bounds.center-at).normalized;if(Vector3.Dot(inward,toCenter)<.15f)inward=toCenter;
                int changed=0;
                for(int i=0;i<vertices.Length;i++)
                {
                    if(wheels.Count==baseline.Length&&wheels[i].w>.5f)continue;
                    float d=(baseline[i]-at).magnitude;
                    if(d>radius)continue;
                    float weight=1-d/radius;vertices[i]=baseline[i]+inward*(deep*weight*weight);changed++;
                }
                copy.vertices=vertices;copy.RecalculateBounds();copy.RecalculateNormals();DeformedVertices+=changed;
                point=filter.transform.TransformPoint(at);
            }
        }
        CityGame.Instance?.IncidentFx?.PanelImpact(point,direction,glass);
        return true;
    }
    public void Restore()
    {
        if(copy){if(filter&&filter.sharedMesh==copy)filter.sharedMesh=original;Destroy(copy);live=Mathf.Max(0,live-1);}
        filter=null;original=copy=null;baseline=vertices=null;wheels.Clear();Stage=DeformedVertices=0;
    }
    void OnDestroy()=>Restore();
}
