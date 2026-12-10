Shader "BladeTrail/Relic Gold" {
 // Worked gold, for the bow of cleansing. It is lit as the Standard shader lights polished metal, and over
 // that it shows a goldsmith's bench reflected in it: a bright lamp above and to one side, a long light
 // beside it, a warm wall and a dark floor, with a cool light from below at the rim. The bench is fixed to
 // the eye, so the gold is alive from wherever it is looked at, in the camp's sun and in the hollow's dark
 // alike; by night it is only dimmer. The vertex colour is the shade in a hollow of the work (rgb) and how
 // highly that part is polished (a).
 Properties {
  _Color("Gold",Color)=(1,.8,.36,1)
  _Glossiness("Smoothness",Range(0,1))=.8 _Metallic("Metallic",Range(0,1))=1
  _Studio("Bench light",Range(0,2))=.8
  _Cool("Cool rim",Color)=(.35,.6,.9,1)
  _EmissionColor("Emission",Color)=(0,0,0,1)
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows addshadow
  #pragma target 3.0
  fixed4 _Color; half _Glossiness, _Metallic, _Studio; half4 _Cool, _EmissionColor;
  struct Input { float3 worldRefl; float3 worldNormal; float3 viewDir; fixed4 color:COLOR; };
  half3 Bench(float3 r)
  {
   half up=r.y;
   half3 c=lerp(half3(.24,.14,.05),half3(.8,.7,.55),smoothstep(-.45,.22,up));
   c=lerp(c,half3(1.05,1,.92),smoothstep(.2,.9,up));
   c*=1-.25*exp(-pow((up+.1)*7,2));
   c+=pow(saturate(dot(r,normalize(float3(-.5,.62,.6)))),30)*half3(3.4,3.2,2.9);
   c+=exp(-pow((r.x-.72)*5.5,2))*smoothstep(-.3,.5,up)*half3(.9,.85,.75);
   c+=pow(saturate(dot(r,normalize(float3(.55,-.4,.45)))),9)*_Cool.rgb*.7;
   return c;
  }
  void surf(Input i, inout SurfaceOutputStandard o)
  {
   float3 r=normalize(mul((float3x3)UNITY_MATRIX_V,normalize(i.worldRefl)));
   half3 gold=_Color.rgb*i.color.rgb;
   half edge=pow(1-saturate(dot(normalize(i.viewDir),normalize(i.worldNormal))),5);
   half day=saturate(dot(ShadeSH9(half4(0,1,0,1)),half3(.3,.5,.2))*1.7);
   o.Albedo=gold;
   o.Metallic=_Metallic;
   o.Smoothness=_Glossiness*i.color.a;
   o.Emission=Bench(r)*lerp(gold,half3(1,1,1),edge*.6)*(_Studio*lerp(.45,1,day)*lerp(.35,1,i.color.a))+_EmissionColor.rgb;
   o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
