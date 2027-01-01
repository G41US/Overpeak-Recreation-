using UnityEngine;

// Three drones at a time appear over the streets near the hero; every cleared patrol is followed by a harder one.
public sealed class Patrol : MonoBehaviour
{
    public PeakPlayer player;
    public PatrolDrone Drone { get; private set; }
    public int Level { get; private set; } = 1;
    public int Cleared { get; private set; }
    public int Shield { get; private set; } = 100;
    public int Reputation { get; private set; }
    public float DroneHealth => Drone ? Drone.health/strength : 0;
    public float Flash { get; private set; }
    public event System.Action<string> Said;

    Vector3 post; float strength,nextShot,nextWave; Material metal,red,shot; LineRenderer bolt;

    void Start()
    {
        Reputation=PlayerPrefs.GetInt("peak.reputation",0);Level=Mathf.Max(1,PlayerPrefs.GetInt("peak.patrol",1));
        metal=new Material(Shader.Find("Standard")){color=new Color(.13f,.16f,.22f)};metal.SetFloat("_Metallic",.7f);metal.SetFloat("_Glossiness",.6f);
        red=new Material(Shader.Find("Standard")){color=new Color(1,.13f,.04f)};red.EnableKeyword("_EMISSION");red.SetColor("_EmissionColor",new Color(3,.25f,.05f));
        shot=new Material(Shader.Find("Sprites/Default"));
        bolt=new GameObject("Drone shot").AddComponent<LineRenderer>();bolt.sharedMaterial=shot;bolt.widthMultiplier=.16f;bolt.positionCount=2;bolt.startColor=bolt.endColor=new Color(1,.25f,.1f);bolt.enabled=false;
        nextWave=Time.time+4;
    }
    public void Reward(int amount){Reputation+=Mathf.Max(0,amount);Save();}
    public void Save(){PlayerPrefs.SetInt("peak.reputation",Reputation);PlayerPrefs.SetInt("peak.patrol",Level);}

    // Open air within reach of the player, never inside a building.
    bool FindPost(out Vector3 place)
    {
        for(int i=0;i<24;i++)
        {
            float angle=(player.Yaw+Random.Range(-60f,60f))*Mathf.Deg2Rad,range=Random.Range(70f,150f);
            place=player.transform.position+new Vector3(Mathf.Sin(angle)*range,0,Mathf.Cos(angle)*range);
            place.y=Mathf.Clamp(player.transform.position.y+Random.Range(-10f,25f),26,820);
            if(!Physics.CheckSphere(place,13)&&!Physics.Linecast(player.transform.position+Vector3.up*3,place))return true;
        }
        place=default;return false;
    }
    void Spawn()
    {
        if(!FindPost(out post)){nextWave=Time.time+1;return;}
        var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);go.name="Patrol drone";go.transform.position=post;go.transform.localScale=Vector3.one*4;
        go.GetComponent<Renderer>().sharedMaterial=metal;
        void Part(PrimitiveType shape,Vector3 at,Vector3 size,Material m)
        {
            var o=GameObject.CreatePrimitive(shape);Destroy(o.GetComponent<Collider>());o.transform.SetParent(go.transform,false);o.transform.localPosition=at;o.transform.localScale=size;o.GetComponent<Renderer>().sharedMaterial=m;
        }
        Part(PrimitiveType.Cube,Vector3.zero,new Vector3(2,.12f,.34f),metal);Part(PrimitiveType.Sphere,Vector3.forward*.4f,new Vector3(.4f,.26f,.26f),red);
        for(int i=-1;i<=1;i+=2){Part(PrimitiveType.Cylinder,Vector3.right*i,new Vector3(.62f,.06f,.62f),metal);Part(PrimitiveType.Cylinder,new Vector3(i,-.07f,0),new Vector3(.4f,.03f,.4f),red);}
        Drone=go.AddComponent<PatrolDrone>();Drone.health=strength=70+20*Cleared+15*Level;nextShot=Time.time+3;
    }
    void Update()
    {
        if(!player||Time.deltaTime<=0)return;
        bolt.enabled=Time.time<Flash;
        if(!Drone){if(Time.time>=nextWave)Spawn();return;}
        if(Drone.health<=0)
        {
            Burst(Drone.transform.position);Destroy(Drone.gameObject);Drone=null;Cleared++;Reputation+=10;Shield=Mathf.Min(100,Shield+20);nextWave=Time.time+2.5f;
            if(Cleared==3){Cleared=0;Level++;Reputation+=25;nextWave=Time.time+15;Said?.Invoke("Patrol complete");Save();}
            return;
        }
        if(Drone.IsHeld){post=Drone.transform.position;return;}
        var t=Drone.transform;
        // Left behind: a new one comes up near the hero once he slows down.
        if((t.position-player.transform.position).sqrMagnitude>450*450){if(player.Speed<50){Destroy(Drone.gameObject);Drone=null;nextWave=Time.time+1;}return;}
        t.position=Vector3.MoveTowards(t.position,post+new Vector3(7*Mathf.Sin(Time.time*.6f),2*Mathf.Sin(Time.time),0),20*Time.deltaTime);
        var target=player.transform.position+Vector3.up;var delta=target-t.position;
        if(delta.sqrMagnitude>.01f)t.rotation=Quaternion.Slerp(t.rotation,Quaternion.LookRotation(delta),5*Time.deltaTime);
        var muzzle=t.position+delta.normalized*2.4f;
        if(Time.time>=nextShot&&delta.magnitude<110&&!Physics.Linecast(muzzle,target,out _,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            Shield-=5+Cleared*2+Mathf.Min(Level,5);nextShot=Time.time+2.5f;Flash=Time.time+.2f;bolt.SetPosition(0,muzzle);bolt.SetPosition(1,target);
            if(Shield<=0){Shield=100;Reputation=Mathf.Max(0,Reputation-15);Said?.Invoke("Shield down. Back to Times Square");Destroy(Drone.gameObject);Drone=null;nextWave=Time.time+5;CityGame.Instance.Travel(player.spawn);}
        }
    }
    void Burst(Vector3 at)
    {
        var o=new GameObject("Drone burst");o.transform.position=at;var ps=o.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;main.loop=false;main.startLifetime=.8f;main.startSpeed=new ParticleSystem.MinMaxCurve(4,18);main.startSize=new ParticleSystem.MinMaxCurve(.2f,.9f);main.startColor=new ParticleSystem.MinMaxGradient(new Color(1,.8f,.3f),new Color(1,.25f,.05f));main.gravityModifier=.8f;
        var emission=ps.emission;emission.enabled=false;o.GetComponent<ParticleSystemRenderer>().sharedMaterial=shot;ps.Play();ps.Emit(60);Destroy(o,2);
    }
}
