Shader "Peak/HeroEye" {
 Properties { _MainTex ("Eye", 2D) = "white" {} }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 300
 CGPROGRAM
 #pragma surface surf HeroEye exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.0
 #include "HeroLight.cginc"
 sampler2D _MainTex;
 struct Input { float2 uv_MainTex; float4 tint : COLOR; };
 void surf(Input IN, inout HeroOutput o) { HeroFill(HeroEyeSurf(_MainTex,IN.uv_MainTex,IN.tint),o); }
 ENDCG
 }
 Fallback "Diffuse"
}
