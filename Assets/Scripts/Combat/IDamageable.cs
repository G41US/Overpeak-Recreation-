namespace OverPeakRecreation.Combat
{
    public interface IDamageable
    {
        void TakeDamage(float amount, UnityEngine.Vector3 hitPoint, UnityEngine.Vector3 hitDirection);
    }
}