// Lightweight, analytic day/night sky plus two drifting layers of periodic original noise.
Shader "Peak/CitySky" {
 Properties {
   _CloudNoise ("Periodic cloud noise", 2D) = "gray" {}
   _CloudAmount ("Cloud amount", Range(0,1)) = .28
   _Drive ("Storm", Range(0,1)) = 0
   _Night ("Night", Range(0,1)) = 0
   _SunDirection ("Sun direction", Vector) = (.5,.5,.5,0)
   _MoonDirection ("Moon direction", Vector) = (-.4,.5,.4,0)
   _Twilight ("Twilight", Range(0,1))=0
   _HighAltitude ("Above clouds", Range(0,1))=0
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
    float _CloudAmount,_Drive,_Night,_Flash,_Twilight,_HighAltitude; float4 _SunDirection,_MoonDirection;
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
     zenith=lerp(zenith,lerp(float3(.015,.11,.30),float3(.002,.005,.018),_Night),_HighAltitude*.80);
     haze=lerp(haze,lerp(float3(.91,.49,.27),float3(.26,.13,.19),_Night),_Twilight*(1-_Drive)*.75);
     float3 col=lerp(haze,zenith,horizon);
     float3 sun=normalize(_SunDirection.xyz);
     float sunDot=saturate(dot(sun,d));
     float halo=pow(sunDot,16)*(.26*(1-_Night)+.025)* (1-_Drive*.92);
     float disc=smoothstep(.9988,.99955,sunDot)*(1-_Drive*.96);
     col+=halo*lerp(float3(1,.73,.38),float3(.5,.67,1),_Night);
     col+=disc*float3(3.0,2.30,1.45)*(1-_Night)*smoothstep(-.10,.015,sun.y);
     // Original MoonTexture/Moon object is the design reference; this small
     // analytic lunar disc uses the same periodic visual noise, not an external asset.
     float3 moon=normalize(_MoonDirection.xyz);float moonDot=saturate(dot(moon,d));
     float moonDisc=smoothstep(.9991,.99962,moonDot)*smoothstep(-.07,.025,moon.y)*_Night;
     float3 moonRight=normalize(cross(float3(.01,1,.02),moon)+float3(.0001,0,0));float3 moonUp=normalize(cross(moon,moonRight));
     float2 moonUv=float2(dot(d,moonRight),dot(d,moonUp))*17+.5;
     float crater=tex2D(_CloudNoise,moonUv*1.6).r*.65+tex2D(_CloudNoise,moonUv*4).r*.35;
     col+=moonDisc*lerp(float3(.55,.66,.82),float3(1.15,1.25,1.32),smoothstep(.28,.76,crater));
     col+=pow(moonDot,140)*float3(.055,.085,.15)*_Night;
     // Sparse stable stars become clearer above the cloud deck.
     float3 grid=floor(d*390);float star=frac(sin(dot(grid,float3(12.9898,78.233,39.425)))*43758.5453);
     col+=step(.9985,star)*.28*_Night*lerp(.25,1,_HighAltitude)*smoothstep(.04,.30,d.y)*(1-_Drive*.92);
     float2 plane=d.xz/max(.10,d.y+.16);
     float t=_Time.y*.0018;
     float coarse=tex2D(_CloudNoise,plane*.115+float2(t,t*.63)).r;
     float detail=tex2D(_CloudNoise,plane*.37+float2(-t*.12,t*.4)).r;
     float n=coarse*.78+detail*.22;
     float cutoff=lerp(.72,.29,_CloudAmount);
     float cover=smoothstep(cutoff,cutoff+.18,n)*smoothstep(.015,.23,d.y)*(1-_HighAltitude);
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
