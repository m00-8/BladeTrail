Shader "BladeTrail/SignText" {
 // Text for signboards in the world: tested against depth, unlike the default font shader.
 Properties { _MainTex("Font Texture",2D)="white"{} _Color("Text Color",Color)=(1,1,1,1) }
 SubShader {
  Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
  Lighting Off Cull Off ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "UnityCG.cginc"
   struct vin { float4 vertex:POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct vout { float4 pos:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
   sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Color;
   vout vert(vin i)
   {
    vout o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_OUTPUT(vout,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=UnityObjectToClipPos(i.vertex); o.color=i.color*_Color; o.uv=TRANSFORM_TEX(i.uv,_MainTex); return o;
   }
   fixed4 frag(vout i):SV_Target { fixed4 c=i.color; c.a*=tex2D(_MainTex,i.uv).a; return c; }
   ENDCG
  }
 }
}
