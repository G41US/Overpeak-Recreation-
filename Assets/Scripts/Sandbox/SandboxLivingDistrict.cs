using System.Collections.Generic;
using UnityEngine;
namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private GameObject[] districtBuildings;
        private readonly List<Citizen> citizens=new List<Citizen>();
        private class Citizen {public Transform root;public Animator animator;public int segment;public float t,speed,sign,side;public float scaredUntil;public Vector3 last;}
        private void PrepareDistrictAssets()
        {
            districtBuildings=Resources.LoadAll<GameObject>("Environment/Buildings");
        }
        private void FitDetailedBuilding(GameObject shell,List<Vector3> footprint,float height)
        {
            if(districtBuildings==null||districtBuildings.Length==0||height<8||height>75||footprint.Count>12)return;
            // Fit only approximately rectangular plots; retain OSM geometry and its collision for all other buildings.
            Vector3 axis=Vector3.right;float longest=0;
            for(int i=0;i<footprint.Count;i++){var d=footprint[(i+1)%footprint.Count]-footprint[i];if(d.sqrMagnitude>longest){longest=d.sqrMagnitude;axis=d.normalized;}}
            var other=Vector3.Cross(Vector3.up,axis);float minX=float.MaxValue,maxX=float.MinValue,minZ=float.MaxValue,maxZ=float.MinValue,area=0;
            for(int i=0;i<footprint.Count;i++)
            {
                var p=footprint[i];var q=footprint[(i+1)%footprint.Count];area+=p.x*q.z-q.x*p.z;
                float x=Vector3.Dot(p,axis),z=Vector3.Dot(p,other);minX=Mathf.Min(x,minX);maxX=Mathf.Max(x,maxX);minZ=Mathf.Min(z,minZ);maxZ=Mathf.Max(z,maxZ);
            }
            float w=maxX-minX,dz=maxZ-minZ;if(w<6||dz<6||w*dz<1||Mathf.Abs(area)*.5f/(w*dz)<.88f)return;
            var center=axis*(minX+maxX)*.5f+other*(minZ+maxZ)*.5f;
            // Limit density and constrain the new mesh to the plot. Lower-detail shell remains the distance LOD.
            int hash=Mathf.Abs(Mathf.RoundToInt(center.x*83+center.z*137))%100;
            if(hash>=90)return;
            var prefab=districtBuildings[hash%districtBuildings.Length];
            var pivot=new GameObject("Detailed plot "+prefab.name).transform;pivot.SetParent(shell.transform,false);pivot.position=center;pivot.rotation=Quaternion.LookRotation(other,Vector3.up);
            var model=Instantiate(prefab,pivot,false);var rs=model.GetComponentsInChildren<Renderer>();if(rs.Length==0){Destroy(pivot.gameObject);return;}
            Bounds local=new Bounds();bool first=true;
            foreach(var rr in rs)
            {
                var b=rr.bounds;
                for(int i=0;i<8;i++){var v=pivot.InverseTransformPoint(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));if(first){local=new Bounds(v,Vector3.zero);first=false;}else local.Encapsulate(v);}
            }
            if(local.size.x<.01f||local.size.y<.01f||local.size.z<.01f){Destroy(pivot.gameObject);return;}
            var scale=new Vector3(w/local.size.x,height/local.size.y,dz/local.size.z);
            model.transform.localScale=Vector3.Scale(model.transform.localScale,scale);
            model.transform.localPosition-=Vector3.Scale(new Vector3(local.center.x,local.min.y,local.center.z),scale);
            foreach(var c in model.GetComponentsInChildren<Collider>())c.enabled=false;
            var lod=shell.AddComponent<LODGroup>();
            lod.SetLODs(new[]{new LOD(.075f,rs),new LOD(.002f,new Renderer[]{shell.GetComponent<MeshRenderer>()})});
            lod.RecalculateBounds();
        }
        private void InitLivingDistrict()
        {
            if(driveSegments.Count==0)return;
            var models=new List<GameObject>();
            foreach(var key in new[]{"Civilian0","Civilian1","Civilian2","Hero1","Hero2"}){var p=Resources.Load<GameObject>("RealWorld/"+key);if(p!=null)models.Add(p);}
            if(models.Count==0)return;
            int count=Mathf.Min(32,driveSegments.Count*2);
            for(int i=0;i<count;i++)
            {
                int segment=(i*37)%driveSegments.Count;
                var root=new GameObject("Pedestrian "+i).transform;
                var v=SpawnVisual(models[i%models.Count],root);
                if(v==null){Destroy(root.gameObject);continue;}
                var animator=v.GetComponentInChildren<Animator>();
                if(animator!=null)animator.cullingMode=AnimatorCullingMode.CullCompletely;
                var c=new Citizen{root=root,animator=animator,segment=segment,t=(i%9)/9f,sign=i%2==0?1:-1,side=i%2==0?1:-1,speed=1.15f+(i%4)*.17f};
                citizens.Add(c);PlaceCitizen(c);
            }
        }
        private void PlaceCitizen(Citizen c)
        {
            var s=driveSegments[c.segment];var d=(s.b-s.a).normalized;var lateral=Vector3.Cross(Vector3.up,d);
            var p=Vector3.Lerp(s.a,s.b,c.t)+lateral*(s.width*.5f+.7f)*c.side+Vector3.up*.12f;
            c.root.position=p;c.root.rotation=Quaternion.LookRotation(d*c.sign);c.last=p;
        }
        private void TickLivingDistrict(float dt)
        {
            int activeLimit=visualQuality==0?12:visualQuality==1?24:32,active=0;
            // Reuse actors outside the view by relocating them onto nearby sidewalks.
            foreach(var c in citizens)
            {
                if(c.root==null)continue;
                float dist=Vector3.Distance(c.root.position,hero.position);
                if(city!=null&&(dist>130||c.segment<0))
                {
                    c.segment=hero.position.y<100?FindStreet(20,95,true):-1;
                    if(c.segment<0){c.root.gameObject.SetActive(false);continue;}
                    c.t=UnityEngine.Random.value;PlaceCitizen(c);dist=Vector3.Distance(c.root.position,hero.position);
                }
                else if(dist>130)
                {
                    if(driveSegments.Count>0)for(int i=0;i<8;i++){int id=UnityEngine.Random.Range(0,driveSegments.Count);var candidate=driveSegments[id];float range=Vector3.Distance((candidate.a+candidate.b)*.5f,hero.position);if(range>25&&range<90){c.segment=id;c.t=.3f;PlaceCitizen(c);break;}}
                    dist=Vector3.Distance(c.root.position,hero.position);
                }
                bool visible=dist<100&&active<activeLimit;c.root.gameObject.SetActive(visible);if(!visible)continue;active++;
                if((attackAnim>0&&dist<13)||(flying&&motor.velocity.magnitude>35&&dist<9))c.scaredUntil=Time.time+4;
                bool scared=Time.time<c.scaredUntil;var s=driveSegments[c.segment];float len=Vector3.Distance(s.a,s.b);
                c.t+=dt*c.speed*(scared?2.2f:1)*c.sign/Mathf.Max(1,len);
                if(c.t>1||c.t<0){c.t=Mathf.Clamp01(c.t);c.sign=-c.sign;}
                PlaceCitizen(c);
                if(c.animator!=null&&c.animator.runtimeAnimatorController!=null)c.animator.SetFloat("Speed",scared?1.5f:.7f);
            }
        }
    }
}
