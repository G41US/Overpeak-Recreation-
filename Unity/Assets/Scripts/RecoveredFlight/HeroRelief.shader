// Draws the suit's relief map once at load, from the painting itself.
Shader "Hidden/PeakHeroRelief" {
 Properties { _MainTex ("Suit", 2D) = "gray" {} }
 SubShader {
 Cull Off ZWrite Off ZTest Always
 Pass {
 CGPROGRAM
 #pragma vertex vert_img
 #pragma fragment frag
 #pragma target 3.0
 #include "UnityCG.cginc"
 #include "HeroCore.cginc"
 sampler2D _MainTex; float4 _MainTex_TexelSize;
 float4 frag(v2f_img i) : SV_Target { return HeroSuitMap(_MainTex,i.uv,_MainTex_TexelSize.xy); }
 ENDCG
 }
 }
}
