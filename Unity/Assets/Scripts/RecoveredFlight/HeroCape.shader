// Red on both sides. Needs positions, normals and uvs, no tangents.
Shader "Peak/HeroCape" {
 Properties { _Color ("Cloth", Color) = (.43,.026,.038,1) _Weave ("Weave", 2D) = "gray" {} }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 300
 Cull Off
 CGPROGRAM
 #pragma surface surf HeroCape vertex:vert addshadow exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.0
 #include "HeroLight.cginc"
 sampler2D _Weave; fixed4 _Color;
 struct Input { float2 uv_Weave; float3 away; float3 worldNormal; float facing : VFACE; };
 void vert(inout appdata_full v, out Input o)
 {
  UNITY_INITIALIZE_OUTPUT(Input,o);
  o.away=mul(unity_ObjectToWorld,v.vertex).xyz-_WorldSpaceCameraPos; // small numbers keep their slopes exact far from the middle of the map
 #if defined(UNITY_PASS_SHADOWCASTER)
  // The shadow bias pushes along the normal, so on both sides the normal has to face the light, or the cloth shadows itself.
  if(dot(UnityObjectToWorldNormal(v.normal),UnityWorldSpaceLightDir(mul(unity_ObjectToWorld,v.vertex).xyz))<0) v.normal=-v.normal;
 #endif
 }
 void surf(Input IN, inout HeroOutput o)
 {
  HeroSurf s=HeroCapeSurf(_Weave,IN.uv_Weave,_Color.rgb);
  HeroFill(s,o); float3 n=normalize(IN.worldNormal)*(IN.facing>0?1:-1); o.Way=HeroBend(n,IN.away,IN.uv_Weave,s.nrm);
 }
 ENDCG
 }
 Fallback "Diffuse"
}
