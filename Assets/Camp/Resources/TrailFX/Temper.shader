Shader "BladeTrail/Temper" {
 // A piece of work in the smith's tongs. It is lit as the Standard shader lights it, from the same textures
 // and colours, and over that it glows with the heat beaten into it: _Heat 0 is the piece as it was, 1 has it
 // glowing all through in _Burn with brighter veins of _Core running in its grain and its edges lit, and
 // above 1 it goes over to _Core altogether, as it does for the moment a blow lands or a new fitting is set.
 // Nothing flickers: the heat is put in by the hammer and fades by itself.
 Properties {
  _Color("Color",Color)=(1,1,1,1) _MainTex("Albedo",2D)="white"{}
  _BumpMap("Normal",2D)="bump"{} _BumpScale("Normal scale",Float)=1
  _Glossiness("Smoothness",Range(0,1))=.5 _Metallic("Metallic",Range(0,1))=0
  _EmissionColor("Emission",Color)=(0,0,0,1)
  _Heat("Heat",Float)=0 _Burn("Burn",Color)=(1,.45,.12,1) _Core("Core",Color)=(1,.92,.75,1)
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
  #pragma target 3.0
  sampler2D _MainTex, _BumpMap;
  fixed4 _Color; half _BumpScale, _Glossiness, _Metallic; half4 _EmissionColor, _Burn, _Core; float _Heat;
  struct Input { float2 uv_MainTex; float3 local; float3 viewDir; };
  float TemperHash(float3 p) { p=frac(p*.3183099+.1); p*=17.0; return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
  float TemperNoise(float3 x)
  {
   float3 i=floor(x), f=frac(x); f=f*f*(3-2*f);
   return lerp(lerp(lerp(TemperHash(i),TemperHash(i+float3(1,0,0)),f.x),lerp(TemperHash(i+float3(0,1,0)),TemperHash(i+float3(1,1,0)),f.x),f.y),
               lerp(lerp(TemperHash(i+float3(0,0,1)),TemperHash(i+float3(1,0,1)),f.x),lerp(TemperHash(i+float3(0,1,1)),TemperHash(i+float3(1,1,1)),f.x),f.y),f.z);
  }
  void vert(inout appdata_full v, out Input o) { UNITY_INITIALIZE_OUTPUT(Input,o); o.local=v.vertex.xyz; }
  void surf(Input i, inout SurfaceOutputStandard o)
  {
   fixed4 c=tex2D(_MainTex,i.uv_MainTex)*_Color;
   o.Normal=UnpackScaleNormal(tex2D(_BumpMap,i.uv_MainTex),_BumpScale);
   half warm=saturate(_Heat), over=saturate(_Heat-1);
   // The grain the heat runs in, drawn out along the piece.
   float n=TemperNoise(float3(i.local.x*210,i.local.y*38,i.local.z*210))*.65+TemperNoise(float3(i.local.x*520,i.local.y*120,i.local.z*520))*.35;
   half veins=pow(saturate(1-abs(n*2-1)),5);
   half rim=pow(1-saturate(dot(normalize(i.viewDir),o.Normal)),2);
   half3 glow=lerp(_Burn.rgb,_Core.rgb,saturate(warm*warm*.45+veins*.5*warm+over))*(warm*(.5+.75*veins+.6*rim)+over*1.5);
   // What glows loses its own colour.
   o.Albedo=c.rgb*(1-.7*warm);
   o.Smoothness=_Glossiness;
   o.Metallic=_Metallic*(1-.5*warm);
   o.Emission=_EmissionColor.rgb*(1-over)+glow;
   o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
