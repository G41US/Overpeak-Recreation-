using UnityEngine;

// Small, bounded visual pool for game collisions. No audio or paid assets.
public sealed class CityIncidentEffects : MonoBehaviour
{
    [System.Serializable] sealed class FragmentPack {public Fragment[] shards;}
    [System.Serializable] sealed class Fragment {public string name;public int source;public float[] pos,norm;public int[] tri;}
    Mesh[] fragmentMeshes;Mesh glassMesh,panelMesh,defaultChunk;CitySurfaceContact contacts;
    public int ActiveScorches=>contacts?contacts.ActiveScorches:0;public int WaterSplashEvents=>contacts?contacts.SplashEvents:0;public int ScorchCapacity=>contacts?contacts.DecalCapacity:0;
    public void BeamContact(Collider hit,Vector3 point,Vector3 normal,bool ice=false){if(contacts)contacts.BeamContact(hit,point,normal,ice);}
    public int RecoveredFragmentCount=>fragmentMeshes?.Length??0;
    ParticleSystem[] pool;int next;Material particleMaterial, debrisMaterial;Rigidbody[] chunks;float[] hideAt;int nextChunk;MaterialPropertyBlock chunkColor;
    public int ActiveDebrisCount {get {int n=0;if(chunks!=null)foreach(var c in chunks)if(c&&c.gameObject.activeSelf)n++;return n;}}
    public int DebrisCapacity=>chunks?.Length??0;
    public int GlassShatterEvents{get;private set;} public int PanelDamageEvents{get;private set;} public int LampFractureEvents{get;private set;} public int StructureChipEvents{get;private set;}
    void LoadFragments()
    {
        var source=Resources.Load<TextAsset>("RecoveredDestruction/Fragments");if(!source)return;
        try
        {
            var pack=JsonUtility.FromJson<FragmentPack>(source.text);
            if(pack.shards==null||pack.shards.Length!=8)return;
            fragmentMeshes=new Mesh[pack.shards.Length];
            for(int i=0;i<pack.shards.Length;i++)
            {
                var d=pack.shards[i];int n=d.pos.Length/3;if(n<3||n>500||d.norm.Length!=d.pos.Length||d.tri.Length%3!=0)throw new System.InvalidOperationException("Invalid shard data");
                var p=new Vector3[n];var no=new Vector3[n];bool good=true;
                for(int k=0;k<n;k++){p[k]=new Vector3(d.pos[k*3],d.pos[k*3+1],d.pos[k*3+2]);no[k]=new Vector3(d.norm[k*3],d.norm[k*3+1],d.norm[k*3+2]);good&=no[k].sqrMagnitude>.1f;}
                foreach(int t in d.tri)if(t<0||t>=n)throw new System.InvalidOperationException("Invalid shard index");
                var m=fragmentMeshes[i]=new Mesh{name="Recovered fracture "+d.name,vertices=p,triangles=d.tri};if(good)m.normals=no;else m.RecalculateNormals();m.RecalculateBounds();
            }
            Debug.Log("PeakDestruction: recovered 8 original fracture fragment meshes");
        }
        catch(System.Exception e){Debug.LogWarning(e.Message);if(fragmentMeshes!=null)foreach(var m in fragmentMeshes)if(m)Destroy(m);fragmentMeshes=null;}
    }
    static Mesh Shard(string title,Vector3[] vertices,int[] indices){var m=new Mesh{name=title,vertices=vertices,triangles=indices};m.RecalculateNormals();m.RecalculateBounds();return m;}
    void Awake()
    {
        LoadFragments();contacts=gameObject.AddComponent<CitySurfaceContact>();
        // Two lightweight procedural shard types supplement the recovered masonry silhouettes.
        glassMesh=Shard("Triangular glass splinter",new[]{new Vector3(-.5f,-.42f,0),new Vector3(.48f,-.23f,0),new Vector3(-.12f,.5f,0),new Vector3(-.5f,-.42f,0),new Vector3(.48f,-.23f,0),new Vector3(-.12f,.5f,0)},new[]{0,1,2,5,4,3});
        panelMesh=Shard("Folded sheet metal",new[]{new Vector3(-.5f,-.35f,0),new Vector3(.45f,-.4f,.06f),new Vector3(.38f,.48f,-.05f),new Vector3(-.35f,.42f,.1f),new Vector3(.03f,.05f,.24f),new Vector3(-.5f,-.35f,0),new Vector3(.45f,-.4f,.06f),new Vector3(.38f,.48f,-.05f),new Vector3(-.35f,.42f,.1f),new Vector3(.03f,.05f,.24f)},new[]{0,4,1,1,4,2,2,4,3,3,4,0,6,9,5,7,9,6,8,9,7,5,9,8});
        // Debris shares the hero's layer: it must not stop him, the beam or the camera.
        Physics.IgnoreLayerCollision(2,2);
        var shader=Shader.Find("Sprites/Default");if(!shader)return;
        particleMaterial=new Material(shader){mainTexture=FlightEffects.SoftDot};
        pool=new ParticleSystem[10];
        var debrisShader=Shader.Find("Standard");if(debrisShader){chunkColor=new MaterialPropertyBlock();debrisMaterial=new Material(debrisShader){color=new Color(.33f,.31f,.28f)};chunks=new Rigidbody[24];hideAt=new float[chunks.Length];
            for(int i=0;i<chunks.Length;i++)
            {
                var chip=GameObject.CreatePrimitive(PrimitiveType.Cube);chip.name="Pooled street debris";chip.layer=2;chip.transform.SetParent(transform,false);chip.transform.localScale=Vector3.one*.18f;
                chip.GetComponent<MeshRenderer>().sharedMaterial=debrisMaterial;if(!defaultChunk)defaultChunk=chip.GetComponent<MeshFilter>().sharedMesh;
                if(fragmentMeshes!=null&&fragmentMeshes.Length>0)
                {
                    var fragment=fragmentMeshes[i%fragmentMeshes.Length];chip.GetComponent<MeshFilter>().sharedMesh=fragment;
                    var box=chip.GetComponent<BoxCollider>();box.center=fragment.bounds.center;box.size=fragment.bounds.size;
                }var rb=chip.AddComponent<Rigidbody>();rb.mass=.4f;chunks[i]=rb;chip.SetActive(false);
            }
        }
        for(int i=0;i<pool.Length;i++)
        {
            var go=new GameObject("Street impact effect");go.transform.SetParent(transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var m=ps.main;m.loop=false;m.playOnAwake=false;m.maxParticles=80;m.simulationSpace=ParticleSystemSimulationSpace.World;
            m.startLifetime=new ParticleSystem.MinMaxCurve(.3f,.8f);m.startSpeed=new ParticleSystem.MinMaxCurve(1.5f,6);m.startSize=new ParticleSystem.MinMaxCurve(.15f,.8f);m.gravityModifier=.4f;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=.2f;
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=particleMaterial;renderer.maxParticleSize=.15f; // a puff beside the camera must not fill the screen
           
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
        Burst(at,true);EmitChunks(at,Vector3.up,5,.15f,.35f,3,new Color(.33f,.31f,.28f));
    }
    // The pool is shared across cars, props, facade and bridge sections: never allocate per collision.
    public void ShatterStructure(Vector3 at,Vector3 direction,bool bridge,bool storefront=false)
    {
        Burst(at,true);EmitChunks(at,direction,bridge?9:11,.18f,bridge?.8f:.55f,4,new Color(.46f,.43f,.39f));if(storefront)Glass(at,direction,5);
    }
    public void ShatterVehicle(Vector3 at,Vector3 direction)
    {
        Burst(at,true);EmitChunks(at,direction,6,.25f,.75f,4,new Color(.25f,.27f,.29f),2);Glass(at,direction,5);
    }
    public void PanelImpact(Vector3 at,Vector3 direction,bool glass){PanelDamageEvents++;EmitChunks(at,direction,2,.11f,.32f,2.5f,new Color(.35f,.35f,.37f),2);if(glass)Glass(at,direction,4);}
    public void StructureChip(Vector3 at,Vector3 direction,bool storefront){StructureChipEvents++;Burst(at,false);EmitChunks(at,direction,3,.09f,.22f,2.8f,new Color(.54f,.48f,.40f));if(storefront)Glass(at,direction,4);}
    public void ShatterLamp(Vector3 foot,Vector3 tip,Vector3 direction)
    {
        LampFractureEvents++;Burst(foot,false);
        Vector3 middle=Vector3.Lerp(foot,tip,.52f);
        EmitChunks(middle,direction,3,.24f,1.1f,4,new Color(.28f,.32f,.31f),2);
        Glass(tip,direction,5);
    }
    void Glass(Vector3 at,Vector3 direction,int count){GlassShatterEvents++;EmitChunks(at,direction,count,.10f,.27f,2.25f,new Color(.64f,.84f,.91f),1);}
    void EmitChunks(Vector3 at,Vector3 direction,int count,float min,float max,float lifetime,Color color,int kind=0)
    {
        if(chunks==null)return;
        Vector3 impulse=direction.sqrMagnitude>.01f?direction.normalized*4:Vector3.up;
        for(int i=0;i<count;i++)
        {
            int slot=nextChunk++%chunks.Length;var b=chunks[slot];b.gameObject.SetActive(false);
            b.transform.SetPositionAndRotation(at+Random.insideUnitSphere*.45f,Random.rotation);
            var filter=b.GetComponent<MeshFilter>();var fragment=kind==1?glassMesh:kind==2?panelMesh:fragmentMeshes!=null&&fragmentMeshes.Length>0?fragmentMeshes[slot%fragmentMeshes.Length]:defaultChunk;
            if(fragment){filter.sharedMesh=fragment;var box=b.GetComponent<BoxCollider>();box.center=fragment.bounds.center;var bounds=fragment.bounds.size;box.size=new Vector3(Mathf.Max(.04f,bounds.x),Mathf.Max(.04f,bounds.y),Mathf.Max(.04f,bounds.z));}
            b.transform.localScale=new Vector3(Random.Range(min,max),Random.Range(min,max)*.7f,Random.Range(min,max)*(kind==0?1:.34f));
            var renderer=b.GetComponent<MeshRenderer>();chunkColor.Clear();chunkColor.SetColor("_Color",color*Random.Range(.82f,1.1f));chunkColor.SetFloat("_Glossiness",kind==1?.88f:kind==2?.62f:.12f);chunkColor.SetFloat("_Metallic",kind==2?.52f:0);renderer.SetPropertyBlock(chunkColor);
            b.gameObject.SetActive(true);b.linearVelocity=Vector3.ClampMagnitude(impulse+Random.insideUnitSphere*5+Vector3.up*2,10);b.angularVelocity=Random.insideUnitSphere*5;hideAt[slot]=Time.time+lifetime;
        }
    }
    void Update(){if(chunks==null)return;for(int i=0;i<chunks.Length;i++)if(chunks[i].gameObject.activeSelf&&Time.time>=hideAt[i])chunks[i].gameObject.SetActive(false);}
    void OnDestroy(){if(particleMaterial)Destroy(particleMaterial);if(debrisMaterial)Destroy(debrisMaterial);if(glassMesh)Destroy(glassMesh);if(panelMesh)Destroy(panelMesh);if(fragmentMeshes!=null)foreach(var mesh in fragmentMeshes)if(mesh)Destroy(mesh);}
}
