Shader "OverPeakPreview/TwoSidedCape" {
 Properties { _Color("Dark exterior",Color)=(.008,.009,.012,1) _LiningColor("Crimson lining",Color)=(.35,.016,.025,1) }
 SubShader { Tags { "RenderType"="Opaque" } Cull Off
 CGPROGRAM
 #pragma surface surf Standard fullforwardshadows
 #pragma target 3.0
 fixed4 _Color; fixed4 _LiningColor;
 struct Input { float facing : VFACE; };
 void surf(Input IN,inout SurfaceOutputStandard o) { o.Albedo=IN.facing>0?_LiningColor.rgb:_Color.rgb; o.Metallic=0; o.Smoothness=.24; o.Alpha=1; }
 ENDCG
 }
 FallBack "Diffuse"
}
