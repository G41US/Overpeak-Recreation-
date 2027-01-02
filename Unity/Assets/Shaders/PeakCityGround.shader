// Streets, pavement, lawns, bark and road paint. Tiled in world metres unless _UseUV.
Shader "Peak/CityGround" {
 Properties {
  _Color ("Tint", Color) = (1,1,1,1)
  _MainTex ("Colour, a = smoothness", 2D) = "gray" {}
  [Normal] _BumpMap ("Normal", 2D) = "bump" {}
  _Grime ("Macro noise", 2D) = "gray" {}
  _Tile ("Tile size m", Float) = 8
  _Bump ("Relief", Range(0,2)) = 1
  _Mix ("Break up the tiling", Range(0,1)) = 1
  _Patches ("Road repairs", Range(0,1)) = 0
  _StreetSurface ("Street finish: 0 none, 1 asphalt, 2 paving", Float) = 0
  _UseUV ("Mesh uv instead of world", Float) = 0
  _Vertex ("Vertex colour", Range(0,1)) = 0
  _Paint ("Worn paint in vertex colour", Range(0,1)) = 0
  _Offset ("Depth offset", Float) = 0
 }
 SubShader {
 Tags { "RenderType"="Opaque" }
 LOD 200
 Offset [_Offset],[_Offset]
 CGPROGRAM
 #pragma surface surf Standard vertex:vert finalcolor:Limit fullforwardshadows exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
 #pragma target 3.5
 #include "PeakCityCore.cginc"
 sampler2D _MainTex,_BumpMap,_Grime; fixed4 _Color; float _Tile,_Mix,_Patches,_UseUV,_Vertex,_Paint,_CityNight,_CityWet,_CitySnow,_StreetSurface,_CityLookQuality; half _Bump;
 struct Input { float2 metres; float4 tint : COLOR; float3 worldPos; float3 face; };
 void vert(inout appdata_full v, out Input o)
 {
  UNITY_INITIALIZE_OUTPUT(Input,o);
  float3 n=v.normal; v.tangent=float4(abs(n.y)>.7?float3(1,0,0):normalize(float3(-n.z,0,n.x)+float3(.00001,0,0)),-1);
  o.metres=v.texcoord.xy; o.face=UnityObjectToWorldNormal(n);
 }
 void Limit(Input IN, SurfaceOutputStandard o, inout fixed4 c) { c.rgb=CityLimit(c.rgb); }
 void surf(Input IN, inout SurfaceOutputStandard o)
 {
  float3 w=IN.worldPos; float2 p=abs(IN.face.y)>.5?w.xz:float2(dot(w.xz,float2(-IN.face.z,IN.face.x)),w.y);
  p=lerp(p,IN.metres,_UseUV); float2 q=p/_Tile;
  float2 macro=(tex2D(_Grime,w.xz/67).gg+tex2D(_Grime,w.xz/311).gg)*.5;
  float4 a=tex2D(_MainTex,q); float3 b=tex2D(_MainTex,float2(q.x*.58+q.y*.44,q.y*.58-q.x*.44)).rgb;
  float3 c=GroundColor(a.rgb,b,macro,p,_Mix,_Patches)*_Color.rgb;
  c*=lerp(1,ToLinear(IN.tint.rgb)*2,_Vertex);
  float wear=saturate((a.g*2.2+macro.x-.62)*1.6);
  c=lerp(c,lerp(ToLinear(IN.tint.rgb)*.62,a.rgb,wear*.55),_Paint);
  // Street finish is a single additional small noise sample, only in close medium/high-quality
  // views. Existing albedo, bump, mipmaps and road patches remain the base at every LOD.
  float roughShift=0;
  float detailFade=(1-smoothstep(35,125,length(w-_WorldSpaceCameraPos)))*step(.5,_CityLookQuality)*smoothstep(.7,.95,IN.face.y);
  if(_StreetSurface>.5 && detailFade>.001)
  {
    float grain=tex2D(_Grime,p/.44).r;
    float fine=grain-.5;
    if(_StreetSurface<1.5)
    {
      // Filled utility trenches and very subtle tar lines break up the dark aggregate at eye level.
      float2 size=float2(9,7), cell=floor(p/size), f=frac(p/size);
      float h=Hash2(cell);
      float2 lo=float2(.08,.15)+h*.25,hi=float2(.5,.45)+.35*frac(h*9);
      float2 inner=min(f-lo,hi-f);
      float signedDistance=min(inner.x*size.x,inner.y*size.y);
      float seam=(1-smoothstep(.018,.07+length(fwidth(p)),abs(signedDistance)))*step(-.085,min(inner.x,inner.y))*step(.70,h);
      c*=1+detailFade*(fine*.16-seam*.24);
      roughShift=detailFade*(fine*.12+seam*.10);
    }
    else
    {
      // Scored concrete panels: physically sized shallow seams and slight slab-to-slab variation.
      float2 panel=p/float2(1.7,1.45), f=frac(panel);
      float2 edge=min(f,1-f)*float2(1.7,1.45);
      float dist=min(edge.x,edge.y);
      float cut=1-smoothstep(.014,.045+length(fwidth(p)),dist);
      float slab=Hash2(floor(panel))-.5;
      c*=1+detailFade*(slab*.09+fine*.12-cut*.23);
      roughShift=detailFade*(fine*.09+cut*.07);
    }
  }
  // Weather film is strongest on smooth asphalt/paving, not grass or raised walls.
  float wet=saturate(_CityWet)*smoothstep(.13,.5,a.a)*smoothstep(.55,.93,IN.face.y);
  float patch=smoothstep(.40,.60,macro.x);
  c*=lerp(1,.63,wet);
  // Accumulation follows upward surfaces, not walls or painted vertical props.
  // Asphalt accumulates less than paving / grass, remaining patchy in traffic lanes.
  float snowLine=smoothstep(.18,.78,macro.x+.40*_CitySnow);
  float snow=saturate(_CitySnow*snowLine*smoothstep(.65,.98,IN.face.y)*lerp(1,.57,step(.5,_StreetSurface)*(1-step(1.5,_StreetSurface)))*lerp(1,.45,_Paint));
  c=lerp(c,float3(.79,.85,.91)*lerp(.86,1.08,macro.y),snow);
  o.Albedo=c; o.Metallic=0; o.Smoothness=saturate(lerp(lerp(a.a-roughShift,lerp(.62,.90,patch),wet),.22,snow)); o.Alpha=1;
  // Lamps beyond the few real lights still leave the street warm at night.
  o.Emission=c*float3(1,.66,.36)*(.15*_CityNight);
  o.Normal=normalize(float3(UnpackNormal(tex2D(_BumpMap,q)).xy*_Bump*lerp(1,.48,max(wet*patch,snow)),1));
 }
 ENDCG
 }
 Fallback "Diffuse"
}
