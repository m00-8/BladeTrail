Shader "BladeTrail/SkillGlow" {
 // Additive light for skill effects. The mesh's v coordinate runs across the soft direction:
 // 0 and 1 are the faded edges, .5 is the hot core.
 Properties { _Color("Color",Color)=(1,1,1,1) _Soft("Edge softness",Range(.2,4))=1 }
 SubShader {
  Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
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
   fixed4 _Color; half _Soft;
   vout vert(vin i)
   {
    vout o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_OUTPUT(vout,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=UnityObjectToClipPos(i.vertex); o.uv=i.uv; return o;
   }
   fixed4 frag(vout i):SV_Target
   {
    half edge=pow(saturate(sin(saturate(i.uv.y)*3.14159265)),_Soft);
    half3 rgb=_Color.rgb*(1+edge*edge*.9)+edge*edge*edge*.35;
    return fixed4(rgb,saturate(_Color.a*edge));
   }
   ENDCG
  }
 }
}
