Shader "BladeTrail/Imbue" {
 // A real arrow taken over by a skill's power. Along the arrow's own z (nock 0, point .752) everything up to
 // _Front has gone over. The power comes in from the nock end, the archer's hand, and fills the arrow up to
 // its point: veins of light run up the wood and steel ahead of it, the real arrow comes apart into light at
 // a broken, glowing edge, and in its place stands the arrow's shape in light. That is a body of the skill's
 // colour painted over whatever is behind it, so it keeps its colour against grass, a pale cliff or the sky,
 // and a white core added through it, with pulses of light running up it to the head. The head, filled
 // last, is the whitest. Nothing burns and nothing flickers: it fills, as a charge does. Ahead of the edge
 // the arrow is still the plain one, lit as the Standard shader lights it from the same textures and
 // colours (one material per part of the arrow). Filled all through (_Front past the point) nothing of the
 // real arrow is left; with _Heat at 0 as well, nothing is drawn at all. _Rear dims the light towards the
 // nock: the end held under the eyes.
 Properties {
  _Color("Color",Color)=(1,1,1,1) _MainTex("Albedo",2D)="white"{}
  _BumpMap("Normal",2D)="bump"{} _BumpScale("Normal scale",Float)=1
  _Glossiness("Smoothness",Range(0,1))=.5 _Metallic("Metallic",Range(0,1))=0
  _Front("Front",Float)=-1 _Heat("Heat",Float)=0 _Flow("Flow",Float)=1 _Rear("Rear",Float)=1
  _Burn("Burn",Color)=(1,.55,.2,1) _Core("Core",Color)=(1,.92,.75,1)
 }
 CGINCLUDE
 #include "UnityCG.cginc"
 float _Front, _Heat, _Flow, _Rear;
 half4 _Burn, _Core;
 float ImbueHash(float3 p) { p=frac(p*.3183099+.1); p*=17.0; return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
 float ImbueNoise(float3 x)
 {
  float3 i=floor(x), f=frac(x); f=f*f*(3-2*f);
  return lerp(lerp(lerp(ImbueHash(i),ImbueHash(i+float3(1,0,0)),f.x),lerp(ImbueHash(i+float3(0,1,0)),ImbueHash(i+float3(1,1,0)),f.x),f.y),
              lerp(lerp(ImbueHash(i+float3(0,0,1)),ImbueHash(i+float3(1,0,1)),f.x),lerp(ImbueHash(i+float3(0,1,1)),ImbueHash(i+float3(1,1,1)),f.x),f.y),f.z);
 }
 // How far a point of the arrow is behind the edge of the change: below 0 still the real arrow, above it
 // gone over. The edge is broken up into flakes, the power reaching on ahead here and there.
 float ImbuePast(float3 local)
 {
  float n=ImbueNoise(float3(local.z*60,local.x*240,local.y*240))*.65+ImbueNoise(float3(local.z*170,local.x*600,local.y*600))*.35;
  return _Front-local.z+(n-.5)*.07;
 }
 // Veins of light running on up the real arrow ahead of the edge: thin ridges of noise, stretched along it.
 half ImbueVeins(float3 local)
 {
  float n=ImbueNoise(float3(local.z*26,local.x*190,local.y*190));
  return pow(saturate(1-abs(n*2-1)),10);
 }

 // The light that stands in the arrow's place: the arrow's own shape puffed out a little by `puff` (in the
 // arrow's own units), steady.
 struct fin { float4 vertex:POSITION; float3 normal:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
 struct fout { float4 pos:SV_POSITION; float3 local:TEXCOORD0; half face:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
 fout FireVert(fin v, float puff)
 {
  fout o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(fout,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
  o.local=v.vertex.xyz;
  float4 at=v.vertex; at.xyz+=v.normal*puff;
  o.pos=UnityObjectToClipPos(at);
  float3 n=UnityObjectToWorldNormal(v.normal), view=normalize(WorldSpaceViewDir(at));
  o.face=abs(dot(normalize(n),view));
  return o;
 }
 // How much light stands at this point: only where the arrow has gone over, thinning off the nock end and
 // dimmed towards it by _Rear. `pulse` is the light running up it to the head, `head` the head itself.
 half FireAt(float3 local, out half head, out half pulse, out float past)
 {
  float z=local.z, t=_Time.y*_Flow;
  past=ImbuePast(local);
  half taken=smoothstep(-.004,.03,past);
  head=smoothstep(.66,.73,z);
  half tail=smoothstep(-.004,.07,z), rear=lerp(_Rear,1,smoothstep(.05,.45,z));
  pulse=pow(.5+.5*sin(z*38-t*9),6)+.5*pow(.5+.5*sin(z*71-t*15+1.7),10);
  return taken*tail*rear;
 }
 ENDCG
 SubShader {
  Tags { "Queue"="Transparent-50" "RenderType"="Opaque" }
  // What is left of the real arrow, veined with light ahead of the edge it comes apart at.
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
  #pragma target 3.0
  sampler2D _MainTex, _BumpMap;
  fixed4 _Color; half _BumpScale, _Glossiness, _Metallic;
  struct Input { float2 uv_MainTex; float3 local; };
  void vert(inout appdata_full v, out Input o) { UNITY_INITIALIZE_OUTPUT(Input,o); o.local=v.vertex.xyz; }
  void surf(Input i, inout SurfaceOutputStandard o)
  {
   fixed4 c=tex2D(_MainTex,i.uv_MainTex)*_Color;
   float past=ImbuePast(i.local);
   // Gone over: nothing of the real arrow is there any more.
   clip(-past);
   // The edge it comes apart at, white, and veins of light reaching on up it.
   half edge=exp(past*260), ahead=exp(past*9);
   half veins=ImbueVeins(i.local)*ahead;
   o.Albedo=c.rgb;
   o.Normal=UnpackScaleNormal(tex2D(_BumpMap,i.uv_MainTex),_BumpScale);
   o.Smoothness=_Glossiness;
   o.Metallic=_Metallic;
   o.Emission=(_Core.rgb*edge*2.6+lerp(_Burn.rgb,_Core.rgb,.4)*veins*2.2)*max(_Heat,0);
   o.Alpha=1;
  }
  ENDCG
  // The body of the light, painted over what is behind it.
  Pass {
   Name "FLAME"
   Tags { "LightMode"="Always" }
   Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   fout vert(fin v) { return FireVert(v,.0055); }
   fixed4 frag(fout i):SV_Target
   {
    half head, pulse; float past;
    half fire=FireAt(i.local,head,pulse,past)*pow(saturate(i.face),1.2);
    half a=saturate(fire*(.62+.3*pulse)*saturate(_Heat*1.2))*.88;
    fixed3 c=lerp(_Burn.rgb,_Core.rgb,saturate(head*.7+pulse*.3));
    return fixed4(c,a);
   }
   ENDCG
  }
  // Its white core, added, the pulses running up it, and the seam of light where the change has reached.
  Pass {
   Name "CORE"
   Tags { "LightMode"="Always" }
   Blend One One ZWrite Off Cull Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   fout vert(fin v) { return FireVert(v,.002); }
   fixed4 frag(fout i):SV_Target
   {
    half head, pulse; float past;
    half fire=FireAt(i.local,head,pulse,past), core=fire*pow(saturate(i.face),2.5);
    half seam=exp(-past*past/.0005)*smoothstep(-.004,.07,i.local.z)*step(past,.06);
    half3 c=(_Burn.rgb*(.45+.9*pulse)*(1-head)+_Core.rgb*head*2.2)*core+_Core.rgb*seam*1.6;
    return fixed4(c*max(_Heat,0),1);
   }
   ENDCG
  }
 }
 FallBack "Diffuse"
}
