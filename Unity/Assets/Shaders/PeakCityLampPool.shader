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
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "UnityCG.cginc"
   float _CityNight,_CityWet;
   // Local tile coordinates, six slots copied per tile. z=1 is a broken lamp.
   float4 _BrokenLampCenters[6];
   struct a { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 lamp:TEXCOORD1; fixed4 color:COLOR; };
   struct v { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed4 tint:COLOR; UNITY_FOG_COORDS(1) };
   v vert(a i)
   {
    v o;o.pos=UnityObjectToClipPos(i.vertex);o.uv=i.uv;
    // CityUpload's TexCoord1 is float16x4: integer x,z then sub-metre x,z.
    // Suppression happens per vertex, not for every blended pixel.
    float2 center=i.lamp.xy+i.lamp.zw;
    float hidden=0;
    [unroll] for(int k=0;k<6;k++)
    {
      float2 d=center-_BrokenLampCenters[k].xy;
      hidden=max(hidden,step(.5,_BrokenLampCenters[k].z)*(1-step(.04,dot(d,d))));
    }
    o.tint=i.color*(1-hidden);UNITY_TRANSFER_FOG(o,o.pos);return o;
   }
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
