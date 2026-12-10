Shader "BladeTrail/Rogue/Apparition"
{
    Properties { _MainTex("Pigment atlas",2D)="white" {} _Vapor("Spirit flow",2D)="gray" {} }
    SubShader {
        Tags { "Queue"="Transparent+12" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass {
            ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vary { float4 pos:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            sampler2D _MainTex,_Vapor;
            Vary vert(Input v) {
                Vary o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Vary,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o;
            }
            fixed4 frag(Vary i):SV_Target {
                if(i.uv.x<1.5)return tex2D(_MainTex,i.uv)*i.color;
                float2 p=float2(i.uv.x-2,i.uv.y)*2-1;
                half3 field=tex2D(_Vapor,p*.53+float2(_Time.y*.07,-_Time.y*.10)).rgb;
                half alpha=(1-smoothstep(.16,1.05,dot(p,p)+(field.b-.5)*.30))*(.24+.64*field.r+.12*field.g);
                return half4(i.color.rgb*(.58+.57*field.r),i.color.a*alpha);
            }
            ENDCG
        }
    }
}
