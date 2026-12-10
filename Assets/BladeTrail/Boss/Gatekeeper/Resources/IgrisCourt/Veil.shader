Shader "BladeTrail/Gatekeeper/Royal veil" {
 Properties{ _MainTex("Flow",2D)="gray"{} _Ink("Ember",Color)=(1,.15,.04,1) _Refuge("Refuge",Vector)=(0,0,0,0) _Motion("Flow, smoke, intensity, seed",Vector)=(0,0,1,0) }
 SubShader { Tags{"Queue"="Transparent+4" "RenderType"="Transparent" "IgnoreProjector"="True"}
 Pass { Cull Off ZWrite Off Blend One OneMinusSrcAlpha
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #include "UnityCG.cginc"
 sampler2D _MainTex;
 UNITY_INSTANCING_BUFFER_START(Veil)
 UNITY_DEFINE_INSTANCED_PROP(float4,_Ink)
 UNITY_DEFINE_INSTANCED_PROP(float4,_Refuge)
 UNITY_DEFINE_INSTANCED_PROP(float4,_Motion)
 UNITY_INSTANCING_BUFFER_END(Veil)
 struct app{float4 vertex:POSITION;float2 uv:TEXCOORD0;fixed4 color:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct vary{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;half4 tint:COLOR;half4 flow:TEXCOORD1;half4 profile:TEXCOORD2;float3 refuge:TEXCOORD3;UNITY_VERTEX_OUTPUT_STEREO};
 vary vert(app v){vary o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 float4 refuge=UNITY_ACCESS_INSTANCED_PROP(Veil,_Refuge);o.refuge=float3(mul(unity_ObjectToWorld,v.vertex).xz-refuge.xy,refuge.z);
 o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.profile=v.color;o.tint=UNITY_ACCESS_INSTANCED_PROP(Veil,_Ink);o.flow=UNITY_ACCESS_INSTANCED_PROP(Veil,_Motion);return o;}
 half4 frag(vary i):SV_Target {
 float2 u=i.uv;half4 f=i.flow;f.x=f.x<0?_Time.y:f.x;if(i.refuge.z>0)clip(dot(i.refuge.xy,i.refuge.xy)-i.refuge.z*i.refuge.z);
 half3 n=tex2D(_MainTex,float2(u.x*.78-f.x*.37+f.w,u.y*.72+f.x*.15)).rgb;
 half3 b=tex2D(_MainTex,float2(u.x*1.63+f.x*.24+f.w,u.y*.44+n.r*.32-f.x*.08)).rgb;
 half heat=saturate(.40+n.r*.54+b.g*.48);half edge=saturate(i.profile.a);
 half core=pow(saturate(i.profile.r),3)*(.72+.28*b.b);half fire=edge*heat;
 half opacity=i.tint.a*edge*lerp(.25,.86,f.y);
 half3 flame=i.tint.rgb*(.54+fire*.92)+core*half3(1,.68,.37)*.92;
 half3 smoke=i.tint.rgb*(.21+.75*n.r)+half3(.11,.065,.15)*b.r;
 half softness=smoothstep(.05,.72,n.r*.65+b.r*.35);
 half3 rgb=lerp(flame,smoke,f.y)*fire*f.z*i.tint.a;
 return half4(rgb*lerp(1,softness,f.y),opacity*lerp(1,softness,f.y));}
 ENDCG
 }} }

