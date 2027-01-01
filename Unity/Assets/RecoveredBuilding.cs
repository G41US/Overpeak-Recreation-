using UnityEngine;
using System.Collections;

[RequireComponent(typeof(BoxCollider))]
public sealed class RecoveredBuilding : MonoBehaviour
{
    public float health = 120;
    public bool Collapsed { get; private set; }
    static int debrisCount;

    public void Hit(float damage)
    {
        if (Collapsed || !(damage > 0)) return;
        health = Mathf.Max(0, health - damage);
        if (health > 0) return;
        Collapsed = true;
        BoxCollider wall = GetComponent<BoxCollider>();
        Bounds bounds = wall.bounds;
        wall.enabled = false;
        StartCoroutine(Collapse(bounds));
    }

    IEnumerator Collapse(Bounds bounds)
    {
        Vector3 start = transform.position;
        Quaternion rotation = transform.rotation;
        float duration = Mathf.Clamp(bounds.size.y / 42f, .8f, 2.8f);
        var material = GetComponent<MeshRenderer>().sharedMaterial;
        for (int i = 0; i < 14 && debrisCount < 56; i++)
        {
            GameObject fragment = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fragment.name = "Falling concrete";
            fragment.transform.position = bounds.center + Vector3.Scale(bounds.extents, Random.insideUnitSphere);
            fragment.transform.localScale = new Vector3(Random.Range(.8f,3f),1,Random.Range(1f,3f));
            fragment.GetComponent<MeshRenderer>().sharedMaterial = material;
            var body = fragment.AddComponent<Rigidbody>();
            body.AddForce(Random.insideUnitSphere * 12 + Vector3.up * 4, ForceMode.VelocityChange);
            body.AddTorque(Random.insideUnitSphere * 5, ForceMode.VelocityChange);
            fragment.AddComponent<FragmentLifetime>();
            debrisCount++;
            Destroy(fragment, 5f);
        }
        for (float elapsed = 0; elapsed < duration; elapsed += Time.deltaTime)
        {
            float t = elapsed / duration;
            transform.SetPositionAndRotation(start + Vector3.down * ((bounds.max.y + bounds.size.magnitude) * t*t),
                rotation * Quaternion.Euler(t*8,0,t*5));
            yield return null;
        }
        Destroy(gameObject);
    }

    private sealed class FragmentLifetime : MonoBehaviour
    {
        void OnDestroy() { debrisCount = Mathf.Max(0,debrisCount-1); }
    }
}
