// Locks are cards: u runs across the strands, v from the tips to the roots. Needs tangents.
Shader "Peak/HeroHair" {
 Properties { _Hair ("Hair", Color) = (.13,.088,.066,1) _Strands ("Strands", 2D) = "gray" {} }
 SubShader {
 Tags { "RenderType"="Opaque" "Queue"="AlphaTest" }
 LOD 300
 Cull Off
 AlphaToMask On
 CGPROGRAM
 #pragma surface surf HeroHair vertex:vert addshadow keepalpha exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.0
 #include "HeroLight.cginc"
 sampler2D _Strands; fixed4 _Hair;
 struct Input { float2 uv_Strands; float3 strand; };
 void vert(inout appdata_full v, out Input o)
 {
  UNITY_INITIALIZE_OUTPUT(Input,o);
  o.strand=cross(UnityObjectToWorldNormal(v.normal),UnityObjectToWorldDir(v.tangent.xyz))*v.tangent.w;
 }
 void surf(Input IN, inout HeroOutput o)
 {
  HeroSurf s=HeroHairSurf(_Strands,IN.uv_Strands,_Hair.rgb);
  HeroFill(s,o); o.Way=IN.strand;
  // One pixel wide edge for the multisampled coverage.
  o.Alpha=saturate((s.hair-.5)/max(fwidth(s.hair),.001)+.5); clip(o.Alpha-.02);
 }
 ENDCG
 }
 Fallback "Diffuse"
}
