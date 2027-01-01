using UnityEngine;

// Suit fabric, chest emblem, belt and cape cloth, drawn in code.
public static class HeroSuit
{
    static Texture2D fabric;

    public static void Dress(Transform body,Animator a,Transform owner)
    {
        foreach(var r in body.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var mats=r.sharedMaterials;
            for(int i=0;i<mats.Length;i++)
            {
                if(!mats[i]||!mats[i].name.Contains("suit"))continue;
                var m=mats[i]=new Material(mats[i]);m.color=new Color(.05f,.14f,.5f);m.mainTexture=SuitFabric();m.mainTextureScale=Vector2.one*9;
                m.SetFloat("_Glossiness",.42f);m.SetFloat("_Metallic",.05f);
            }
            r.sharedMaterials=mats;r.updateWhenOffscreen=true;
        }
        var left=a.GetBoneTransform(HumanBodyBones.LeftUpperArm);var right=a.GetBoneTransform(HumanBodyBones.RightUpperArm);
        var chest=a.GetBoneTransform(HumanBodyBones.UpperChest)??a.GetBoneTransform(HumanBodyBones.Chest)??a.GetBoneTransform(HumanBodyBones.Spine);
        var hips=a.GetBoneTransform(HumanBodyBones.Hips);var rotation=owner.rotation;
        Shield(chest,(left.position+right.position)*.5f-owner.up*.14f+owner.forward*.19f,rotation);
        Part(PrimitiveType.Cube,hips,hips.position+owner.forward*.11f,new Vector3(.30f,.065f,.08f),Cloth(new Color(.83f,.54f,.075f),.25f,.35f),rotation);
        Part(PrimitiveType.Cube,hips,hips.position+owner.forward*.155f,new Vector3(.09f,.07f,.035f),Cloth(new Color(.95f,.65f,.10f),.12f,.4f),rotation);
    }
    public static Material Cape(){var m=Cloth(new Color(.62f,.03f,.05f),0,.34f);m.mainTexture=SuitFabric();m.mainTextureScale=new Vector2(7,10);return m;}
    static Material Cloth(Color c,float metal,float smooth){var m=new Material(Shader.Find("Standard")){color=c};m.SetFloat("_Metallic",metal);m.SetFloat("_Glossiness",smooth);return m;}
    static void Part(PrimitiveType shape,Transform bone,Vector3 at,Vector3 size,Material m,Quaternion rotation)
    {
        var o=GameObject.CreatePrimitive(shape);Object.Destroy(o.GetComponent<Collider>());o.GetComponent<Renderer>().sharedMaterial=m;
        o.transform.SetPositionAndRotation(at,rotation);o.transform.localScale=size;o.transform.SetParent(bone,true);
    }

    static void Shield(Transform parent,Vector3 position,Quaternion rotation)
    {
        // Original shield mesh with a mountain-peak mark.
        var shield=new GameObject("Caped hero shield",typeof(MeshFilter),typeof(MeshRenderer));
        shield.transform.position=position;shield.transform.rotation=rotation;shield.transform.SetParent(parent,true);
        var mesh=new Mesh{name="Hero shield"};
        mesh.vertices=new[]{new Vector3(-.14f,.045f,0),new Vector3(-.075f,.105f,0),new Vector3(.075f,.105f,0),new Vector3(.14f,.045f,0),new Vector3(0,-.115f,0),Vector3.zero};
        mesh.uv=new[]{new Vector2(0,.7f),new Vector2(.23f,1),new Vector2(.77f,1),new Vector2(1,.7f),new Vector2(.5f,0),new Vector2(.5f,.5f)};
        mesh.triangles=new[]{0,5,1,1,5,2,2,5,3,3,5,4,4,5,0};
        mesh.RecalculateNormals();mesh.RecalculateBounds();
        var texture=HeroEmblemTexture();
        var mat=Cloth(Color.white,.08f,.3f);mat.mainTexture=texture;
        shield.GetComponent<MeshFilter>().sharedMesh=mesh;shield.GetComponent<MeshRenderer>().sharedMaterial=mat;
    }

    // Tileable scale-weave knit: offset rows of small scales with soft shading.
    static Texture2D SuitFabric()
    {
        if(fabric!=null)return fabric;
        const int S=256,C=16;
        var px=new Color32[S*S];
        for(int y=0;y<S;y++)for(int x=0;x<S;x++)
        {
            int row=y/C;float fx=((x+(row%2==1?C/2:0))%C+.5f)/C,fy=(y%C+.5f)/C;
            float d=new Vector2(fx-.5f,fy-.25f).magnitude;
            float shade=.93f-.22f*Mathf.SmoothStep(0,1,(d-.25f)/.35f)+((x*73+y*151)%97)/97f*.05f;
            byte v=(byte)(Mathf.Clamp01(shade)*255);px[y*S+x]=new Color32(v,v,v,255);
        }
        fabric=new Texture2D(S,S,TextureFormat.RGBA32,true);fabric.SetPixels32(px);
        fabric.wrapMode=TextureWrapMode.Repeat;fabric.filterMode=FilterMode.Trilinear;fabric.anisoLevel=4;fabric.Apply(true,true);
        return fabric;
    }

    static bool InPolygon(Vector2 p,Vector2[] poly)
    {
        bool inside=false;
        for(int i=0,j=poly.Length-1;i<poly.Length;j=i++)
            if((poly[i].y>p.y)!=(poly[j].y>p.y)&&p.x<(poly[j].x-poly[i].x)*(p.y-poly[i].y)/(poly[j].y-poly[i].y)+poly[i].x)inside=!inside;
        return inside;
    }

    // Gold-rimmed red shield with a gold mountain-peak chevron.
    static Texture2D HeroEmblemTexture()
    {
        const int S=256;
        var shield=new[]{new Vector2(0,.7f),new Vector2(.23f,1),new Vector2(.77f,1),new Vector2(1,.7f),new Vector2(.5f,0)};
        var center=new Vector2(.5f,.6f);var inner=new Vector2[shield.Length];
        for(int i=0;i<shield.Length;i++)inner[i]=center+(shield[i]-center)*.8f;
        var outerPeak=new[]{new Vector2(.20f,.30f),new Vector2(.5f,.82f),new Vector2(.80f,.30f)};
        var innerPeak=new[]{new Vector2(.35f,.30f),new Vector2(.5f,.58f),new Vector2(.65f,.30f)};
        Color gold=new Color(1f,.76f,.14f),red=new Color(.70f,.03f,.06f);
        var px=new Color[S*S];
        for(int y=0;y<S;y++)for(int x=0;x<S;x++)
        {
            var c=Color.clear;
            for(int sy=0;sy<2;sy++)for(int sx=0;sx<2;sx++)
            {
                var p=new Vector2((x+.25f+sx*.5f)/S,(y+.25f+sy*.5f)/S);
                bool peak=InPolygon(p,outerPeak)&&!InPolygon(p,innerPeak);
                c+=(InPolygon(p,inner)&&!peak?red:gold)*.25f;
            }
            c.a=1;px[y*S+x]=c;
        }
        var tex=new Texture2D(S,S,TextureFormat.RGBA32,true);tex.SetPixels(px);tex.Apply(true,true);
        return tex;
    }
}
