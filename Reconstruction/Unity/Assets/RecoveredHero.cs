using UnityEngine;
using System;

public static class RecoveredHero
{
    [Serializable] class Model { public Bone[] rig; public Part[] parts; }
    [Serializable] class Bone { public string name; public int parent; public float[] p,r; }
    [Serializable] class Part { public string name; public float[] pos,norm,uv,weights; public int[] bones,tri,cuts; }
    static Vector3 V(float[] a,int k) => new Vector3(a[k],a[k+1],a[k+2]);
    public static GameObject Build()
    {
        var file = Resources.Load<TextAsset>("RecoveredHero");
        if (!file) throw new InvalidOperationException("Missing Resources/RecoveredHero.json");
        var model=JsonUtility.FromJson<Model>(file.text);
        var root=new GameObject("MC_Remake");
        var joints=new Transform[model.rig.Length];
        var bind=new Matrix4x4[joints.Length];
        for(int i=0;i<joints.Length;i++){
            var b=model.rig[i];
            Transform tr=joints[i]=new GameObject(b.name).transform;
            tr.SetParent(b.parent<0?root.transform:joints[b.parent],false);
            tr.localPosition=V(b.p,0);
            tr.localRotation=new Quaternion(b.r[0],b.r[1],b.r[2],b.r[3]).normalized;
            bind[i]=tr.worldToLocalMatrix;
        }
        foreach(var p in model.parts){
            int n=p.pos.Length/3;
            var v=new Vector3[n];var normal=new Vector3[n];var uv=new Vector2[n];var w=new BoneWeight[n];
            for(int i=0;i<n;i++){
                int k=i*4;
                v[i]=V(p.pos,i*3);normal[i]=V(p.norm,i*3);
                uv[i]=new Vector2(p.uv[2*i],p.uv[2*i+1]);
                w[i]=new BoneWeight{
                    boneIndex0=p.bones[k],boneIndex1=p.bones[k+1],boneIndex2=p.bones[k+2],boneIndex3=p.bones[k+3],
                    weight0=p.weights[k],weight1=p.weights[k+1],weight2=p.weights[k+2],weight3=p.weights[k+3]};
            }
            var mesh=new Mesh{name=p.name,vertices=v,normals=normal,uv=uv,bindposes=bind,boneWeights=w,subMeshCount=p.cuts.Length};
            var materials=new Material[p.cuts.Length];
            var shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")??Shader.Find("Sprites/Default");
            int offset=0;
            for(int j=0;j<p.cuts.Length;j++){
                mesh.SetTriangles(p.tri,offset,p.cuts[j],j,false);
                offset+=p.cuts[j];
                Color c=p.name=="Torso"?new Color32(31,48,80,255):p.name=="HeroCape"?new Color32(136,23,39,255):
                    p.name=="Hair"?new Color32(39,28,23,255):j==0?new Color32(190,132,99,255):new Color32(235,226,217,255);
                if(p.name=="HeroCape"){var two=Shader.Find("OverPeakPreview/TwoSidedCape");materials[j]=new Material(two?two:shader){name=p.name+j,color=new Color(.008f,.009f,.012f)};}else materials[j]=new Material(shader){name=p.name+j,color=c};
                if(p.name=="Skin"&&j==1){var eyes=Resources.Load<Texture2D>("OriginalTextures/Eye");if(eyes){materials[j].mainTexture=eyes;materials[j].color=Color.white;}}
                if(p.name=="Torso"){var suit=Resources.Load<Texture2D>("OriginalTextures/Suit_Alt");if(suit){materials[j].mainTexture=suit;materials[j].color=Color.white;}}
                if(p.name=="HeroCape" && materials[j].HasProperty("_Cull"))materials[j].SetFloat("_Cull",0);
            }
            mesh.RecalculateBounds();mesh.RecalculateTangents();
            var child=new GameObject(p.name);
            child.transform.SetParent(root.transform,false);
            var skin=child.AddComponent<SkinnedMeshRenderer>();
            skin.bones=joints;skin.rootBone=joints[0];skin.sharedMesh=mesh;skin.sharedMaterials=materials;
            skin.localBounds=new Bounds(Vector3.zero,Vector3.one*5f);
        }
        return root;
    }
}
