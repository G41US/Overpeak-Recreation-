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
 Cull Off
 Offset 0,[_Back]
 CGPROGRAM
 #pragma surface surf StandardSpecular vertex:vert finalcolor:Limit noforwardadd exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.5
 sampler2D _BumpMap; fixed4 _Deep,_Shallow; half _Wave; float _CityRain,_CityLookQuality,_CityNight;
 struct Input { float3 worldPos; };
 void vert(inout appdata_full v, out Input o) { UNITY_INITIALIZE_OUTPUT(Input,o); v.tangent=float4(1,0,0,-1); }
 void Limit(Input IN, SurfaceOutputStandardSpecular o, inout fixed4 c) { c.rgb=min(max(c.rgb,0),4); }
 void surf(Input IN, inout SurfaceOutputStandardSpecular o)
 {
  float2 p=IN.worldPos.xz; float t=_Time.y; float3 eye=_WorldSpaceCameraPos-IN.worldPos; float d=length(eye);
  float2 a=UnpackNormal(tex2D(_BumpMap,p/17+t*float2(.021,.013))).xy,b=UnpackNormal(tex2D(_BumpMap,p.yx/43+t*float2(-.009,.012))).yx;
  float rain=saturate(_CityRain);
  float2 n=(a+b)*_Wave*lerp(1,.28,saturate(d/900))*(1+rain*.65);
  if(_CityLookQuality>.5 && d<380) n+=UnpackNormal(tex2D(_BumpMap,p/3.8+t*float2(.06,-.035))).xy*(.08+.14*rain)*(1-saturate(d/380));
  o.Normal=normalize(float3(n,1));
  float down=saturate(eye.y/max(d,.01)); o.Albedo=lerp(_Deep.rgb,_Shallow.rgb,down*down);
  // Small wave crest foam: sparse at calm, thicker in storm; not fake shoreline depth.
  float crest=smoothstep(.56,.9,length(a+b))*(.035+rain*.14)*(1-saturate(d/700));
  o.Albedo=lerp(o.Albedo*lerp(1,.74,rain),float3(.46,.57,.57),crest);
  o.Specular=.022; o.Smoothness=lerp(lerp(.95,.81,rain),.80,saturate(d/1500)); o.Occlusion=1; o.Alpha=1;
 }
 ENDCG
 }
 Fallback "Diffuse"
}
