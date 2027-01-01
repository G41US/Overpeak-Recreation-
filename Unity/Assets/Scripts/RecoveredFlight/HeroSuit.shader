Shader "Peak/HeroSuit" {
 Properties { _MainTex ("Suit, a = gloss", 2D) = "gray" {} _Relief ("Relief, creases, knit", 2D) = "gray" {} _Weave ("Weave", 2D) = "gray" {} }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 300
 CGPROGRAM
 #pragma surface surf HeroSuit exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.0
 #include "HeroLight.cginc"
 sampler2D _MainTex,_Relief,_Weave;
 struct Input { float2 uv_MainTex; float4 tint : COLOR; };
 void surf(Input IN, inout HeroOutput o)
 {
  HeroSurf s=HeroSuitSurf(_MainTex,_Relief,_Weave,IN.uv_MainTex,IN.tint);
  HeroFill(s,o); o.Normal=normalize(float3(s.nrm,1));
 }
 ENDCG
 }
 Fallback "Diffuse"
}
