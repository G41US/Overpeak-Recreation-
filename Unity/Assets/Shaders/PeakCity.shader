// Every building of New York in one material. Mesh layout: Documentation/NEW_YORK.md.
Shader "Peak/City" {
 Properties {
  _Facade ("Facade colour, a = wall tint", 2DArray) = "" {}
  _Detail ("Normal xy, glass, night light", 2DArray) = "" {}
  _Grime ("Weathering", 2D) = "gray" {}
  _Bump ("Relief", Range(0,2)) = 1
  _RowFlip ("Sheet imported bottom row first", Float) = 0
 }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 300
 CGPROGRAM
 #pragma surface surf StandardSpecular vertex:vert finalcolor:Limit fullforwardshadows noforwardadd exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.5
 #pragma multi_compile_local _ CITY_LOW
 #include "PeakCityCore.cginc"
 #if defined(SHADER_TARGET_SURFACE_ANALYSIS)
  // Unity's surface analyser cannot parse method calls; it only needs to see that the texture is read.
  #undef UNITY_SAMPLE_TEX2DARRAY_GRAD
  #define UNITY_SAMPLE_TEX2DARRAY_GRAD(tex,uvl,dx,dy) UNITY_SAMPLE_TEX2DARRAY(tex,uvl)
 #elif !defined(UNITY_SAMPLE_TEX2DARRAY_GRAD)
  #define UNITY_SAMPLE_TEX2DARRAY_GRAD(tex,uvl,dx,dy) tex.SampleGrad(sampler##tex,uvl,dx,dy)
 #endif
 UNITY_DECLARE_TEX2DARRAY(_Facade);
 UNITY_DECLARE_TEX2DARRAY(_Detail);
 sampler2D _Grime; half _Bump; float _CityNight,_RowFlip,_CityWet,_CitySnow,_CityLookQuality;
 struct Input { float2 wall; float4 dims; float4 tint : COLOR; float3 worldPos; float3 face; };
 void vert(inout appdata_full v, out Input o)
 {
  UNITY_INITIALIZE_OUTPUT(Input,o);
  // The meshes carry no tangents: on a wall the tangent runs to the viewer's right, on a roof along x.
  float3 n=v.normal; float3 t=n.y>0.97?float3(1,0,0):normalize(float3(-n.z,0,n.x)+float3(0.00001,0,0));
  v.tangent=float4(t,-1);
  o.wall=v.texcoord.xy; o.dims=v.texcoord1; o.face=UnityObjectToWorldNormal(n);
 }
 void Limit(Input IN, SurfaceOutputStandardSpecular o, inout fixed4 c) { c.rgb=CityLimit(c.rgb); }
 void surf(Input IN, inout SurfaceOutputStandardSpecular o)
 {
  float style; float3 n=normalize(IN.face);
  CityCell c=CityLocate(IN.wall,IN.dims,IN.tint.a,IN.worldPos,n,style);
  c.uvl.z=lerp(c.uvl.z,(6-floor(c.uvl.z/4))*4+fmod(c.uvl.z,4),_RowFlip); // 4 x 7 sheet
  float4 tex=UNITY_SAMPLE_TEX2DARRAY_GRAD(_Facade,c.uvl,c.dx,c.dy);
 #ifdef CITY_LOW
  // No relief and no second fetch: untinted dark areas are glass.
  float lum=dot(tex.rgb,float3(.3,.6,.1)); float glass=saturate(1-tex.a*4)*saturate(1.5-lum*6)*step(c.kind,1.5);
  float4 det=float4(.5,.5,glass,glass*.6); float2 grime=float2(.5,.5);
 #else
  float4 det=UNITY_SAMPLE_TEX2DARRAY_GRAD(_Detail,c.uvl,c.dx,c.dy);
  float2 grime=tex2D(_Grime,float2(IN.wall.x/19.0+IN.tint.a*7.3,IN.wall.y/23.0+IN.tint.a*3.1)).rg;
 #endif
  CitySurf s=CityShade(c,tex,det,grime,style,IN.wall,IN.dims,IN.tint,_CityNight);
 #ifndef CITY_LOW
  // At pedestrian distance, shallow masonry and aged cladding have fine surface breakup.
  // Glass, signs, distant facades and low quality retain the cheaper original path.
  float close=(1-smoothstep(20,95,length(IN.worldPos-_WorldSpaceCameraPos)))*step(.5,_CityLookQuality);
  if(close>.001 && c.kind<3.5)
  {
    float wallness=1-det.z;
    float2 fine=tex2D(_Grime,float2(IN.wall.x/.53,IN.wall.y/.77)+IN.tint.a*13.7).rg;
    float mineral=(fine.x-.5)*.19;
    float streak=(grime.x-.5)*.17*smoothstep(6,0,IN.wall.y);
    s.albedo*=1+close*wallness*(mineral+streak);
    s.smooth_=saturate(s.smooth_-close*wallness*(fine.y-.4)*.10);
    s.nrm*=1+close*wallness*.12;
  }
 #endif
  float wet=saturate(_CityWet)*lerp(.40,1,saturate(n.y))*(1-det.z);
  // Snow settles on real roofs and upward ledges, never window faces.
  float snow=saturate(_CitySnow*smoothstep(.62,.97,n.y))*smoothstep(.12,.82,grime.x+_CitySnow*.55);
  o.Albedo=lerp(s.albedo*lerp(1,.77,wet),float3(.81,.87,.93),snow); o.Specular=lerp(s.f0,float3(.04,.04,.04),snow); o.Smoothness=lerp(lerp(s.smooth_,max(.60,s.smooth_),wet),.24,snow); o.Occlusion=s.occ; o.Emission=s.emission; o.Alpha=1;
  float2 xy=s.nrm*_Bump*lerp(1,.48,snow);
  o.Normal=normalize(float3(xy,1));
 }
 ENDCG
 }
 Fallback "Diffuse"
}
