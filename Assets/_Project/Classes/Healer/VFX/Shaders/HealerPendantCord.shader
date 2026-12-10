// 12/7 39차 2회 펜던트 가죽끈 (HealerPendantVisual 끈). 예시 사진의 둥근 갈색 가죽끈: 어두운 밤색, 살짝 기름 먹은 윤, 길이 방향 잔결
// uv.x = 끈 길이(cm), uv.y = 둘레 0~1 (HealerPendantVisual.Tube). 텍스처 없이 결을 만든다
Shader "BladeTrail/Healer/PendantCord"
{
    Properties
    {
        _MainTex ("Unused (uv only)", 2D) = "white" {}
        _Color ("Leather color", Color) = (0.55, 0.34, 0.19, 1)
        _DarkColor ("Leather dark", Color) = (0.26, 0.15, 0.075, 1)
        _Smooth ("Smoothness", Range(0, 1)) = 0.25
        _Streak ("Streak", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color, _DarkColor;
        half _Smooth, _Streak;

        struct Input
        {
            float2 uv_MainTex;
        };

        float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
        float vnoise(float2 p)
        {
            float2 i = floor(p), f = frac(p);
            float2 u = f * f * (3 - 2 * f);
            return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex;
            // 길이 방향으로 늘어난 결 (둘레 방향은 촘촘히, 끝이 이어지게 둘레는 주기적으로)
            float a = uv.y * 6.2831853;
            float2 p = float2(uv.x * 1.6, 0) + float2(cos(a), sin(a)) * 2.2;
            float s = vnoise(p * float2(1.0, 3.0)) * 0.6 + vnoise(p * float2(3.0, 9.0)) * 0.4;
            half k = saturate(0.35 + (s - 0.5) * _Streak * 2.0);
            o.Albedo = lerp(_DarkColor.rgb, _Color.rgb, k);
            o.Metallic = 0;
            o.Smoothness = saturate(_Smooth * lerp(0.7, 1.15, s));
            float3 n = float3((vnoise(p * 5.0) - 0.5) * 0.25, (vnoise(p * 5.0 + 17.0) - 0.5) * 0.25, 1);
            o.Normal = normalize(n);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
