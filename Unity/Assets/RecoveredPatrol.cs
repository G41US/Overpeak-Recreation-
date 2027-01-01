using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class RecoveredPatrol : MonoBehaviour
{
    readonly Vector3[] points = {
        new Vector3(-1800,102,-1075), new Vector3(-1660,136,-906), new Vector3(-1510,156,-690)
    };
    RecoveredPlayer player;
    RecoveredBuilding[] buildings;
    RecoveredDrone enemy;
    int cleared, reputation, damageCost, shield=100;
    float nextSurvey, nextWave, flash;
    GUIStyle label;
    Material metal, red;

    void Start()
    {
        player=FindAnyObjectByType<RecoveredPlayer>();
        if (!player) { enabled=false; return; }
        buildings=FindObjectsByType<RecoveredBuilding>(FindObjectsSortMode.None);
        SpawnEnemy();
    }

    void SpawnEnemy()
    {
        GameObject go=GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name="Patrol drone "+(cleared+1);
        go.transform.position=points[cleared];
        go.transform.localScale=Vector3.one*5;
        var renderer=go.GetComponent<MeshRenderer>();
        if (!metal) {
            metal=new Material(renderer.sharedMaterial);
            metal.color=new Color(.13f,.16f,.22f);
            red=new Material(metal);
            red.color=new Color(1,.13f,.04f);
        }
        renderer.sharedMaterial=metal;
        void Part(Vector3 pos,Vector3 scale,Material mat) {
            var piece=GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.GetComponent<Collider>().enabled=false;
            piece.transform.SetParent(go.transform,false);
            piece.transform.localPosition=pos;
            piece.transform.localScale=scale;
            piece.GetComponent<Renderer>().sharedMaterial=mat;
        }
        Part(Vector3.zero,new Vector3(2,.18f,.42f),metal);
        Part(Vector3.forward*.46f,new Vector3(.64f,.18f,.16f),red);
        for(int i=-1;i<=1;i+=2)Part(Vector3.right*i*.88f,new Vector3(.23f,.32f,.5f),red);
        enemy=go.AddComponent<RecoveredDrone>();
        enemy.health=90+36*cleared;
        nextWave=Time.time+3;
    }

    void Update()
    {
        if(!player || shield<=0 || cleared==3) return;
        if(Time.time>=nextSurvey) {
            nextSurvey=Time.time+.25f;
            int cost=0;
            foreach(var b in buildings) cost+=!b || b.Collapsed ? 15 : b.health<120 ? 3 : 0;
            reputation+=damageCost-cost;
            damageCost=cost;
        }
        if(!enemy) {
            if(Time.time>=nextWave) SpawnEnemy();
            return;
        }
        if(enemy.health<=0) {
            Destroy(enemy.gameObject);
            enemy=null;
            cleared++;
            reputation+=10;
            shield=Mathf.Min(100,shield+20);
            nextWave=Time.time+1.3f;
            return;
        }
        if(enemy.IsHeld)return;
        float t=Time.time;
        Transform drone=enemy.transform;
        Vector3 target=player.transform.position+Vector3.up;
        drone.position=points[cleared]+new Vector3(7*Mathf.Sin(t*.6f),2*Mathf.Sin(t),0);
        Vector3 delta=target-drone.position;
        if(delta.sqrMagnitude>.01f) drone.rotation=Quaternion.LookRotation(delta);
        if(t>=nextWave && delta.magnitude<100 &&
           !Physics.Linecast(drone.position,target,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)){
            shield-=10+cleared*3;
            nextWave=t+2.5f;
            flash=t+.22f;
        }
    }

    void OnGUI()
    {
        if(!player || !player.View) return;
        var safe=Screen.safeArea;
        float u=Mathf.Min(safe.height/6.2f,safe.width/9);
        float top=Screen.height-safe.yMax;
        if(label==null) label=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
        label.fontSize=Mathf.Max(11,Mathf.RoundToInt(u*.18f));
        label.normal.textColor=Color.white;
        if(cleared==3 || shield<=0){
            Rect end=new Rect((Screen.width-u*4)*.5f,Screen.height*.34f,u*4,u*.74f);
            GUI.Box(end,"");
            GUI.Label(end,(cleared==3?"DISTRICT CLEAR":"SHIELD DOWN")+"   REP "+reputation,label);
            end.y+=u*.85f;
            if(GUI.Button(end,"RESTART PATROL")) SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            return;
        }
        Rect status=new Rect(safe.xMax-4.85f*u,top+.2f*u,3.5f*u,.54f*u);
        var old=GUI.color;
        GUI.color=Time.time<flash?Color.red:new Color(.02f,.07f,.13f,.8f);
        GUI.DrawTexture(status,Texture2D.whiteTexture);
        GUI.color=old;
        GUI.Label(status,"DRONE "+(cleared+1)+"/3   HP "+shield+"   REP "+reputation,label);
        if(!enemy)return;
        Vector3 v=player.View.WorldToViewportPoint(enemy.transform.position);
        Vector2 pos=new Vector2((v.x-.5f)*Screen.width,(.5f-v.y)*Screen.height);
        if(v.z<0) pos=-pos;
        float left=safe.xMin+u, right=safe.xMax-u;
        float x=Mathf.Clamp(Screen.width*.5f+pos.x,left,right);
        float y=Mathf.Clamp(Screen.height*.5f+pos.y,top+u*1.18f,top+safe.height-u);
        if(v.z<0) x=pos.x<0?left:right;
        float distance=Vector3.Distance(enemy.transform.position,player.transform.position);
        var marker=new Rect(x-u,y-.6f*u,2*u,.34f*u);
        GUI.color=new Color(.5f,.035f,.01f,.9f);
        GUI.DrawTexture(marker,Texture2D.whiteTexture);
        GUI.color=old;
        GUI.Label(marker,(v.z<0?(pos.x<0?"< TURN":"TURN >"):"BEAM")+" "+Mathf.RoundToInt(distance)+" m",label);
        GUI.color=Color.red;
        GUI.DrawTexture(new Rect(x-u,y-.25f*u,2*u*Mathf.Clamp01(enemy.health/(90+36*cleared)),u*.045f),Texture2D.whiteTexture);
        GUI.color=old;
    }

    void OnDestroy() { if(metal)Destroy(metal); if(red)Destroy(red); }
}
