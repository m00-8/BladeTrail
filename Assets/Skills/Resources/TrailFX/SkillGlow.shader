Shader "BladeTrail/SkillGlow" {
 // Additive light for skill effects. The mesh's v coordinate runs across the soft direction:
 // 0 and 1 are the faded edges, .5 is the hot core. With _Vertex at 1 the mesh's own colours tint it,
 // as a trail renderer's do, so a streak of light can run from white-hot at the head to nothing.
 // With _Rim at 1 a sphere shines only towards its outline instead, a shell of light round a blast
 // with a hard bright edge and clear air inside it.
 Properties { _Color("Color",Color)=(1,1,1,1) _Soft("Edge softness",Range(.2,4))=1 _Vertex("Vertex colour",Range(0,1))=0 _Rim("Rim",Range(0,1))=0 }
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
   struct vin { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct vout { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 normal:TEXCOORD1; float3 view:TEXCOORD2; fixed4 tint:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
   fixed4 _Color; half _Soft, _Vertex, _Rim;
   vout vert(vin i)
   {
    vout o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_OUTPUT(vout,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=UnityObjectToClipPos(i.vertex); o.uv=i.uv; o.tint=lerp(fixed4(1,1,1,1),i.color,_Vertex);
    o.normal=UnityObjectToWorldNormal(i.normal); o.view=WorldSpaceViewDir(i.vertex);
    return o;
   }
   fixed4 frag(vout i):SV_Target
   {
    half edge=pow(saturate(sin(saturate(i.uv.y)*3.14159265)),_Soft);
    if(_Rim>0)
    {
     // Meshes without normals never take this path; a sphere's outline is where it faces away.
     float3 n=i.normal; float len=dot(n,n);
     half face=len>1e-8 ? abs(dot(n*rsqrt(len),normalize(i.view))) : 1;
     edge=lerp(edge,pow(saturate(1-face),_Soft*2.5),_Rim);
    }
    fixed4 c=_Color*i.tint;
    half3 rgb=c.rgb*(1+edge*edge*.9)+edge*edge*edge*.35;
    return fixed4(rgb,saturate(c.a*edge));
   }
   ENDCG
  }
 }
}
