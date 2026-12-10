Shader "BladeTrail/Gatekeeper/Sigil" {
 Properties { _Refuge("Refuge",Vector)=(0,0,0,0)  _Color("Ink",Color)=(1,.1,.1,1) }
 SubShader { Tags {"Queue"="Geometry+10" "RenderType"="Opaque"} Pass { Cull Off ZWrite Off Offset -1,-1
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #include "UnityCG.cginc"
 struct Input {float4 vertex:POSITION;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct Vary {float4 pos:SV_POSITION;float2 floor:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
 float4 _Color,_Refuge;
 Vary vert(Input v){Vary o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.pos=UnityObjectToClipPos(v.vertex);o.floor=mul(unity_ObjectToWorld,v.vertex).xz;return o;}
 fixed4 frag(Vary i):SV_Target{if(_Refuge.z>0){float2 delta=i.floor-_Refuge.xy;clip(dot(delta,delta)-_Refuge.z*_Refuge.z);}return _Color;}
 ENDCG
 }} }

