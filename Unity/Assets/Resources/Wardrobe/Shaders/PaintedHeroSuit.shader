Shader "Peak/PaintedHeroSuit" {
 Properties { _PaintTex("Custom paint",2D)="black"{} _PaintEnabled("Paint",Float)=0  _MainTex ("Suit, a = gloss", 2D) = "gray" {} _Relief ("Relief, creases, knit", 2D) = "gray" {} _Weave ("Weave", 2D) = "gray" {}
  _Palette ("Use palette", Float) = 0 _BodyColor ("Body", Color) = (1,1,1,1) _AccentColor ("Accent", Color) = (1,1,1,1) }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 300
 CGPROGRAM
 #pragma surface surf HeroSuit exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.0
 #include "../../../Scripts/RecoveredFlight/HeroLight.cginc"
 sampler2D _MainTex,_Relief,_Weave,_PaintTex; half _PaintEnabled; fixed4 _BodyColor,_AccentColor; half _Palette;
 struct Input { float2 uv_MainTex; float4 tint : COLOR; };
 void surf(Input IN, inout HeroOutput o)
 {
  HeroSurf s=HeroSuitSurf(_MainTex,_Relief,_Weave,IN.uv_MainTex,IN.tint);
  // The wardrobe recolours the same fabric: body by brightness, accents where the original is coloured.
  float3 cloth=tex2D(_MainTex,IN.uv_MainTex).rgb; float luma=dot(cloth,float3(.299,.587,.114));
  float vivid=max(cloth.r,max(cloth.g,cloth.b))-min(cloth.r,min(cloth.g,cloth.b)),accent=saturate(vivid*2.3+smoothstep(.5,.85,luma)*.7);
  s.albedo=lerp(s.albedo,lerp(_BodyColor.rgb,_AccentColor.rgb,accent)*lerp(.24,1.12,sqrt(luma))*(luma>.001?dot(s.albedo,float3(.299,.587,.114))/luma:1),_Palette);
  fixed4 paint=tex2D(_PaintTex,IN.uv_MainTex); s.albedo=lerp(s.albedo,paint.rgb,paint.a*_PaintEnabled); HeroFill(s,o); o.Normal=normalize(float3(s.nrm,1));
 }
 ENDCG
 }
 Fallback "Diffuse"
}
