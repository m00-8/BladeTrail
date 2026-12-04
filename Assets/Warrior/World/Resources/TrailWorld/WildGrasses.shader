Shader "BladeTrail/WildGrasses"
{
    Properties { [NoScaleOffset] _MainTex ("Road, paving, occlusion", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct app
            {
                float4 vertex:POSITION;
                float2 root:TEXCOORD0;
                fixed4 color:COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct screen
            {
                float4 pos:SV_POSITION;
                fixed3 tint:COLOR;
                UNITY_FOG_COORDS(0)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            screen vert(app v)
            {
                screen o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(screen,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p=v.vertex.xyz;
                float2 root=v.root;
                float2 uv=(root+float2(40,14))*float2(.0125,.00735294118);
                half3 map=tex2Dlod(_MainTex,float4(uv,0,0)).rgb;
                float2 delta=root-_WorldSpaceCameraPos.xz;
                half weight=(1-smoothstep(.04,.57,max(map.r,map.g)))*smoothstep(.25,.66,map.b);
                weight*=1-smoothstep(15*15,23*23,dot(delta,delta));
                half phase=dot(root,half2(.92,1.38))+_Time.y*1.32;
                half gust=sin(phase)*.7+sin(phase*.53+_Time.y*.34)*.3;
                p.xz+=half2(.055,.024)*v.color.a*gust;
                p.xz=lerp(root,p.xz,weight);
                p.y=lerp(-.01,p.y,weight);
                o.pos=UnityObjectToClipPos(float4(p,1));
                o.tint=v.color.rgb*lerp(.56,1.0,map.b)*(1+.08*gust*v.color.a);
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint=GammaToLinearSpace(o.tint);
                #endif
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            fixed4 frag(screen i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                fixed4 col=fixed4(i.tint,1);
                UNITY_APPLY_FOG(i.fogCoord,col);
                return col;
            }
            ENDCG
        }
    }
    Fallback Off
}
