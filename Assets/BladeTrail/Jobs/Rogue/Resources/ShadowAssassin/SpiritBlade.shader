Shader "BladeTrail/Rogue/SpiritBlade"
{
    Properties
    {
        _EmissionMap ("Nightthorn runes",2D)="black" {}
        _Pulse ("Strike",Range(0,1))=0
        _Phase ("Cohesion",Range(0,1))=1
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Back ZWrite Off Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            sampler2D _EmissionMap;half _Phase,_Pulse;
            struct In { float4 pos:POSITION;half3 n:NORMAL;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out { float4 pos:SV_POSITION;float2 uv:TEXCOORD0;half rim:TEXCOORD1;half height:TEXCOORD2;UNITY_FOG_COORDS(3) UNITY_VERTEX_OUTPUT_STEREO };
            Out vert(In v){
                Out o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(Out,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.pos);float3 w=mul(unity_ObjectToWorld,v.pos).xyz;
                o.rim=1-saturate(abs(dot(UnityObjectToWorldNormal(v.n),normalize(UnityWorldSpaceViewDir(w)))));
                o.uv=v.uv;o.height=v.pos.y;UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            half4 frag(Out i):SV_Target{
                half3 rune=tex2D(_EmissionMap,i.uv).rgb;
                half edge=i.rim*i.rim;
                half glint=smoothstep(.15,.88,_Pulse)*(.30+.65*edge);
                half3 col=lerp(half3(.044,.021,.10),half3(.24,.105,.42),edge);
                col+=rune*half3(.62,.40,.89)*(.40+2.1*_Pulse)+glint*half3(.79,.55,1);
                half alpha=(.67+.25*_Pulse+.07*edge)*smoothstep(.23,.82,_Phase-i.height*.24);
                UNITY_APPLY_FOG(i.fogCoord,col);return half4(col*alpha,alpha);
            }
            ENDCG
        }
    }
}
