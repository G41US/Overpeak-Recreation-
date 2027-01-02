// Shared baked-looking illumination under real streamed lamp coordinates.
// One additive mesh per detail tile, never a dynamic Light or a shadow map.
Shader "Peak/CityLampPool"
{
 SubShader {
  Tags { "Queue"="Transparent-20" "RenderType"="Transparent" }
  Cull Off ZWrite Off ZTest LEqual Offset -2,-2
  Blend One One
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "UnityCG.cginc"
   float _CityNight,_CityWet;
   struct a { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
   struct v { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 tint:COLOR; UNITY_FOG_COORDS(1) };
   v vert(a i){v o;o.pos=UnityObjectToClipPos(i.vertex);o.uv=i.uv;o.tint=i.color;UNITY_TRANSFER_FOG(o,o.pos);return o;}
   fixed4 frag(v i):SV_Target
   {
    float2 p=i.uv*2-1;
    float r=saturate(1-dot(p,p));
    float l=r*r*r*_CityNight*lerp(.15,.24,saturate(_CityWet));
    fixed4 c=fixed4(i.tint.rgb*l,0);
    UNITY_APPLY_FOG_COLOR(i.fogCoord,c,fixed4(0,0,0,0));
    return c;
   }
   ENDCG
  }
 }
 Fallback Off
}
