using UnityEngine;
namespace OverPeak.Sandbox
{
    public sealed partial class SandboxGame
    {
        private FlowingCape capeSimulation;
        private void BuildFlowingCape(Transform chest,Transform left,Transform right,float width)
        {
            var o=new GameObject("Dynamic fabric cape");o.transform.SetParent(importedHero.transform,false);
            capeSimulation=o.AddComponent<FlowingCape>();
            var capeCloth=HeroArmor(new Color(.62f,.03f,.05f),0,.34f);capeCloth.mainTexture=SuitFabric();capeCloth.mainTextureScale=new Vector2(7,10);
            capeSimulation.Initialize(chest,left,right,hero,width,capeCloth);
        }
        private void TickCape()
        {
            if(capeSimulation!=null)capeSimulation.Step(motor.velocity,flying,flightPoseBlend,Time.deltaTime);
        }
    }
    // A small, double-sided spring-damped fabric grid. Geometry is updated after the humanoid pose.
    public sealed class FlowingCape:MonoBehaviour
    {
        const int Rows=17,Cols=11,Count=Rows*Cols;
        Transform chest,left,right,owner;
        Mesh mesh;Vector3[] offsets=new Vector3[Count],verts=new Vector3[Count*2];
        float width;bool ready;
        public void Initialize(Transform c,Transform l,Transform r,Transform h,float w,Material material)
        {
            chest=c;left=l;right=r;owner=h;width=w;
            mesh=new Mesh{name="Double-sided flowing fabric"};mesh.MarkDynamic();
            var uv=new Vector2[Count*2];var tri=new int[(Rows-1)*(Cols-1)*12];int k=0;
            for(int y=0;y<Rows;y++)for(int x=0;x<Cols;x++){int i=y*Cols+x;uv[i]=uv[i+Count]=new Vector2(x/(float)(Cols-1),1-y/(float)(Rows-1));}
            for(int y=0;y<Rows-1;y++)for(int x=0;x<Cols-1;x++){int a=y*Cols+x,b=a+1,c0=a+Cols,d=c0+1;tri[k++]=a;tri[k++]=b;tri[k++]=c0;tri[k++]=b;tri[k++]=d;tri[k++]=c0;tri[k++]=a+Count;tri[k++]=c0+Count;tri[k++]=b+Count;tri[k++]=b+Count;tri[k++]=c0+Count;tri[k++]=d+Count;}
            mesh.vertices=verts;mesh.uv=uv;mesh.triangles=tri;
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;gameObject.AddComponent<MeshRenderer>().sharedMaterial=material;
        }
        public void Step(Vector3 velocity,bool flying,float flight,float dt)
        {
            if(mesh==null||left==null||right==null)return;
            var side=(right.position-left.position).normalized;if(side.sqrMagnitude<.1f)side=owner.right;
            var forward=owner.forward;
            if(flying&&flight>.1f&&velocity.sqrMagnitude>4)forward=velocity.normalized;
            var normal=Vector3.Cross(side,forward).normalized;if(normal.sqrMagnitude<.1f)normal=Vector3.down;
            var back=Vector3.Slerp(-owner.forward,Vector3.up,flight).normalized;
            var anchor=(left.position+right.position)*.5f+back*.13f+Vector3.up*.025f;
            float wind=Mathf.Clamp01(velocity.magnitude/25);
            var fall=Vector3.Lerp(Vector3.down,-forward,Mathf.Clamp01(wind*.87f+flight*.35f)).normalized;
            if(fall.sqrMagnitude<.1f)fall=-forward;
            for(int y=0;y<Rows;y++)for(int x=0;x<Cols;x++)
            {
                int i=y*Cols+x;float t=y/(float)(Rows-1),u=x/(float)(Cols-1)*2-1;
                float wave=Mathf.Sin(t*9-Time.time*(3+wind*8)+u*3)*(.015f+wind*.035f)*t;
                float fold=Mathf.Sin(u*10+t*2)*.025f*t;
                var offset=side*u*width*(.46f+.30f*t)+fall*(1.22f*t)+back*(.10f*t)+normal*(wave+fold);
                // Damping relative to the moving shoulders rather than world space prevents the fabric stretching behind a fast-moving hero.
                if(!ready||y==0)offsets[i]=offset;else offsets[i]=Vector3.Lerp(offsets[i],offset,1-Mathf.Exp(-dt*Mathf.Lerp(32,15,t)));
                offsets[i]=Vector3.ClampMagnitude(offsets[i],1.42f);
                verts[i]=verts[i+Count]=transform.InverseTransformPoint(anchor+offsets[i]);
            }
            ready=true;mesh.vertices=verts;mesh.RecalculateNormals();mesh.RecalculateBounds();
        }
        private void OnDestroy(){if(mesh!=null)Destroy(mesh);}
    }
}
