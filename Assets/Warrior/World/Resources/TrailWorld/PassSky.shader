Shader "BladeTrail/PassSky"
{
    Properties { _MainTex ("Cloud density", 2D) = "gray" {} }
    SubShader
    {
        Tags {"Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"}
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct app
            {
                float4 vertex:POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct screen
            {
                float4 pos:SV_POSITION;
                float3 look:TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            screen vert(app i)
            {
                screen o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(screen, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.look=i.vertex.xyz;
                return o;
            }
            half4 frag(screen v): SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
                float3 dir=normalize(v.look);
                half e=saturate(dir.y);
                float2 uv=dir.xz/(max(.045,e)+.065);
                float2 p=uv*float2(.095,.14)+_Time.y*float2(.00075,.00013);
                half density=tex2D(_MainTex,p).r;
                half detail=tex2D(_MainTex,p*2.59+.2).r;
                #ifndef UNITY_COLORSPACE_GAMMA
                    density=sqrt(density); detail=sqrt(detail);
                #endif
                half3 sky=lerp(half3(.805,.838,.817),half3(.173,.388,.602),sqrt(e));
                half cover=smoothstep(.37,.68,density*.73+detail*.27)*smoothstep(.018,.21,e);
                half3 cloud=lerp(half3(.975,.926,.841),half3(.631,.732,.821),saturate((density-.58)*2.7));
                half sun=saturate(dot(dir,normalize(float3(.53,.61,-.49))));
                sky=lerp(sky,cloud,cover*.92);
                sky+=half3(.24,.145,.061)*pow(sun,10);
                sky+=half3(.21,.157,.096)*pow(sun,86);
                sky=lerp(sky,half3(1,.977,.807),smoothstep(.9991,.99976,sun));
                #ifndef UNITY_COLORSPACE_GAMMA
                    sky=GammaToLinearSpace(sky);
                #endif
                return half4(sky,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
