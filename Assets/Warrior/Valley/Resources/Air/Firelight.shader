Shader "BladeTrail/Valley/Firelight"
{
    SubShader
    {
        Tags { "Queue"="Transparent-15" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            ZWrite Off
            Cull Off
            Blend SrcAlpha One
            ColorMask RGB
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct vin
            {
                float4 vertex : POSITION;
                float2 corner : TEXCOORD0;
                float4 data : TEXCOORD1;
                fixed4 tint : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct vout
            {
                float4 pos : SV_POSITION;
                half2 corner : TEXCOORD0;
                fixed4 tint : COLOR0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            vout vert(vin i)
            {
                vout o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(vout,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 p = i.vertex.xyz;
                float seed = i.data.w;
                float t = _Time.y * i.data.z;
                float phase = seed * 33.1;
                float fade;
                if (i.data.x < .5)
                {
                    float a=t+phase;
                    p.xyz+=float3(.413*sin(a*.8),.238*cos(a*1.12),.304*sin(a*.69));
                    float rise=.5+.5*sin(a*1.51);
                    fade=.10+.81*rise*rise;
                }
                else
                {
                    float u=frac(t+seed);
                    fade=4*u*(1-u);
                    if(i.data.x<1.5)
                    {
                        p.y+=u*(1.02+seed*1.29);
                        p.x+=u*(.21*sin(phase+u*5)+.22);
                        p.z+=u*.28*cos(phase+u*6);
                    }
                    else
                    {
                        p.y+=fade*(.18+seed*.49);
                        p.z+=u*(.38+seed*.38);
                        p.x+=u*.23*cos(phase);
                    }
                }
                float4 view=mul(UNITY_MATRIX_MV,float4(p,1));
                float d=-view.z;
                fade*=smoothstep(.72,1.85,d)*(1-smoothstep(9,20,d));
                view.xy+=i.corner*i.data.y*float2(1,i.data.x>.5?1.46:1);
                o.pos=mul(UNITY_MATRIX_P,view);
                o.corner=i.corner;
                o.tint=fixed4(i.tint.rgb,i.tint.a*fade);
                return o;
            }
            fixed4 frag(vout i) : SV_Target
            {
                half v=saturate(1-dot(i.corner,i.corner));
                half v2=v*v;
                half v4=v2*v2;
                half v8=v4*v4;
                return fixed4(i.tint.rgb,i.tint.a*(.18*v2+.88*v8*v8));
            }
            ENDCG
        }
    }
}
