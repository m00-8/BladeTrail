// 12/7 39차 펜던트 보석 (HealerPendantVisual 보석). 불투명 표면 셰이더 (손 빛 껍데기가 큐 3900부터라 투명으로 두면 순서가 꼬일 수 있다)
// 2회: 예시 사진의 사파이어처럼 — 면마다 노멀이 따로라 면 하나가 통째로 밝거나 어둡고, 조명 방향에 맞는 면만 하얗게 번쩍인다
//  속빛: 테이블(눈을 바로 보는 면)은 짙은 남색, 비스듬한 면은 밝은 파랑 (빛이 안에서 꺾여 나오는 흉내)
//  번쩍임: 금속과 같은 눈 기준 사진 조명을 아주 좁게 (면이 그 방향을 맞으면 그 면 전체가 하얗게)
// _Gauge: 보석 안쪽 빛 (궁 게이지, 0~1, 가득 차면 Pendant가 1 위아래로 맥동시킨다)
Shader "BladeTrail/Healer/PendantGem"
{
    Properties
    {
        _GemColor ("Gem color", Color) = (0.16, 0.28, 0.85, 1)
        _DeepColor ("Deep color", Color) = (0.03, 0.06, 0.32, 1)
        _GlowColor ("Gauge glow color", Color) = (0.35, 0.6, 1, 1)
        _Gauge ("Gauge", Range(0, 2)) = 0
        _Base ("Inner light at zero", Range(0, 1)) = 0.45
        _Sparkle ("Facet sparkle", Range(0, 6)) = 2.5
        _Smooth ("Smoothness", Range(0, 1)) = 0.95
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard
        #pragma target 3.0

        fixed4 _GemColor, _DeepColor, _GlowColor;
        half _Gauge, _Base, _Sparkle, _Smooth;

        struct Input
        {
            float3 viewDir;
            float3 worldNormal;
            float3 worldRefl;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float3 nw = normalize(IN.worldNormal);
            half facing = saturate(dot(normalize(IN.viewDir), nw));
            // 면마다 조금씩 다른 속빛 (노멀로 만든 값이라 면 하나 안에서는 같다)
            half facetVar = frac(sin(dot(nw, float3(12.9898, 78.233, 37.719))) * 43758.5453);
            half3 body = lerp(_GemColor.rgb, _DeepColor.rgb, saturate(facing * facing * 1.2));
            body *= lerp(0.55, 1.35, facetVar);

            float3 rv = normalize(mul((float3x3)UNITY_MATRIX_V, IN.worldRefl));
            half glint = pow(saturate(dot(rv, normalize(float3(-0.55, 0.55, 0.62)))), 90) * 3.0
                       + pow(saturate(dot(rv, normalize(float3(0.75, 0.05, 0.66)))), 140) * 1.5
                       + pow(saturate(dot(rv, normalize(float3(0.05, 0.98, 0.15)))), 70) * 1.2
                       + pow(saturate(rv.z), 120) * 0.3;   // 테이블 면이 정면에서 하얀 판처럼 뜨지 않게
            half rim = pow(1 - facing, 3);

            o.Albedo = body * 0.5;
            o.Metallic = 0;
            o.Smoothness = _Smooth;
            o.Emission = body * _Base + _GemColor.rgb * rim * 0.6
                       + lerp(_GemColor.rgb, half3(1, 1, 1), 0.75) * glint * _Sparkle * 0.4
                       + _GlowColor.rgb * _Gauge * (0.5 + (1 - facing));
        }
        ENDCG
    }
    FallBack "Diffuse"
}
