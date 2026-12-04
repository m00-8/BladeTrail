Shader "Blade Trail/Valley/Path and paving" {
 Properties {
  _MainTex ("Meadow", 2D) = "white" {}
  _PathTex ("Path", 2D) = "white" {}
  _Paving ("Paving", 2D) = "white" {}
  _Splat ("R track G paving B contact", 2D) = "black" {}
  _FieldN ("Meadow relief", 2D) = "bump" {}
  _PathN ("Path relief", 2D) = "bump" {}
  _PavingN ("Paving relief", 2D) = "bump" {}
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma target 3.0
  #pragma surface surf Standard fullforwardshadows addshadow
  sampler2D _MainTex, _PathTex, _Paving, _Splat, _FieldN, _PathN, _PavingN;
  struct Input { float3 worldPos; };
  void surf(Input s, inout SurfaceOutputStandard o) {
   float2 p = s.worldPos.xz;
   half3 w = tex2D(_Splat, saturate((p + float2(40,14)) / float2(80,136))).rgb;
   float2 f = p / 3.6;
   float2 t = p / 3.8;
   float2 b = p / 3.2;
   half3 grass = tex2D(_MainTex,f).rgb;
   half3 path = tex2D(_PathTex,t).rgb;
   half3 stone = tex2D(_Paving,b).rgb;
   half meadowTint = .94h + .09h*sin(.67*p.x + .39*p.y)*sin(.28*p.y - .18*p.x);
   half3 ground = lerp(lerp(grass*meadowTint,path,w.r),stone,w.g);
   half3 n = lerp(lerp(tex2D(_FieldN,f).rgb,tex2D(_PathN,t).rgb,w.r),tex2D(_PavingN,b).rgb,w.g)*2-1;
   o.Normal = normalize(half3(n.xy*.78h,max(.12h,n.z)));
   o.Albedo = ground * (.26h+.74h*w.b);
   o.Occlusion = .2h+.8h*w.b;
   o.Smoothness = lerp(.115h,.355h,w.g);
   o.Metallic=0;
   o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Diffuse"
}
