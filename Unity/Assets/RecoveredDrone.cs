using UnityEngine;
public sealed class RecoveredDrone : MonoBehaviour
{
    public float health;
    public bool IsHeld;
    public void Hit(float damage) { if(damage>0)health=Mathf.Max(0,health-damage); }
}
