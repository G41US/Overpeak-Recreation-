Shader "Peak/VertexColorLit" {
 Properties { _Color ("Tint", Color) = (1,1,1,1) _Metallic ("Metallic", Range(0,1)) = 0 _Glossiness ("Smoothness", Range(0,1)) = 0.25 }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 200
 CGPROGRAM
 #pragma surface surf Standard fullforwardshadows
 #pragma target 3.0
 struct Input { float4 color : COLOR; };
 fixed4 _Color; half _Metallic; half _Glossiness;
 void surf(Input IN, inout SurfaceOutputStandard o) { o.Albedo=IN.color.rgb*_Color.rgb; o.Metallic=_Metallic; o.Smoothness=_Glossiness; o.Alpha=1; }
 ENDCG
 }
 Fallback "Diffuse"
}
