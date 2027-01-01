// Lightweight, analytic day/night sky plus two drifting layers of periodic original noise.
Shader "Peak/CitySky" {
 Properties {
   _CloudNoise ("Periodic cloud noise", 2D) = "gray" {}
   _CloudAmount ("Cloud amount", Range(0,1)) = .28
   _Drive ("Storm", Range(0,1)) = 0
   _Night ("Night", Range(0,1)) = 0
   _SunDirection ("Sun direction", Vector) = (.5,.5,.5,0)
   _Flash ("Storm flash", Range(0,1)) = 0
 }
 SubShader {
   Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
   Cull Off ZWrite Off
   Pass {
    CGPROGRAM
    #pragma vertex vert
    #pragma fragment frag
    #pragma target 3.0
    #include "UnityCG.cginc"
    sampler2D _CloudNoise;
    float _CloudAmount,_Drive,_Night,_Flash; float4 _SunDirection;
    struct appdata { float4 vertex:POSITION; };
    struct v2f {float4 vertex:SV_POSITION; float3 direction:TEXCOORD0;};
    v2f vert(appdata v){v2f o;o.vertex=UnityObjectToClipPos(v.vertex);o.direction=v.vertex.xyz;return o;}
    fixed4 frag(v2f i):SV_Target {
     float3 d=normalize(i.direction);float h=saturate(d.y);
     float horizon=pow(h,.46);
     float3 zenith=lerp(float3(.06,.26,.57),float3(.008,.017,.053),_Night);
     float3 haze=lerp(float3(.66,.77,.87),float3(.055,.08,.14),_Night);
     zenith=lerp(zenith,float3(.21,.26,.33)*(1-.73*_Night),_Drive);
     haze=lerp(haze,float3(.44,.49,.55)*(1-.73*_Night),_Drive);
     float3 col=lerp(haze,zenith,horizon);
     float3 sun=normalize(_SunDirection.xyz);
     float sunDot=saturate(dot(sun,d));
     float halo=pow(sunDot,16)*(.26*(1-_Night)+.025)* (1-_Drive*.92);
     float disc=smoothstep(.9988,.99955,sunDot)*(1-_Drive*.96);
     col+=halo*lerp(float3(1,.73,.38),float3(.5,.67,1),_Night);
     col+=disc*lerp(float3(3.0,2.30,1.45),float3(.55,.65,.85),_Night);
     float2 plane=d.xz/max(.10,d.y+.16);
     float t=_Time.y*.0018;
     float coarse=tex2D(_CloudNoise,plane*.115+float2(t,t*.63)).r;
     float detail=tex2D(_CloudNoise,plane*.37+float2(-t*.12,t*.4)).r;
     float n=coarse*.78+detail*.22;
     float cutoff=lerp(.72,.29,_CloudAmount);
     float cover=smoothstep(cutoff,cutoff+.18,n)*smoothstep(.015,.23,d.y);
     float rim=smoothstep(cutoff-.055,cutoff+.13,n)-smoothstep(cutoff+.16,cutoff+.3,n);
     float3 cloud=lerp(float3(.92,.94,.97),float3(.09,.12,.19),_Night);
     cloud*=lerp(.75,1.05,detail);
     cloud=lerp(cloud,float3(.36,.39,.43)*(1-.77*_Night),_Drive);
     cloud+=rim*halo*.5;col=lerp(col,cloud,cover);
     col=lerp(lerp(float3(.35,.43,.51),float3(.028,.037,.055),_Night),col,smoothstep(-.28,.04,d.y));
     col+=_Flash*.14;
     return float4(max(0,col),1);
    }
    ENDCG
   }
 }
 Fallback "Skybox/Procedural"
}
