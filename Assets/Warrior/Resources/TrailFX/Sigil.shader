Shader "BladeTrail/Sigil" {
 Properties { _Color("Color",Color)=(1,1,1,1) }
 SubShader {
  Tags { "Queue"="Transparent+12" "RenderType"="Transparent" "IgnoreProjector"="True" }
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha
   Cull Off ZWrite Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "UnityCG.cginc"
   struct vin { float4 vertex:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct vout { float4 pos:SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
   fixed4 _Color;
   vout vert(vin i) { vout o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_OUTPUT(vout,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.pos=UnityObjectToClipPos(i.vertex);return o; }
   fixed4 frag(vout i):SV_Target {return _Color;}
   ENDCG
  }
 }
}
