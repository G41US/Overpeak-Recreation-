// Leaf cards (the mesh carries both windings): cut-out, wrapped light, sun shining through, a little wind.
Shader "Peak/CityLeaves" {
 Properties {
  _Color ("Tint", Color) = (1,1,1,1)
  _MainTex ("Leaves", 2D) = "white" {}
  _Cutoff ("Cutoff", Range(0,1)) = 0.4
  _Wind ("Wind m", Range(0,0.5)) = 0.09
 }
 SubShader {
 Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
 LOD 200
 CGPROGRAM
 #pragma surface surf Leaf vertex:vert alphatest:_Cutoff addshadow noforwardadd exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.5
 #include "PeakCityCore.cginc"
 sampler2D _MainTex; fixed4 _Color; half _Wind; float _CityNight;
 struct Input { float2 uv_MainTex; float4 tint : COLOR; float3 worldPos; };
 half4 LightingLeaf(SurfaceOutput s, half3 lightDir, half3 viewDir, half atten)
 {
  half wrap=saturate((dot(s.Normal,lightDir)+.35)/1.35); half through=pow(saturate(dot(viewDir,-lightDir)),3)*.6;
  half4 c; c.rgb=s.Albedo*_LightColor0.rgb*atten*(wrap+through*half3(1,1,.55)); c.a=s.Alpha; return c;
 }
 void vert(inout appdata_full v)
 {
  float3 w=mul(unity_ObjectToWorld,v.vertex).xyz; float t=_Time.y;
  v.vertex.xz+=float2(sin(t*1.7+w.x*.9+w.y),cos(t*1.3+w.z*.8+w.y*1.4))*_Wind*saturate(w.y*.12);
 }
 void surf(Input IN, inout SurfaceOutput o)
 {
  fixed4 t=tex2D(_MainTex,IN.uv_MainTex); o.Albedo=t.rgb*_Color.rgb*ToLinear(IN.tint.rgb); o.Alpha=t.a;
  o.Emission=o.Albedo*float3(1,.7,.4)*(.16*_CityNight*exp(-max(IN.worldPos.y-3,0)*.12));
 }
 ENDCG
 }
 Fallback "Legacy Shaders/Transparent/Cutout/Diffuse"
}
