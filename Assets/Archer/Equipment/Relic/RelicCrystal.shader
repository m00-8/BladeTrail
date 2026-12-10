Shader "BladeTrail/Relic Crystal" {
 // The lit crystal of the bow of cleansing. Seen straight in it is deep; towards its edges it brightens,
 // as a stone that light is held in does. Fine veins of light lie in it and drift slowly, and now and then
 // a slow swell of light runs out along it from the grip to the tips. Nothing in it flickers. The vertex
 // colour says how brightly a part is lit (r) and how far along the limb it lies (a), which is what the
 // swell runs along.
 Properties {
  _Color("Deep",Color)=(.03,.2,.62,1) _Bright("Bright",Color)=(.3,.82,1,1) _Core("Core",Color)=(.82,1,1,1)
  _Glow("Glow",Range(0,4))=1 _Veins("Veins",Range(0,2))=.55 _Flow("Flow",Float)=.1 _Scale("Vein scale",Float)=95
  _Swell("Swell",Range(0,1))=.6
  _Glossiness("Smoothness",Range(0,1))=.92 _Metallic("Metallic",Range(0,1))=0
  _EmissionColor("Forge emission",Color)=(.08,.45,.65,1)
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
  #pragma target 3.0
  #pragma shader_feature _EMISSION
  fixed4 _Color; half4 _Bright, _Core, _EmissionColor; half _Glow, _Veins, _Flow, _Scale, _Swell, _Glossiness, _Metallic;
  struct Input { float3 worldRefl; float3 worldNormal; float3 viewDir; fixed4 color:COLOR; float3 local; };
  float RelicHash(float3 p) { p=frac(p*.3183099+.1); p*=17.0; return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
  float RelicNoise(float3 x)
  {
   float3 i=floor(x), f=frac(x); f=f*f*(3-2*f);
   return lerp(lerp(lerp(RelicHash(i),RelicHash(i+float3(1,0,0)),f.x),lerp(RelicHash(i+float3(0,1,0)),RelicHash(i+float3(1,1,0)),f.x),f.y),
               lerp(lerp(RelicHash(i+float3(0,0,1)),RelicHash(i+float3(1,0,1)),f.x),lerp(RelicHash(i+float3(0,1,1)),RelicHash(i+float3(1,1,1)),f.x),f.y),f.z);
  }
  void vert(inout appdata_full v, out Input o) { UNITY_INITIALIZE_OUTPUT(Input,o); o.local=v.vertex.xyz; }
  void surf(Input i, inout SurfaceOutputStandard o)
  {
   half ndv=saturate(dot(normalize(i.viewDir),normalize(i.worldNormal)));
   half edge=pow(1-ndv,2);
   float t=_Time.y*_Flow;
   float n=RelicNoise(i.local*_Scale+float3(0,-t*3,t))*.6+RelicNoise(i.local*_Scale*2.3+float3(t,0,-t*2))*.4;
   half veins=pow(saturate(1-abs(n*2-1)),4);
   half swell=pow(.5+.5*sin((i.color.a*2.2-_Time.y*.22)*6.2832),4);
   half3 c=lerp(_Bright.rgb,_Color.rgb,ndv*ndv*.88);
   c+=_Core.rgb*(pow(edge,2.5)*.65+veins*_Veins*(.4+.6*swell)+swell*_Swell*.22);
   float3 r=normalize(mul((float3x3)UNITY_MATRIX_V,normalize(i.worldRefl)));
   half glint=pow(saturate(dot(r,normalize(float3(-.5,.62,.6)))),48)*1.6+exp(-pow((r.x-.72)*7,2))*smoothstep(-.2,.5,r.y)*.22;
   o.Albedo=_Color.rgb*.3;
   o.Metallic=_Metallic;
   o.Smoothness=_Glossiness;
   o.Emission=c*(_Glow*i.color.r)+glint;
   o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
