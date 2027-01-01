using UnityEngine;

// Peaceful free roam. Sentinel Prime exists only during a player-started challenge; no ambient enemies or hostile shots.
public sealed class Patrol : MonoBehaviour
{
    public PeakPlayer player;
    public PatrolDrone Drone { get; private set; }
    public int Level { get; private set; } = 1;
    public int Cleared { get; private set; }
    public int Shield { get; private set; } = 100;
    public int Reputation { get; private set; }
    public float DroneHealth => Drone ? Mathf.Clamp01(Drone.health/strength) : 0;
    public bool BossActive {get;private set;}
    public float BossHealth => BossActive?(Drone?DroneHealth:1):0;
    public int MaxShield => Mathf.RoundToInt(PeakProgression.MaxShield);
    public int BossPhase => !BossActive?0:!Drone?1:BossHealth>.66f?1:BossHealth>.33f?2:3;
    public string BossName => BossActive?"Sentinel Prime":"";
    public bool IncomingAttack => BossActive&&Drone&&Time.time>=nextShot-.65f&&Time.time<nextShot;
    public int HostileShotCount {get;private set;}
    // A status contract for HUD and deterministic free-roam tests.
    public bool FreeRoamQuiet => !BossActive&&!Drone&&!IncomingAttack&&(!bolt||!bolt.enabled);
    public int BossVictories {get;private set;}
    public bool StartBossEncounter()
    {
        if(!player||BossActive)return false;
        ClearEncounter();Shield=MaxShield;BossActive=true;nextWave=Time.time;Said?.Invoke("Sentinel Prime challenge");return true;
    }
    public void CancelBossEncounter()
    {
        if(!BossActive)return;
        ClearEncounter();Shield=MaxShield;Said?.Invoke("Challenge cancelled");
    }
    void ClearEncounter()
    {
        if(Drone){Drone.gameObject.SetActive(false);Destroy(Drone.gameObject);Drone=null;}
        BossActive=false;nextWave=nextShot=float.PositiveInfinity;Flash=0;if(bolt)bolt.enabled=false;
    }
    public float Flash { get; private set; }
    public event System.Action<string> Said;

    int lastMaxShield=100;
    Vector3 post; float strength,nextShot,nextWave; Material metal,red,shot,puff; LineRenderer bolt;

    void Start()
    {
        BossVictories=PlayerPrefs.GetInt("peak.boss.wins",0);Reputation=PlayerPrefs.GetInt("peak.reputation",0);Level=Mathf.Max(1,PlayerPrefs.GetInt("peak.patrol",1));
        metal=new Material(Shader.Find("Standard")){color=new Color(.13f,.16f,.22f)};metal.SetFloat("_Metallic",.7f);metal.SetFloat("_Glossiness",.6f);
        red=new Material(Shader.Find("Standard")){color=new Color(1,.13f,.04f)};red.EnableKeyword("_EMISSION");red.SetColor("_EmissionColor",new Color(3,.25f,.05f));
        shot=new Material(Shader.Find("Sprites/Default"));
        bolt=new GameObject("Optional challenge shot").AddComponent<LineRenderer>();bolt.transform.SetParent(transform,false);bolt.sharedMaterial=shot;bolt.widthMultiplier=.16f;bolt.positionCount=2;bolt.startColor=bolt.endColor=new Color(1,.25f,.1f);bolt.enabled=false;
        Shield=lastMaxShield=MaxShield;nextWave=BossActive?Time.time:float.PositiveInfinity;nextShot=float.PositiveInfinity;
    }
    public void Reward(int amount){Reputation+=Mathf.Max(0,amount);Save();}
    public void Save(){PlayerPrefs.SetInt("peak.reputation",Reputation);PlayerPrefs.SetInt("peak.patrol",Level);PlayerPrefs.SetInt("peak.boss.wins",BossVictories);}

    // Open air within reach of the player, never inside a building.
    bool FindPost(out Vector3 place)
    {
        for(int i=0;i<24;i++)
        {
            float angle=(player.LookYaw+Random.Range(-60f,60f))*Mathf.Deg2Rad,range=Random.Range(70f,150f);
            place=player.transform.position+new Vector3(Mathf.Sin(angle)*range,0,Mathf.Cos(angle)*range);
            place.y=Mathf.Clamp(player.transform.position.y+Random.Range(-10f,25f),26,820);
            if(!Physics.CheckSphere(place,13)&&!Physics.Linecast(player.transform.position+Vector3.up*3,place))return true;
        }
        place=default;return false;
    }
    void Spawn()
    {
        // Defensive guard: neither startup nor the free-roam update may spawn an enemy.
        if(!BossActive||Drone)return;
        if(!FindPost(out post)){nextWave=Time.time+1;return;}
        var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);go.name="Sentinel Prime";go.transform.position=post;go.transform.localScale=Vector3.one*7;
        go.GetComponent<Renderer>().sharedMaterial=metal;
        void Part(PrimitiveType shape,Vector3 at,Vector3 size,Material m)
        {
            var o=GameObject.CreatePrimitive(shape);Destroy(o.GetComponent<Collider>());o.transform.SetParent(go.transform,false);o.transform.localPosition=at;o.transform.localScale=size;o.GetComponent<Renderer>().sharedMaterial=m;
        }
        Part(PrimitiveType.Cube,Vector3.zero,new Vector3(2,.12f,.34f),metal);Part(PrimitiveType.Sphere,Vector3.forward*.4f,new Vector3(.4f,.26f,.26f),red);
        for(int i=-1;i<=1;i+=2){Part(PrimitiveType.Cylinder,Vector3.right*i,new Vector3(.62f,.06f,.62f),metal);Part(PrimitiveType.Cylinder,new Vector3(i,-.07f,0),new Vector3(.4f,.03f,.4f),red);}
        Drone=go.AddComponent<PatrolDrone>();Drone.IsBoss=true;Drone.health=strength=600+Mathf.Min(Level,12)*20;
        Part(PrimitiveType.Cube,new Vector3(0,.18f,-.3f),new Vector3(.75f,.12f,.9f),metal);Part(PrimitiveType.Sphere,new Vector3(0,.25f,.2f),new Vector3(.42f,.16f,.42f),red);
        nextShot=Time.time+3;
    }
    void Update()
    {
        if(!player||Time.deltaTime<=0)return;
        if(MaxShield>lastMaxShield)Shield+=MaxShield-lastMaxShield;lastMaxShield=MaxShield;Shield=Mathf.Min(Shield,MaxShield);
        // The entire hostile update is unreachable unless the player intentionally started the challenge.
        if(!BossActive)
        {
            if(Drone)ClearEncounter();else if(bolt)bolt.enabled=false;
            Flash=0;Shield=MaxShield;return;
        }
        if(bolt)bolt.enabled=Time.time<Flash;
        if(!Drone){if(Time.time>=nextWave)Spawn();return;}
        if(Drone.health<=0)
        {
            Burst(Drone.transform.position);ClearEncounter();
            BossVictories++;Reputation+=100;Shield=MaxShield;Said?.Invoke("Sentinel Prime defeated");Save();return;
        }
        if(Drone.IsHeld){post=Drone.transform.position;return;}
        var t=Drone.transform;
        // Leaving the challenge area is a safe exit, never a new enemy spawn.
        if((t.position-player.transform.position).sqrMagnitude>450*450){ClearEncounter();Shield=MaxShield;Said?.Invoke("Challenge ended");return;}
        if(Time.time>=Drone.StaggerUntil){
            Vector3 away=(t.position-player.transform.position).normalized;
            Vector3 desired=player.transform.position+away*(BossPhase==1?65:BossPhase==2?38:16)+Vector3.Cross(Vector3.up,away)*Mathf.Sin(Time.time*.8f)*16;
            Vector3 step=Vector3.MoveTowards(t.position,desired,(12+BossPhase*5)*Time.deltaTime)-t.position;
            if(step.sqrMagnitude>.0001f&&!Physics.SphereCast(t.position+step.normalized*3.8f,.4f,step.normalized,out _,step.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))t.position+=step;
        }
        Vector3 recoil=Drone.ConsumeImpulse(Time.deltaTime);
        if(recoil.sqrMagnitude>.0001f&&!Physics.SphereCast(t.position+recoil.normalized*3.8f,.4f,recoil.normalized,out _,recoil.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))t.position+=recoil;
        var target=player.transform.position+Vector3.up;var delta=target-t.position;
        if(delta.sqrMagnitude>.01f)t.rotation=Quaternion.Slerp(t.rotation,Quaternion.LookRotation(delta),5*Time.deltaTime);
        var muzzle=t.position+delta.normalized*4.0f;
        if(BossActive&&Time.time>=nextShot&&Time.time>=Drone.StaggerUntil&&delta.magnitude<110&&!Physics.Linecast(muzzle,target,out _,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
        {
            Shield-=Mathf.Max(1,Mathf.RoundToInt((5+BossPhase*4)*PeakProgression.DamageTakenMultiplier));HostileShotCount++;nextShot=Time.time+3.1f-BossPhase*.5f;Flash=Time.time+.2f;bolt.SetPosition(0,muzzle);bolt.SetPosition(1,target);
            // Optional challenge loss returns to peaceful roaming right here: no forced teleport or reputation penalty.
            if(Shield<=0){ClearEncounter();Shield=MaxShield;Said?.Invoke("Challenge ended");}
        }
    }
    void OnDestroy()
    {
        ClearEncounter();if(metal)Destroy(metal);if(red)Destroy(red);if(shot)Destroy(shot);if(puff)Destroy(puff);
    }
    void Burst(Vector3 at)
    {
        var o=new GameObject("Drone burst");o.transform.position=at;var ps=o.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;main.loop=false;main.startLifetime=.8f;main.startSpeed=new ParticleSystem.MinMaxCurve(4,18);main.startSize=new ParticleSystem.MinMaxCurve(.2f,.9f);main.startColor=new ParticleSystem.MinMaxGradient(new Color(1,.8f,.3f),new Color(1,.25f,.05f));main.gravityModifier=.8f;
        var emission=ps.emission;emission.enabled=false;if(!puff)puff=new Material(shot){mainTexture=FlightEffects.SoftDot};var look=o.GetComponent<ParticleSystemRenderer>();look.sharedMaterial=puff;look.maxParticleSize=.2f;ps.Play();ps.Emit(60);Destroy(o,2);
    }
}
