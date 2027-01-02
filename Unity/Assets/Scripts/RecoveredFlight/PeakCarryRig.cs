using UnityEngine;

// Spatial hand contacts for the actual recovered player rig. Original
// flygrab/car-lift/throw animation provides the base; inverse kinematics
// aligns wrists to the target's real collision bounds rather than a camera ray.
public static class PeakCarryRig
{
    public static Vector3 Contact(CityInteractable actor,int sign)
    {
        var b=actor.CarryBounds;Vector3 offset=b.center;
        if(actor.Type==CityInteractable.Kind.Person)
        {
            // Person's long axis runs across the hero's arms. Support shoulder/
            // upper leg on the back side; actor's forward faces upward.
            offset+=Vector3.up*(Mathf.Min(.28f,b.extents.y*.45f)*sign)-Vector3.forward*(b.extents.z*.8f);
        }
        else
            offset+=Vector3.right*(Mathf.Min(.24f,b.extents.x*.78f)*sign)-Vector3.up*b.extents.y;
        Vector3 nominal=actor.transform.position+actor.transform.rotation*offset;
        if(actor.Type==CityInteractable.Kind.Person&&actor.TryCarryBodyContact(sign,out var anatomical))
            nominal+=Vector3.ClampMagnitude(anatomical-nominal,.14f);
        return nominal;
    }
    public static bool Place(PeakPlayer player,Transform frame,Vector3 shoulders,CityInteractable actor,float dt)
    {
        var b=actor.CarryBounds;
        Vector3 up=frame.up,forward=frame.forward,right=frame.right;
        if(!player.Flying){up=Vector3.up;forward=player.transform.forward;right=player.transform.right;}
        Quaternion rotation;
        Vector3 center;
        if(actor.Type==CityInteractable.Kind.Person)
        {
            // Cradle across the chest, not a floating upright target. Keep the
            // pose in the carrier's rendered frame as he pitches during flight.
            rotation=Quaternion.LookRotation(up,right);
            center=shoulders-up*.23f+forward*.43f;
        }
        else if(actor.Type==CityInteractable.Kind.Vehicle||b.size.y>1.1f||b.size.z>1.6f)
        {
            // Keep vehicles upright and the actual underbody above both palms.
            // Their weight and long footprint remain independent of hero size.
            rotation=Quaternion.LookRotation(player.transform.forward,Vector3.up);
            center=shoulders+Vector3.up*(b.extents.y+.47f)+player.transform.forward*.09f;
        }
        else
        {
            rotation=Quaternion.LookRotation(forward,up);
            center=shoulders-up*.26f+up*b.extents.y+forward*Mathf.Clamp(.27f+b.extents.z*.4f,.29f,.49f);
        }
        center+=player.transform.forward*player.CarryThrowBlend*.13f;
        Vector3 root=center-rotation*b.center;
        return actor.Follow(root,rotation,dt);
    }

    public static void SolveArm(Transform upper,Transform forearm,Transform hand,Vector3 target,Vector3 pole)
    {
        if(!upper||!forearm||!hand)return;
        Vector3 origin=upper.position,d=target-origin;
        float distance=d.magnitude,l1=Vector3.Distance(upper.position,forearm.position),l2=Vector3.Distance(forearm.position,hand.position);
        if(distance<.005f||l1<.01f||l2<.01f)return;
        Vector3 axis=d/distance;
        float reach=Mathf.Clamp(distance,Mathf.Abs(l1-l2)+.005f,l1+l2-.005f);
        Vector3 outwards=Vector3.ProjectOnPlane(pole,axis);
        if(outwards.sqrMagnitude<.0001f)outwards=Vector3.ProjectOnPlane(forearm.position-origin,axis);
        if(outwards.sqrMagnitude<.0001f)outwards=Vector3.ProjectOnPlane(Vector3.up,axis);
        if(outwards.sqrMagnitude<.0001f)outwards=Vector3.Cross(axis,Vector3.right);
        float along=(l1*l1+reach*reach-l2*l2)/(2*reach);
        Vector3 elbow=origin+axis*along+outwards.normalized*Mathf.Sqrt(Mathf.Max(0,l1*l1-along*along));
        if((forearm.position-origin).sqrMagnitude>.00001f)upper.rotation=Quaternion.FromToRotation(forearm.position-origin,elbow-origin)*upper.rotation;
        Vector3 wrist=origin+axis*reach;
        if((hand.position-forearm.position).sqrMagnitude>.00001f&&(wrist-forearm.position).sqrMagnitude>.00001f)
            forearm.rotation=Quaternion.FromToRotation(hand.position-forearm.position,wrist-forearm.position)*forearm.rotation;
    }
}
