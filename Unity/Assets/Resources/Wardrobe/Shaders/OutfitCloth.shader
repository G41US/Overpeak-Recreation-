Shader "Peak/OutfitCloth" {
 Properties { _Color("Base colour", Color)=(1,1,1,1) _AccentColor("Mask accent",Color)=(1,1,1,1) _MaskMode("Original RGB mask",Float)=0 _MainTex("Original reference texture",2D)="white"{} _PaintTex("Custom paint RGBA",2D)="black"{} _PaintEnabled("Paint layer",Float)=0 _Metallic("Metallic",Range(0,1))=.05 _Glossiness("Smoothness",Range(0,1))=.28 _Glow("Emission",Color)=(0,0,0,0) }
 SubShader { Tags {"RenderType"="Opaque"} LOD 200 Cull Off
 CGPROGRAM
 #pragma surface surf Standard fullforwardshadows addshadow
 #pragma target 3.0
 sampler2D _MainTex,_PaintTex; fixed4 _Color,_AccentColor,_Glow; half _Metallic,_Glossiness,_PaintEnabled,_MaskMode;
 struct Input {float2 uv_MainTex;};
 void surf(Input IN,inout SurfaceOutputStandard o) {
  fixed4 tex=tex2D(_MainTex,IN.uv_MainTex);
  fixed4 paint=tex2D(_PaintTex,IN.uv_MainTex);
  fixed3 fabric=lerp(tex.rgb*_Color.rgb,lerp(_Color.rgb,_AccentColor.rgb,saturate(tex.g)),_MaskMode);
  o.Albedo=lerp(fabric,paint.rgb,paint.a*_PaintEnabled);
  o.Metallic=_Metallic; o.Smoothness=_Glossiness; o.Emission=_Glow.rgb; o.Alpha=1;
 }
 ENDCG
 }
 Fallback "Diffuse"
}
