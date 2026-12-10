Shader "BladeTrail/Gatekeeper/Livery" {
 Properties { _MainTex("Knight atlas",2D)="white"{} _Glow("Embers",Float)=0 _Shadow("Shade",Float)=0 _Fade("Ash",Range(0,1))=0 }
 SubShader { Tags { "RenderType"="Opaque" } Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #include "UnityCG.cginc"
 sampler2D _MainTex; half _Glow,_Shadow,_Fade;
 struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; fixed4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
 struct Vary { float4 pos:SV_POSITION; half2 uv:TEXCOORD0; half3 light:TEXCOORD1; fixed4 color:COLOR; half rim:TEXCOORD2; half2 spec:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
 Vary vert(Input v){ Vary o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
 o.pos=UnityObjectToClipPos(v.vertex);float3 n=UnityObjectToWorldNormal(v.normal);
 half facing=saturate(dot(n,normalize(float3(-.35,.78,.5))));half back=saturate(dot(n,normalize(float3(.46,.35,-.74))));
 o.light=half3(.43,.41,.48)+half3(.62,.67,.82)*facing+half3(.48,.13,.10)*back;
 half3 eye=normalize(WorldSpaceViewDir(v.vertex));half cold=saturate(dot(n,normalize(eye+normalize(float3(-.45,.68,.60)))));half warm=saturate(dot(n,normalize(eye+normalize(float3(.63,.46,-.55)))));o.spec=half2(pow(cold,26),pow(warm,17));
 o.rim=pow(1-saturate(dot(n,normalize(WorldSpaceViewDir(v.vertex)))),3);o.color=v.color;o.uv=v.uv;return o;}
 fixed4 frag(Vary i):SV_Target{if(_Fade>0){float grain=frac(sin(dot(floor(i.uv*490),float2(12.9898,78.233)))*43758.5453);clip(grain-_Fade+.001);}half3 c=tex2D(_MainTex,i.uv).rgb*i.color.rgb*i.light;
 half metal=saturate(dot(c,half3(.48,.49,.25))*2.3+.12);c+=metal*(half3(.69,.78,.94)*i.spec.x+half3(.95,.44,.17)*i.spec.y);
 half eyes=i.color.a;
 if(eyes>.7 && i.uv.x>.75 && i.uv.y>.5){eyes=tex2D(_MainTex,i.uv-half2(.25,.5)).b;c*=1-.8*eyes*_Glow;}
 c+=i.rim*half3(.18,.15,.18)+_Glow*(eyes*half3(1,.04,.015)+i.rim*half3(.42,.025,.025));
 return half4(lerp(c,half3(.065,.026,.11)+i.rim*half3(.57,.095,.20),_Shadow),1);}
 ENDCG
 }} }

