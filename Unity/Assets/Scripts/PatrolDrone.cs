using UnityEngine;
public sealed class PatrolDrone : MonoBehaviour
{
    public float health;
    public bool IsHeld;
    public bool IsBoss;
    public float StaggerUntil {get;private set;}
    Vector3 impulse;
    public void Hit(float damage) { if(damage>0)health=Mathf.Max(0,health-damage); }
    public void React(float damage,Vector3 direction)
    {
        if(health<=0||damage<=0)return;
        Hit(damage);
        if(!IsBoss||damage>=50)StaggerUntil=Time.time+Mathf.Clamp(damage*.007f,.1f,IsBoss?.42f:.7f);
        impulse+=direction.normalized*Mathf.Min(damage*.12f,IsBoss?5:15);
    }
    public Vector3 ConsumeImpulse(float dt)
    {
        Vector3 move=Vector3.ClampMagnitude(impulse,18)*dt;
        impulse*=Mathf.Exp(-7*dt);return move;
    }
}
