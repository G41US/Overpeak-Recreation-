using System.Collections.Generic;
using UnityEngine;
using OverPeak.World;

// Equippable powers in free roam. The base heat beam and lift/throw remain defaults.
public static class PeakPowerLoadout
{
    public enum BeamMode { Heat, Ice }
    public enum SignatureMode { LiftAndThrow, ForceWave, GroundSlam }
    const string BeamKey="peak.power.beam",SignatureKey="peak.power.signature";
    static readonly Collider[] targets=new Collider[96];
    static readonly HashSet<int> seen=new HashSet<int>();
    public static BeamMode SelectedBeam=>(BeamMode)Mathf.Clamp(PlayerPrefs.GetInt(BeamKey,0),0,1);
    public static SignatureMode SelectedSignature=>(SignatureMode)Mathf.Clamp(PlayerPrefs.GetInt(SignatureKey,0),0,2);
    public static string BeamName=>SelectedBeam==BeamMode.Ice?"Ice vision":"Heat vision";
    public static string SignatureName=>SelectedSignature==SignatureMode.ForceWave?"Force wave":SelectedSignature==SignatureMode.GroundSlam?"Ground slam":"Lift & throw";
    public static void SetBeam(int mode){PlayerPrefs.SetInt(BeamKey,Mathf.Clamp(mode,0,1));PlayerPrefs.Save();}
    public static void SetSignature(int mode){PlayerPrefs.SetInt(SignatureKey,Mathf.Clamp(mode,0,2));PlayerPrefs.Save();}
    public static float BeamDamageScale=>SelectedBeam==BeamMode.Ice?.45f:1;
    public static Color BeamCoreColor=>SelectedBeam==BeamMode.Ice?new Color(.72f,.95f,1,1):new Color(1,.92f,.56f,1);
    public static Color BeamGlowColor=>SelectedBeam==BeamMode.Ice?new Color(.12f,.63f,1,.50f):new Color(1,.22f,.04f,.38f);
    // Returns true if an ice hit was handled non-destructively, in lieu of the normal damaging beam.
    public static bool OnBeamContact(Collider hit,Vector3 point,Vector3 normal)
    {
        bool ice=SelectedBeam==BeamMode.Ice;
        CityGame.Instance?.IncidentFx?.BeamContact(hit,point,normal,ice);
        if(!ice||!hit)return false;
        var actor=hit.GetComponentInParent<CityInteractable>();
        if(!actor||actor.IsHeld||actor.VisualDestroyed)return false;
        actor.Freeze(3.2f);return true;
    }
    public static void OnForceContact(Collider hit,Vector3 point){if(hit)CityGame.Instance?.IncidentFx?.Burst(point,false);}
    // Return true to consume the existing signature control; false retains lift/throw.
    public static bool TrySignature(PeakPlayer hero)
    {
        var mode=SelectedSignature;if(mode==SignatureMode.LiftAndThrow||!hero||hero.Holding)return false;
        bool slam=mode==SignatureMode.GroundSlam;var origin=hero.transform.position+Vector3.up;
        if(slam){if(!Physics.Raycast(origin,Vector3.down,out var floor,9,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)){CityGame.Instance?.Say("Ground slam requires a nearby surface");return true;}origin=floor.point+Vector3.up*.12f;}
        Vector3 ahead=hero.View?hero.View.transform.forward:hero.transform.forward;
        float reach=slam?14:16;Vector3 center=slam?origin:origin+ahead*6;
        int count=Physics.OverlapSphereNonAlloc(center,reach,targets,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);seen.Clear();int affected=0;
        for(int i=0;i<count&&affected<16;i++)
        {
            var hit=targets[i];if(!hit||hit.transform.IsChildOf(hero.transform))continue;
            Vector3 point=hit.ClosestPoint(origin);Vector3 delta=point-origin;
            if(delta.sqrMagnitude>reach*reach||(!slam&&Vector3.Dot(ahead,delta.normalized)<.16f))continue;
            var actor=hit.GetComponentInParent<CityInteractable>();var drone=hit.GetComponentInParent<PatrolDrone>();var breakable=hit.GetComponentInParent<CityBreakableSection>();
            Component root=actor?(Component)actor:drone?(Component)drone:breakable;if(!root||!seen.Add(root.GetInstanceID()))continue;
            Vector3 impulse=(delta.normalized+Vector3.up*.14f).normalized;
            if(actor)actor.Impact(slam?45:32,impulse,point);
            else if(drone)drone.React(slam?55:38,impulse);
            else if(breakable)breakable.Impact(slam?80:55,point,impulse);
            OnForceContact(hit,point);affected++;
        }
        var fx=CityGame.Instance?.IncidentFx;if(fx){var wave=fx.GetComponent<PeakPowerWave>();if(!wave)wave=fx.gameObject.AddComponent<PeakPowerWave>();wave.Fire(origin,slam?Vector3.up:ahead,reach,slam);}
        if(affected>0)CityGame.Instance?.Life?.ReportCrime(origin,32);
        return true;
    }
}

// A single reusable signature-effect ring. No per-actor or per-frame allocation.
public sealed class PeakPowerWave : MonoBehaviour
{
    LineRenderer line;Material material;float age=-1,range;Vector3 position,axisA,axisB;
    void Awake()
    {
        var go=new GameObject("Signature shockwave");go.transform.SetParent(transform,false);line=go.AddComponent<LineRenderer>();
        material=new Material(Shader.Find("Sprites/Default"));line.sharedMaterial=material;line.useWorldSpace=true;line.loop=true;line.positionCount=48;line.widthMultiplier=.22f;line.enabled=false;
    }
    public void Fire(Vector3 point,Vector3 normal,float distance,bool slam)
    {
        position=point;range=distance;normal=normal.normalized;axisA=Vector3.Cross(normal,Mathf.Abs(Vector3.Dot(normal,Vector3.up))>.95f?Vector3.right:Vector3.up).normalized;axisB=Vector3.Cross(normal,axisA);age=0;line.enabled=true;
        line.startColor=line.endColor=slam?new Color(1,.72f,.32f,.9f):new Color(.7f,.96f,1,.88f);
    }
    void Update(){if(age<0)return;age+=Time.deltaTime;float f=Mathf.Clamp01(age/.48f),r=Mathf.Lerp(1,range,1-Mathf.Pow(1-f,2));var color=line.startColor;color.a=(1-f)*.85f;line.startColor=line.endColor=color;for(int i=0;i<48;i++){float a=i*Mathf.PI*2/48;line.SetPosition(i,position+(axisA*Mathf.Cos(a)+axisB*Mathf.Sin(a))*r);}if(f>=1){age=-1;line.enabled=false;}}
    void OnDestroy(){if(material)Destroy(material);}
}
