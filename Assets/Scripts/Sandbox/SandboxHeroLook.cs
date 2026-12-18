using UnityEngine;

namespace OverPeak.Sandbox
{
    // Suit fabric and an original chest emblem, drawn in code so the hero does not look painted-on.
    public sealed partial class SandboxGame
    {
        private Texture2D suitFabric;

        // Tileable scale-weave knit: offset rows of small scales with soft shading.
        private Texture2D SuitFabric()
        {
            if(suitFabric!=null)return suitFabric;
            const int S=256,C=16;
            var px=new Color32[S*S];
            for(int y=0;y<S;y++)for(int x=0;x<S;x++)
            {
                int row=y/C;float fx=((x+(row%2==1?C/2:0))%C+.5f)/C,fy=(y%C+.5f)/C;
                float d=new Vector2(fx-.5f,fy-.25f).magnitude;
                float shade=.93f-.22f*Mathf.SmoothStep(0,1,(d-.25f)/.35f)+Hash01(x,y,41)*.05f;
                byte v=(byte)(Mathf.Clamp01(shade)*255);px[y*S+x]=new Color32(v,v,v,255);
            }
            suitFabric=new Texture2D(S,S,TextureFormat.RGBA32,true);suitFabric.SetPixels32(px);
            suitFabric.wrapMode=TextureWrapMode.Repeat;suitFabric.filterMode=FilterMode.Trilinear;suitFabric.anisoLevel=4;suitFabric.Apply(true,true);
            return suitFabric;
        }

        private void ApplySuitFabric(MaterialPropertyBlock block)
        {
            block.SetTexture("_MainTex",SuitFabric());block.SetVector("_MainTex_ST",new Vector4(9,9,0,0));
            block.SetFloat("_Glossiness",.42f);block.SetFloat("_Metallic",.05f);
        }

        private static bool InPolygon(Vector2 p,Vector2[] poly)
        {
            bool inside=false;
            for(int i=0,j=poly.Length-1;i<poly.Length;j=i++)
                if((poly[i].y>p.y)!=(poly[j].y>p.y)&&p.x<(poly[j].x-poly[i].x)*(p.y-poly[i].y)/(poly[j].y-poly[i].y)+poly[i].x)inside=!inside;
            return inside;
        }

        // Gold-rimmed red shield with a gold mountain-peak chevron (original mark, not a letter).
        private Texture2D HeroEmblemTexture()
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
}
