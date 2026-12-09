Shader "BladeTrail/HollowSign" {
 // A mark of light on the ground where the succubus queen's magic is about to land. It is cut fine: a
 // hard frame, a hairline inside it, a row of teeth between the two, and a floor of slanting threads
 // that fills from its near end to its far one as the blow comes, with a bright line at the front of
 // the filling. u runs across the mark and v along it; with _Polar, u runs round a circle or a fan and v
 // out from its middle. _Size is how large it is in metres (across at its far end, and along), so every
 // line keeps its width whatever the mark's shape.
 Properties {
  _Color("Color",Color)=(1,.14,.15,1) _Fill("Fill",Range(0,1))=0 _Size("Metres across, along",Vector)=(4,10,0,0)
  _Polar("Polar",Range(0,1))=0 _Sides("Side lines",Range(0,1))=1 _Power("Power",Range(0,6))=1
 }
 SubShader {
  Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
  Pass {
   Blend SrcAlpha One
   Cull Off ZWrite Off Offset -1,-1
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma target 3.0
   #include "UnityCG.cginc"
   struct vin { float4 vertex:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct vout { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   fixed4 _Color; float4 _Size; half _Fill, _Polar, _Sides, _Power;
   vout vert(vin i)
   {
    vout o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_OUTPUT(vout,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=UnityObjectToClipPos(i.vertex); o.uv=i.uv;
    return o;
   }
   // 1 on a line `wide` across at distance d from where it runs, with its edge kept one pixel soft.
   float stroke(float d, float wide)
   {
    float soft=fwidth(d)*1.2+.003;
    return 1-smoothstep(wide*.5,wide*.5+soft,abs(d));
   }
   fixed4 frag(vout i):SV_Target
   {
    float u=i.uv.x, v=i.uv.y;
    float across=lerp(_Size.x,_Size.x*max(v,.02),_Polar);
    float toFar=(1-v)*_Size.y, toNear=v*_Size.y, side=min(u,1-u)*across;
    float edge=toFar;
    // Along which edge the teeth are counted: the far one, or a side.
    float run=u*across;
    if(_Sides>.5 && side<edge){ edge=side; run=v*_Size.y; }
    if(_Polar<.5 && toNear<edge){ edge=toNear; run=u*across; }
    float frame=stroke(edge-.045,.09);
    float hair=stroke(edge-.3,.028);
    // Teeth standing in from the frame, a third of a metre apart.
    float tooth=abs(frac(run*3)-.5)*2;
    float teeth=saturate((1-tooth-(edge-.1)/.15)*8)*step(.1,edge)*step(edge,.25);
    float inside=step(.3,edge);
    // The floor: threads on the slant, drifting, far brighter where it has filled.
    float slant=(u*across+v*_Size.y)*2.2-_Time.y*.7;
    float thread=smoothstep(.8,.96,abs(frac(slant)-.5)*2);
    float filled=step(v,_Fill);
    float ground=inside*(.035+thread*.07+filled*(.16+thread*.42));
    float front=(_Fill>.001 && _Fill<.999) ? stroke((v-_Fill)*_Size.y,.11)*inside : 0;
    // A pulse over the whole of it once it is full.
    float full=step(.999,_Fill)*(.5+.5*sin(_Time.y*26));
    float light=frame*2.4+hair*1.1+teeth*1.3+ground+front*1.8+full*inside*.22;
    half3 rgb=_Color.rgb*light*_Power+frame*frame*.45*_Power;
    return fixed4(rgb,saturate(light)*_Color.a);
   }
   ENDCG
  }
 }
}
