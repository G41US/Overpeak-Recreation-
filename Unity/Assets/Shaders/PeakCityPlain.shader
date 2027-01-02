// Vertex coloured things. Alpha 0..199 = smoothness, 200..255 = a light that shines at night (strong ones are dark glass by day).
Shader "Peak/CityPlain" {
 Properties {
  _Color ("Tint", Color) = (1,1,1,1)
  _Metallic ("Metallic", Range(0,1)) = 0
  _Grime ("Weathering", 2D) = "gray" {}
  _Glow ("Light by day, by night", Vector) = (0.06,2.6,0,0)
 }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 200
 CGPROGRAM
 #pragma surface surf Standard vertex:vert finalcolor:Limit fullforwardshadows noforwardadd exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.5
 #include "PeakCityCore.cginc"
 struct Input { float4 tint : COLOR; float3 worldPos; float4 lens; };
 void vert(inout appdata_full v,out Input o){UNITY_INITIALIZE_OUTPUT(Input,o);o.lens=v.texcoord1;}
 sampler2D _Grime; fixed4 _Color; half _Metallic; float4 _Glow; float _CityNight,_CitySignalTime;
 void Limit(Input IN, SurfaceOutputStandard o, inout fixed4 c) { c.rgb=CityLimit(c.rgb); }
 void surf(Input IN, inout SurfaceOutputStandard o)
 {
  if(IN.lens.w>62.5)
  {
    float phase=frac(_CitySignalTime/44+(IN.lens.x-1)*.5);
    float active=phase<.5?3:((1-phase)*44<3?2:1);
    float on=1-step(.5,abs(IN.lens.y-active));
    float3 lens=ToLinear(IN.tint.rgb);
    o.Albedo=lens*lerp(.075,.8,on);o.Emission=lens*on*lerp(1.5,3.8,_CityNight);
    o.Metallic=0;o.Smoothness=.65;o.Alpha=1;return;
  }
  float a=IN.tint.a*255,light=saturate((a-199.5)/55),lamp=step(199.5,a);
  float3 w=IN.worldPos,c=ToLinear(IN.tint.rgb)*_Color.rgb; float g=tex2D(_Grime,float2(w.x+w.z,w.y)/27).r;
  o.Albedo=c*lerp(.78+.44*g,1-.8*smoothstep(.65,.85,light),lamp); o.Metallic=_Metallic*(1-lamp); o.Smoothness=lerp(a/199,.5,lamp); o.Alpha=1;
  o.Emission=c*(light*lerp(_Glow.x,_Glow.y,_CityNight)+(1-lamp)*.25*_CityNight*exp(-max(w.y,0)*.16)*float3(1,.66,.36));
 }
 ENDCG
 }
 Fallback "Diffuse"
}
