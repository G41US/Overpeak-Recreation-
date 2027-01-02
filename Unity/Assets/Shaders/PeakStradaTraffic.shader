// Original Strada lite packets with shared vertex finishes, instance paint and one draw per car.
Shader "Peak/StradaTraffic" {
 Properties {
   _BodyPaint ("Body paint", Color) = (0.4,0.4,0.4,1)
   _WheelSpin ("Wheel rotation cos/sin", Vector) = (1,0,0,0)
   _RoadLights ("Moving/braking", Vector) = (0,0,0,0)
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  LOD 180
  CGPROGRAM
  #pragma surface surf Standard vertex:vert noforwardadd fullforwardshadows addshadow exclude_path:deferred exclude_path:prepass nolightmap nodynlightmap nometa
  #pragma target 3.0
  fixed4 _BodyPaint; float4 _WheelSpin,_RoadLights; float _CityNight;
  struct Input { float4 tone:COLOR; float2 finish; };
  void vert(inout appdata_full v,out Input o)
  {
    UNITY_INITIALIZE_OUTPUT(Input,o);o.finish=v.texcoord.xy;
    if(v.texcoord1.w>.5)
    {
      float3 p=v.vertex.xyz-v.texcoord1.xyz;
      float y=p.y*_WheelSpin.x-p.z*_WheelSpin.y,z=p.y*_WheelSpin.y+p.z*_WheelSpin.x;
      v.vertex.xyz=float3(p.x,y,z)+v.texcoord1.xyz;
      float3 n=v.normal;v.normal=float3(n.x,n.y*_WheelSpin.x-n.z*_WheelSpin.y,n.y*_WheelSpin.y+n.z*_WheelSpin.x);
    }
  }
  void surf(Input IN,inout SurfaceOutputStandard o)
  {
    float3 base=IN.tone.rgb*lerp(float3(1,1,1),_BodyPaint.rgb,IN.finish.x);
    float glass=step(.8,IN.tone.a),head=step(.5,IN.finish.y)*step(IN.finish.y,1.5),tail=step(1.5,IN.finish.y);
    o.Albedo=base;o.Smoothness=IN.tone.a;o.Metallic=.18*IN.finish.x+.12*glass;o.Alpha=1;
    o.Emission=head*_RoadLights.x*_CityNight*float3(1.3,1.35,1.5)+tail*(.4*_RoadLights.x*_CityNight+1.4*_RoadLights.y)*float3(1,.025,.012);
  }
  ENDCG
 }
 Fallback "Diffuse"
}
