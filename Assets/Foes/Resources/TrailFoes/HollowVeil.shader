Shader "BladeTrail/HollowVeil" {
 // A veil over the whole sky, seen from inside it: wine-dark at the horizon, dusk above. HollowMood
 // carries it round the viewer and draws it in as the player walks into the charmed hollow. It is drawn
 // after the sky and behind everything nearer than itself.
 Properties { _Low("Horizon",Color)=(.15,.06,.12,1) _High("Overhead",Color)=(.09,.06,.17,1) _Amount("Amount",Range(0,1))=0 }
 SubShader {
  Tags { "Queue"="Transparent-200" "RenderType"="Transparent" "IgnoreProjector"="True" }
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha
   Cull Off ZWrite Off ZTest LEqual
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "UnityCG.cginc"
   struct vin { float4 vertex:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct vout { float4 pos:SV_POSITION; half rise:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   fixed4 _Low, _High; half _Amount;
   vout vert(vin i)
   {
    vout o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_OUTPUT(vout,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=UnityObjectToClipPos(i.vertex); o.rise=i.vertex.y;
    return o;
   }
   fixed4 frag(vout i):SV_Target
   {
    half up=saturate(i.rise*1.6);
    fixed3 c=lerp(_Low.rgb,_High.rgb,up);
    return fixed4(c,_Amount*lerp(.94,.62,up));
   }
   ENDCG
  }
 }
}
