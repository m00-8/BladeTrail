Shader "BladeTrail/HollowFlame" {
 // The succubus queen's fire: a sheet of flame standing on the ground, drawn on an upright strip. u runs
 // along the strip and v up it; _Size is the strip in metres, so the tongues keep their size whatever its
 // length. The flame is tall where it burns hard and torn into tongues towards its top, white-rose at
 // the foot and blood red above. _Power raises and lowers it. With _Round above 0 the strip is one
 // flame, narrowing to both sides (a brazier's), and not a wall.
 Properties {
  _Color("Color",Color)=(1,.14,.15,1) _Core("Core",Color)=(1,.86,.82,1) _Power("Power",Range(0,1.5))=1
  _Size("Metres along, tall",Vector)=(1,2.5,0,0) _Seed("Seed",Float)=0 _Round("Round",Range(0,4))=0
 }
 SubShader {
  Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
  Pass {
   Blend SrcAlpha One
   Cull Off ZWrite Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "UnityCG.cginc"
   struct vin { float4 vertex:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct vout { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   fixed4 _Color, _Core; float4 _Size; half _Power, _Seed, _Round;
   vout vert(vin i)
   {
    vout o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_OUTPUT(vout,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=UnityObjectToClipPos(i.vertex); o.uv=i.uv;
    return o;
   }
   float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
   float noise(float2 p)
   {
    float2 c=floor(p), f=frac(p); f=f*f*(3-2*f);
    return lerp(lerp(hash(c),hash(c+float2(1,0)),f.x),lerp(hash(c+float2(0,1)),hash(c+float2(1,1)),f.x),f.y);
   }
   fixed4 frag(vout i):SV_Target
   {
    float x=i.uv.x*_Size.x+_Seed*7.3, y=i.uv.y, t=_Time.y;
    float tall=y*_Size.y;
    float n=noise(float2(x*1.6,tall*1.2-t*2.7))*.62+noise(float2(x*4.4+3.1,tall*3-t*4.6))*.38;
    // How high the fire stands here, as a share of the strip.
    float height=_Power*(.42+.7*noise(float2(x*.85,t*.95+_Seed)));
    float body=saturate((height-y)/max(height,.001));
    float a=body*1.55+(n-.5)*1.5*(1-body*.45)-.22;
    // Cut hard: tongues with an edge, not a haze.
    a=smoothstep(.0,.22,a);
    float ends=lerp(smoothstep(0,.06,i.uv.x)*smoothstep(0,.06,1-i.uv.x),pow(saturate(sin(i.uv.x*3.14159265)),max(_Round,.001)),step(.001,_Round));
    a*=ends*smoothstep(0,.03,y+.01);
    float heat=saturate(body*body*1.25+(n-.5)*.55);
    half3 rgb=lerp(_Color.rgb,_Core.rgb,heat*heat)*(1+heat*1.6);
    return fixed4(rgb,saturate(a)*_Color.a);
   }
   ENDCG
  }
 }
}
