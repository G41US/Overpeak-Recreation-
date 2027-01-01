// Reconstructed palette treatment on original fabric detail, not the original game shader.
Shader "Peak/SuitPalette" {
 Properties {
  _MainTex("Original fabric reference",2D)="white"{}
  _BodyColor("Body palette", Color)=(1,1,1,1)
  _AccentColor("Accent palette",Color)=(1,1,1,1)
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows
  #pragma target 3.0
  sampler2D _MainTex; fixed4 _BodyColor,_AccentColor;
  struct Input {float2 uv_MainTex;};
  void surf(Input i,inout SurfaceOutputStandard o){
   fixed3 original=tex2D(_MainTex,i.uv_MainTex).rgb;
   half luma=dot(original,half3(.299,.587,.114));
   half saturation=max(original.r,max(original.g,original.b))-min(original.r,min(original.g,original.b));
   // Preserve high-frequency texture and linework, with accents based on existing color contrast.
   half accent=saturate(saturation*2.3+smoothstep(.5,.85,luma)*.7);
   half shade=lerp(.24,1.12,sqrt(saturate(luma)));
   o.Albedo=saturate(lerp(_BodyColor.rgb,_AccentColor.rgb,accent)*shade);
   o.Metallic=.04; o.Smoothness=.26; o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Diffuse"
}
