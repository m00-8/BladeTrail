Shader "BladeTrail/MountainSky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }
            float TrailValueNoise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f*f*(3.0-2.0*f);
                float4 seed = dot(cell,float2(127.1,311.7)) + float4(0,127.1,311.7,438.8);
                float4 h = frac(sin(seed)*43758.5453);
                return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
            }
            fixed4 frag(v2f v) : SV_Target
            {
                float3 d = normalize(v.dir);
                float elevation = saturate(d.y);
                float3 sky = lerp(float3(.81,.83,.79),float3(.31,.58,.76),pow(elevation,.66));
                float2 uv = d.xz/max(.13,d.y+.09);
                float wisps = .56*TrailValueNoise(uv*2.7)+.29*TrailValueNoise(uv*5.1)+.15*TrailValueNoise(uv*11.6);
                sky = lerp(sky,float3(.97,.93,.85),smoothstep(.52,.75,wisps)*smoothstep(.02,.22,d.y)*.51);
                float light = saturate(dot(d,normalize(float3(.48,.5,-.52))));
                sky += float3(.13,.096,.05)*pow(light,18.0);
                sky = lerp(sky,float3(1.0,.95,.77),smoothstep(.9987,.9997,light));
                #ifndef UNITY_COLORSPACE_GAMMA
                    sky = GammaToLinearSpace(sky);
                #endif
                return fixed4(sky,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
