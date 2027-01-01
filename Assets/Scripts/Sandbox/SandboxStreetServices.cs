using System.Collections.Generic;
using UnityEngine;
namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private readonly List<ResponseUnit> responders=new List<ResponseUnit>();
        private readonly List<Transform> streetProps=new List<Transform>();
        private class ResponseUnit {public Transform root;public List<Vector3> route;public int next;public float expires;public Light flash;}
        private Transform FitServiceModel(GameObject prefab,Vector3 point,float size,bool vertical)
        {
            if(prefab==null)return null;
            var pivot=new GameObject(prefab.name+" instance").transform;pivot.position=point;
            var model=Instantiate(prefab,pivot,false);
            var rs=model.GetComponentsInChildren<Renderer>();if(rs.Length==0){Destroy(pivot.gameObject);return null;}
            Bounds bounds=rs[0].bounds;foreach(var r in rs)bounds.Encapsulate(r.bounds);
            float extent=vertical?bounds.size.y:Mathf.Max(bounds.size.x,bounds.size.z);
            if(extent<.01f){Destroy(pivot.gameObject);return null;}
            float factor=size/extent;model.transform.localScale*=factor;model.transform.localPosition-=new Vector3(bounds.center.x-point.x,bounds.min.y-point.y,bounds.center.z-point.z)*factor;
            foreach(var col in model.GetComponentsInChildren<Collider>())col.enabled=false;
            return pivot;
        }
        private void InitStreetServices()
        {
            if(driveSegments.Count==0||city!=null)return; // New York brings its own street furniture
            var p=Resources.LoadAll<GameObject>("Environment/Props");
            if(p.Length==0)return;
            for(int i=0;i<Mathf.Min(48,driveSegments.Count);i++)
            {
                var seg=driveSegments[(i*23)%driveSegments.Count];var d=(seg.b-seg.a).normalized;
                if(d.sqrMagnitude<.1f)continue;var side=Vector3.Cross(Vector3.up,d);
                var point=(seg.a+seg.b)*.5f+side*(seg.width*.5f+.95f)*(i%2==0?1:-1);
                var model=p[i%p.Length];float height=model.name.Contains("Hydrant")?.8f:model.name.Contains("BusStop")?2.6f:1.25f;
                var root=FitServiceModel(model,point,height,true);if(root==null)continue;
                root.rotation=Quaternion.LookRotation(d);streetProps.Add(root);
            }
        }
        // Graph of actual mapped road endpoints; route only through connected road segments.
        private List<Vector3> ServiceRoute(Vector3 start,Vector3 goal)
        {
            var nodes=new List<Vector3>();var adjacency=new List<List<int>>();var ids=new Dictionary<Vector2Int,int>();
            int Node(Vector3 p)
            {
                var key=new Vector2Int(Mathf.RoundToInt(p.x*.5f),Mathf.RoundToInt(p.z*.5f));
                if(ids.TryGetValue(key,out int id))return id;id=nodes.Count;ids[key]=id;nodes.Add(p);adjacency.Add(new List<int>());return id;
            }
            foreach(var s in driveSegments){int a=Node(s.a),b=Node(s.b);if(a==b)continue;if(!adjacency[a].Contains(b))adjacency[a].Add(b);if(!adjacency[b].Contains(a))adjacency[b].Add(a);}
            if(nodes.Count==0)return null;int Nearest(Vector3 p){int id=0;float best=float.MaxValue;for(int i=0;i<nodes.Count;i++){float d=(nodes[i]-p).sqrMagnitude;if(d<best){best=d;id=i;}}return id;}
            int from=Nearest(start),to=Nearest(goal);var queue=new Queue<int>();var prev=new int[nodes.Count];for(int i=0;i<prev.Length;i++)prev[i]=-1;
            queue.Enqueue(from);prev[from]=from;while(queue.Count>0){int i=queue.Dequeue();if(i==to)break;foreach(int n in adjacency[i])if(prev[n]<0){prev[n]=i;queue.Enqueue(n);}}
            if(prev[to]<0)return null;
            var path=new List<Vector3>();int cursor=to;while(cursor!=from){path.Add(nodes[cursor]);cursor=prev[cursor];}path.Add(nodes[from]);path.Reverse();return path;
        }
        private void DispatchService(string key,Vector3 target)
        {
            if(responders.Count>=4||driveSegments.Count==0)return;
            var prefab=Resources.Load<GameObject>("Environment/Vehicles/"+key);if(prefab==null)return;
            List<Vector3> route=null;
            for(int i=0;i<12;i++){var start=IncidentPoint(45,140);route=ServiceRoute(start,target);if(route!=null&&route.Count>=2)break;}
            if(route==null||route.Count<2)return;
            var unit=FitServiceModel(prefab,route[0]+Vector3.up*.07f,key=="ResponseFire"?7:key=="ResponseAmbulance"?5.2f:4.6f,false);if(unit==null)return;
            var lamp=new GameObject("Emergency beacon").AddComponent<Light>();lamp.transform.SetParent(unit,false);lamp.transform.localPosition=Vector3.up*(key=="ResponseFire"?2.8f:1.8f);lamp.type=LightType.Point;lamp.range=5;lamp.intensity=1.5f;lamp.color=Color.red;lamp.shadows=LightShadows.None;
            responders.Add(new ResponseUnit{root=unit,route=route,next=1,expires=Time.time+95,flash=lamp});
        }
        private void TickStreetServices(float dt)
        {
            for(int i=responders.Count-1;i>=0;i--)
            {
                var u=responders[i];if(u.root==null||Time.time>=u.expires){if(u.root!=null)Destroy(u.root.gameObject);responders.RemoveAt(i);continue;}
                if(u.flash!=null){u.flash.color=Mathf.FloorToInt(Time.time*5)%2==0?Color.red:Color.blue;u.flash.enabled=visualQuality>0&&(u.root.position-hero.position).sqrMagnitude<60*60;}
                if(u.next>=u.route.Count)continue;
                var dest=u.route[u.next]+Vector3.up*.07f;var delta=dest-u.root.position;
                if(delta.magnitude<.7f){u.next++;if(u.next>=u.route.Count)u.expires=Mathf.Min(u.expires,Time.time+25);continue;}
                u.root.rotation=Quaternion.Slerp(u.root.rotation,Quaternion.LookRotation(delta),dt*6);
                u.root.position=Vector3.MoveTowards(u.root.position,dest,dt*9);
            }
            if(Time.frameCount%20==0)foreach(var p in streetProps)if(p!=null)p.gameObject.SetActive((p.position-hero.position).sqrMagnitude<100*100);
        }
    }
}
