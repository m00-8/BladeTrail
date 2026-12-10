Shader "BladeTrail/Rogue/Afterimage"
{
    Properties { _Birth("Released",Float)=0 _Drift("Momentum",Vector)=(0,0,0,0) _Vapor("Vapor",2D)="gray" {} }
    SubShader
    {
        Tags { "Queue"="Transparent-32" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Back ZWrite Off Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float _Birth;float4 _Drift;sampler2D _Vapor;
            struct In {float4 p:POSITION;half3 n:NORMAL;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct Out {float4 pos:SV_POSITION;float3 field:TEXCOORD0;half2 coverage:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
            Out vert(In v){
                Out o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(Out,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                half t=saturate((_Time.y-_Birth)*3.125);
                float3 w=mul(unity_ObjectToWorld,v.p).xyz;
                w+=_Drift.xyz*(t*(2-t))+float3(.018*sin(v.p.y*6+t*3),.11,0)*t;
                w+=UnityObjectToWorldNormal(v.n)*(.022+.058*t);
                o.coverage=half2(saturate(dot(UnityObjectToWorldNormal(v.n),normalize(UnityWorldSpaceViewDir(w)))),t);
                o.pos=UnityWorldToClipPos(w);o.field=v.p.xyz;return o;
            }
            half4 frag(Out i):SV_Target{
                half t=i.coverage.y;
                float2 uv=float2(.83*i.field.x+.61*i.field.z,.87*i.field.y-.13*t);
                half3 smoke=tex2D(_Vapor,uv).rgb;
                half shell=smoothstep(.01,.68,i.coverage.x);
                half alpha=(1-t)*(1-t)*shell*(.24+.22*smoke.r)*smoothstep(-.1,.48,i.field.y+.16*smoke.b);
                half3 color=lerp(half3(.050,.027,.096),half3(.25,.12,.34),smoke.r*.6+smoke.g*.32);
                return half4(color*alpha,alpha);
            }
            ENDCG
        }
    }
}
