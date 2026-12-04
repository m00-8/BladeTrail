Shader "Blade Trail/Valley/Patina" {
 Properties {
  _MainTex ("Surface", 2D) = "white" {}
  _Relief ("Tangent normal • linear RGB", 2D) = "bump" {}
  _Meters ("Tile size in meters", Float) = 1
  _Bump ("Relief", Range(0,1.8)) = .65
  _Metal ("Metalness", Range(0,1)) = 0
  _Gloss ("Smoothness", Range(0,1)) = .35
  _Glow ("Luminance", Range(0,3)) = 0
  _Cull ("Culling", Float) = 2
  _Ripple ("Water", Float) = 0
 }
 SubShader {
  Tags { "RenderType"="Opaque" "Queue"="Geometry" }
  Cull [_Cull]
  CGPROGRAM
  #pragma target 3.0
  #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
  #pragma shader_feature_local _ NAVE_FIXTURE_PATINA
  sampler2D _MainTex, _Relief;
  half _Meters, _Bump, _Metal, _Gloss, _Glow, _Ripple;
  struct Input { float2 uv_MainTex; fixed4 color : COLOR; };
  void vert(inout appdata_full v) {
   #if defined(NAVE_FIXTURE_PATINA)
    float3 p = mul(unity_ObjectToWorld, v.vertex).xyz;
    // Only the suspended fixture, in front of the rose window.
    float3 margin = float3(2.85,3.5,2.45) - abs(p - float3(0,11.4,112.45));
    float fixture = smoothstep(0,.28,min(margin.x,min(margin.y,margin.z)));
    v.color.rgb *= lerp(1,.59,fixture);
   #endif
  }
  void surf(Input s, inout SurfaceOutputStandard o) {
   float2 u = s.uv_MainTex / _Meters + _Time.y * float2(0.033,0.114) * _Ripple;
   half3 tex = tex2D(_MainTex, u).rgb;
   half3 n = tex2D(_Relief, u).rgb * 2 - 1;
   half3 tint = s.color.rgb;
   #if defined(UNITY_COLORSPACE_GAMMA)
    tex *= 1.375h;
   #else
    tint=GammaToLinearSpace(tint);
    tex *= 2.05h;
   #endif
   half ao = s.color.a;
   o.Normal = normalize(half3(n.xy*_Bump,max(.15h,n.z)));
   o.Albedo = saturate(tint * tex * lerp(ao, 1.0h, .18h));
   o.Occlusion = lerp(.24h,1.0h,ao);
   o.Smoothness = saturate(_Gloss + (tex.g - 1) * .18h);
   o.Metallic = _Metal;
   o.Emission = tint * (_Glow + _Metal*.085h) * ao;
   o.Alpha = 1;
  }
  ENDCG
 }
 FallBack "Diffuse"
}
