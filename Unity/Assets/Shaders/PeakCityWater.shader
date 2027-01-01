// Harbour and lakes: two drifting swells over dark water, sky from the reflection probe. No grab pass.
Shader "Peak/CityWater" {
 Properties {
  _Deep ("Water", Color) = (0.055,0.105,0.11,1)
  _Shallow ("Seen from above", Color) = (0.10,0.16,0.145,1)
  [Normal] _BumpMap ("Swell", 2D) = "bump" {}
  _Wave ("Wave height", Range(0,2)) = 0.55
  _Back ("Depth steps pushed back", Float) = 0
 }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 200
 Offset 0,[_Back]
 CGPROGRAM
 #pragma surface surf StandardSpecular vertex:vert finalcolor:Limit noforwardadd exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.5
 sampler2D _BumpMap; fixed4 _Deep,_Shallow; half _Wave;
 struct Input { float3 worldPos; };
 void vert(inout appdata_full v, out Input o) { UNITY_INITIALIZE_OUTPUT(Input,o); v.tangent=float4(1,0,0,-1); }
 void Limit(Input IN, SurfaceOutputStandardSpecular o, inout fixed4 c) { c.rgb=min(max(c.rgb,0),4); }
 void surf(Input IN, inout SurfaceOutputStandardSpecular o)
 {
  float2 p=IN.worldPos.xz; float t=_Time.y; float3 eye=_WorldSpaceCameraPos-IN.worldPos; float d=length(eye);
  float2 a=UnpackNormal(tex2D(_BumpMap,p/17+t*float2(.021,.013))).xy,b=UnpackNormal(tex2D(_BumpMap,p.yx/43+t*float2(-.009,.012))).yx;
  float2 n=(a+b)*_Wave*lerp(1,.35,saturate(d/900));
  o.Normal=normalize(float3(n,1));
  float down=saturate(eye.y/max(d,.01)); o.Albedo=lerp(_Deep.rgb,_Shallow.rgb,down*down);
  o.Specular=.022; o.Smoothness=lerp(.93,.80,saturate(d/1500)); o.Occlusion=1; o.Alpha=1;
 }
 ENDCG
 }
 Fallback "Diffuse"
}
