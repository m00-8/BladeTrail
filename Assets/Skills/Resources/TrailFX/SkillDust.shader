Shader "BladeTrail/SkillDust" {
 // Haze for the archer's skills: earth kicked up, the air behind a shaft, the shadow of a rain about to
 // land. It is blended, not added, so it can darken as well as lighten and reads as matter, not light.
 // Strips fade across v as SkillGlow does. With _Puff at 1 a sphere fades towards its outline instead,
 // and with _Vertex at 1 the mesh's own colours tint it, as a trail renderer's do. Puffs cull their back
 // faces, or the far side of the sphere shows through the near one as a ring. A puff is lit from above and
 // shaded below like a real cloud of dirt, so it still reads against a pale cliff or a bright sky.
 // With _Lit at 1 a solid lump (a rock) is shaded the same way, face by face, without fading.
 Properties { _Color("Color",Color)=(1,1,1,1) _Soft("Edge softness",Range(.2,4))=1 _Puff("Puff",Range(0,1))=0 _Vertex("Vertex colour",Range(0,1))=0 _Lit("Lit",Range(0,1))=0 [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull",Float)=0 }
 SubShader {
  Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
  Pass {
   Blend SrcAlpha OneMinusSrcAlpha
   Cull [_Cull] ZWrite Off
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile_fog
   #include "UnityCG.cginc"
   struct vin { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
   struct vout { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half face:TEXCOORD1; half shade:TEXCOORD3; fixed4 tint:COLOR; UNITY_FOG_COORDS(2) UNITY_VERTEX_OUTPUT_STEREO };
   fixed4 _Color; half _Soft, _Puff, _Vertex, _Lit;
   vout vert(vin i)
   {
    vout o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_OUTPUT(vout,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=UnityObjectToClipPos(i.vertex); o.uv=i.uv;
    // Meshes without normals (the strips) come in with a zero normal; they never use the facing.
    float3 n=mul(i.normal,(float3x3)unity_WorldToObject), v=WorldSpaceViewDir(i.vertex);
    bool lit=dot(n,n)>1e-8; float3 nn=lit ? normalize(n) : float3(0,1,0);
    o.face=lit ? abs(dot(nn,normalize(v))) : 1;
    o.shade=lerp(1,lerp(.55,1.08,saturate(nn.y*.5+.5)),saturate(_Puff+_Lit));
    o.tint=lerp(fixed4(1,1,1,1),i.color,_Vertex);
    UNITY_TRANSFER_FOG(o,o.pos);
    return o;
   }
   fixed4 frag(vout i):SV_Target
   {
    half strip=pow(saturate(sin(saturate(i.uv.y)*3.14159265)),_Soft);
    half puff=pow(saturate(i.face),_Soft*1.6);
    fixed4 c=_Color*i.tint; c.rgb*=i.shade;
    c.a=saturate(c.a*lerp(strip,puff,_Puff));
    UNITY_APPLY_FOG(i.fogCoord,c);
    return c;
   }
   ENDCG
  }
 }
}
