// Streets, pavement, lawns, bark and road paint. Tiled in world metres unless _UseUV.
Shader "Peak/CityGround" {
 Properties {
  _Color ("Tint", Color) = (1,1,1,1)
  _MainTex ("Colour, a = smoothness", 2D) = "gray" {}
  [Normal] _BumpMap ("Normal", 2D) = "bump" {}
  _Grime ("Macro noise", 2D) = "gray" {}
  _Tile ("Tile size m", Float) = 8
  _Bump ("Relief", Range(0,2)) = 1
  _Mix ("Break up the tiling", Range(0,1)) = 1
  _Patches ("Road repairs", Range(0,1)) = 0
  _UseUV ("Mesh uv instead of world", Float) = 0
  _Vertex ("Vertex colour", Range(0,1)) = 0
  _Paint ("Worn paint in vertex colour", Range(0,1)) = 0
  _Offset ("Depth offset", Float) = 0
 }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 200
 Offset [_Offset],[_Offset]
 CGPROGRAM
 #pragma surface surf Standard vertex:vert finalcolor:Limit fullforwardshadows exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.5
 #include "PeakCityCore.cginc"
 sampler2D _MainTex,_BumpMap,_Grime; fixed4 _Color; float _Tile,_Mix,_Patches,_UseUV,_Vertex,_Paint,_CityNight,_CityWet; half _Bump;
 struct Input { float2 metres; float4 tint : COLOR; float3 worldPos; float3 face; };
 void vert(inout appdata_full v, out Input o)
 {
  UNITY_INITIALIZE_OUTPUT(Input,o);
  float3 n=v.normal; v.tangent=float4(abs(n.y)>.7?float3(1,0,0):normalize(float3(-n.z,0,n.x)+float3(.00001,0,0)),-1);
  o.metres=v.texcoord.xy; o.face=UnityObjectToWorldNormal(n);
 }
 void Limit(Input IN, SurfaceOutputStandard o, inout fixed4 c) { c.rgb=CityLimit(c.rgb); }
 void surf(Input IN, inout SurfaceOutputStandard o)
 {
  float3 w=IN.worldPos; float2 p=abs(IN.face.y)>.5?w.xz:float2(dot(w.xz,float2(-IN.face.z,IN.face.x)),w.y);
  p=lerp(p,IN.metres,_UseUV); float2 q=p/_Tile;
  float2 macro=(tex2D(_Grime,w.xz/67).gg+tex2D(_Grime,w.xz/311).gg)*.5;
  float4 a=tex2D(_MainTex,q); float3 b=tex2D(_MainTex,float2(q.x*.58+q.y*.44,q.y*.58-q.x*.44)).rgb;
  float3 c=GroundColor(a.rgb,b,macro,p,_Mix,_Patches)*_Color.rgb;
  c*=lerp(1,ToLinear(IN.tint.rgb)*2,_Vertex);
  float wear=saturate((a.g*2.2+macro.x-.62)*1.6);
  c=lerp(c,lerp(ToLinear(IN.tint.rgb)*.62,a.rgb,wear*.55),_Paint);
  // Weather film is strongest on smooth asphalt/paving, not grass or raised walls.
  float wet=saturate(_CityWet)*smoothstep(.13,.5,a.a)*smoothstep(.55,.93,IN.face.y);
  float patch=smoothstep(.40,.60,macro.x);
  c*=lerp(1,.63,wet);
  o.Albedo=c; o.Metallic=0; o.Smoothness=lerp(a.a,lerp(.62,.90,patch),wet); o.Alpha=1;
  // Lamps beyond the few real lights still leave the street warm at night.
  o.Emission=c*float3(1,.66,.36)*(.22*_CityNight);
  o.Normal=normalize(float3(UnpackNormal(tex2D(_BumpMap,q)).xy*_Bump*lerp(1,.48,wet*patch),1));
 }
 ENDCG
 }
 Fallback "Diffuse"
}
