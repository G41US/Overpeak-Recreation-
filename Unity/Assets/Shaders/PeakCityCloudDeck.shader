// Two flat, world-space cloud layers derived from the original OverCloudsPlane
// design (the original local transform is not treated as physical altitude).
// One material, two meshes, no collider, texture grab or raymarch.
Shader "Peak/CityCloudDeck"
{
 Properties {
  _CloudNoise ("Periodic cloud noise", 2D)="gray" {}
  _CloudAmount ("Cloud cover", Range(0,1))=.28
  _Drive ("Weather", Range(0,1))=0
  _Night ("Night", Range(0,1))=0
 }
 SubShader {
 Tags { "Queue"="Transparent-50" "RenderType"="Transparent" }
 Cull Off ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
 Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #include "UnityCG.cginc"
 sampler2D _CloudNoise; float _CloudAmount,_Drive,_Night;
 struct a {float4 vertex:POSITION;};
 struct v {float4 pos:SV_POSITION;float3 world:TEXCOORD0;};
 v vert(a i){v o;o.pos=UnityObjectToClipPos(i.vertex);o.world=mul(unity_ObjectToWorld,i.vertex).xyz;return o;}
 fixed4 frag(v i):SV_Target
 {
  float2 p=i.world.xz;float t=_Time.y*.0013;
  float coarse=tex2D(_CloudNoise,p*.00019+float2(t,t*.5)).r;
  float detail=tex2D(_CloudNoise,p*.00066+float2(-t*.27,t*.71)).r;
  float fine=tex2D(_CloudNoise,p*.0018+float2(t*.11,-t*.5)).r;
  float n=coarse*.62+detail*.28+fine*.10;
  float edge=lerp(.70,.29,_CloudAmount),cover=smoothstep(edge,edge+.15,n);
  float rim=smoothstep(edge-.045,edge+.09,n)-smoothstep(edge+.08,edge+.25,n);
  float above=smoothstep(-50,50,_WorldSpaceCameraPos.y-i.world.y);
  float3 bottom=lerp(float3(.58,.66,.73),float3(.32,.36,.43),_Drive);
  float3 top=lerp(float3(.94,.96,1),float3(.71,.75,.82),_Drive*.45);
  float3 c=lerp(bottom,top,above)*lerp(.74,1.1,detail)+rim*.13;
  c=lerp(c,lerp(float3(.045,.065,.10),float3(.15,.20,.29),above),_Night);
  float distance=length(i.world-_WorldSpaceCameraPos);
  float crossing=smoothstep(15,115,abs(_WorldSpaceCameraPos.y-i.world.y));
  float fade=(1-smoothstep(6500,9100,distance))*crossing;
  return float4(c,cover*fade*lerp(.70,.91,above));
 }
 ENDCG
 }
 }
 Fallback Off
}
