Shader "BladeTrail/Rogue/Veil"
{
    Properties { _Phase("Formation",Range(0,1))=1 _Regalia("Hood and mantle",Float)=0 _FootY("Feet",Float)=0 }
    SubShader {
        Tags { "Queue"="Transparent+8" "RenderType"="Transparent" }
        Pass {
            ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vary { float4 pos:SV_POSITION; float3 w:TEXCOORD0; half3 n:TEXCOORD1; float2 uv:TEXCOORD2; float3 local:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
            half _Phase, _Regalia; float _FootY;
            Vary vert(Input v) {
                Vary o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Vary,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);o.w=mul(unity_ObjectToWorld,v.vertex).xyz;o.n=UnityObjectToWorldNormal(v.normal);o.uv=v.uv;o.local=v.vertex.xyz;return o;
            }
            fixed4 frag(Vary i):SV_Target {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n=normalize(i.n);half rim=1-saturate(abs(dot(n,normalize(UnityWorldSpaceViewDir(i.w)))));rim*=rim;
                float3 p=i.local*18;half grain=.5+.23*sin(p.y*2.2+p.x)+.17*sin(p.x*3.7+p.z*2.3)+.1*sin(p.y*7.6-p.z);
                half d=grain-_Phase*.58;
                clip(d+.18);
                half seam=1-smoothstep(.0,.09,abs(d+.1));
                return fixed4(half3(.12,.045,.20)+rim*half3(.63,.30,.94)+seam*half3(.47,.14,.66),lerp(.78,.18,_Phase)+rim*.50+seam*.22);
            }
            ENDCG
        }
    }
}