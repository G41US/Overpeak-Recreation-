// Vertex colour: r hair roots, g blood, b occlusion, a lips (HeroLook.Prepare).
Shader "Peak/HeroSkin" {
 Properties { _Color ("Skin", Color) = (.7,.465,.365,1) _Hair ("Hair", Color) = (.13,.088,.066,1) _Pores ("Pores", 2D) = "gray" {} _Strands ("Strands", 2D) = "gray" {} }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 300
 CGPROGRAM
 #pragma surface surf HeroSkin exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.0
 #include "HeroLight.cginc"
 sampler2D _Pores,_Strands; fixed4 _Color,_Hair;
 struct Input { float2 uv_Pores; float4 tint : COLOR; };
 void surf(Input IN, inout HeroOutput o)
 {
  HeroSurf s=HeroSkinSurf(_Pores,_Strands,IN.uv_Pores,IN.tint,_Color.rgb,_Hair.rgb);
  HeroFill(s,o); o.Normal=normalize(float3(s.nrm,1));
 }
 ENDCG
 }
 Fallback "Diffuse"
}
