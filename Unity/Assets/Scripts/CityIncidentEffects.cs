using UnityEngine;

// Small, bounded visual pool for game collisions. No audio or paid assets.
public sealed class CityIncidentEffects : MonoBehaviour
{
    ParticleSystem[] pool;int next;Material particleMaterial, debrisMaterial;Rigidbody[] chunks;float[] hideAt;int nextChunk;
    void Awake()
    {
        var shader=Shader.Find("Sprites/Default");if(!shader)return;
        particleMaterial=new Material(shader);
        pool=new ParticleSystem[10];
        var debrisShader=Shader.Find("Standard");if(debrisShader){debrisMaterial=new Material(debrisShader){color=new Color(.33f,.31f,.28f)};chunks=new Rigidbody[24];hideAt=new float[chunks.Length];
            for(int i=0;i<chunks.Length;i++)
            {
                var chip=GameObject.CreatePrimitive(PrimitiveType.Cube);chip.name="Pooled street debris";chip.transform.SetParent(transform,false);chip.transform.localScale=Vector3.one*.18f;
                chip.GetComponent<MeshRenderer>().sharedMaterial=debrisMaterial;var rb=chip.AddComponent<Rigidbody>();rb.mass=.4f;chunks[i]=rb;chip.SetActive(false);
            }
        }
        for(int i=0;i<pool.Length;i++)
        {
            var go=new GameObject("Street impact effect");go.transform.SetParent(transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var m=ps.main;m.loop=false;m.playOnAwake=false;m.maxParticles=80;m.simulationSpace=ParticleSystemSimulationSpace.World;
            m.startLifetime=new ParticleSystem.MinMaxCurve(.3f,.8f);m.startSpeed=new ParticleSystem.MinMaxCurve(1.5f,6);m.startSize=new ParticleSystem.MinMaxCurve(.06f,.35f);m.gravityModifier=.4f;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=.2f;
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=particleMaterial;
            pool[i]=ps;
        }
    }
    public void Burst(Vector3 position,bool large)
    {
        if(pool==null)return;var ps=pool[next++%pool.Length];ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);ps.transform.position=position;
        var m=ps.main;m.startColor=large?new ParticleSystem.MinMaxGradient(new Color(.28f,.26f,.23f,.8f),new Color(.75f,.48f,.20f,.85f)):new ParticleSystem.MinMaxGradient(new Color(.6f,.55f,.48f,.55f),new Color(1,.83f,.57f,.9f));
        ps.Play();ps.Emit(large?60:14);
    }
    public void Shatter(Vector3 at)
    {
        Burst(at,true);if(chunks==null)return;
        for(int i=0;i<5;i++)
        {
            int slot=nextChunk++%chunks.Length;var b=chunks[slot];b.gameObject.SetActive(false);b.transform.SetPositionAndRotation(at+Random.insideUnitSphere*.22f,Random.rotation);
            b.gameObject.SetActive(true);b.linearVelocity=Random.insideUnitSphere*5+Vector3.up*2;b.angularVelocity=Random.insideUnitSphere*5;hideAt[slot]=Time.time+3;
        }
    }
    void Update(){if(chunks==null)return;for(int i=0;i<chunks.Length;i++)if(chunks[i].gameObject.activeSelf&&Time.time>=hideAt[i])chunks[i].gameObject.SetActive(false);}
    void OnDestroy(){if(particleMaterial)Destroy(particleMaterial);if(debrisMaterial)Destroy(debrisMaterial);}
}
