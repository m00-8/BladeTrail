// 12/7 39차 펜던트 금속 (HealerPendantVisual 판·받침·끈 고리). 표준 조명(Standard) 표면 셰이더라 씬 빛·Quest 두 눈을 그대로 따른다
// 2회 ("사진느낌으로"): 예시 사진은 오래된 은 주물 — 솟은 줄·테두리 윗면은 닦여서 밝고, 파인 바닥·틈은 검게 삭았다
//  마스크(_MaskTex, HealerPendantDev가 굽기 결과를 가져옴): R 솟은 정도, G 오목한 그늘, B 닳아 반짝이는 모서리, A 윗면은 결·바닥은 얼룩 밝기
// 4회 (기획 "깊은 부분이 사진은 사실감 있는데 너가 만든건 갈색 통일"): 바닥은 거의 무채색 산화은(사진 a 0.9 b 0.3, 렌더는 a 4 b 2로 갈색이었다).
//  벽 옆은 짙고 트인 가운데는 닦여 밝은 구름 얼룩(A) — 밝은 곳일수록 금속감·광택도 올라간다. 잔 구멍 점(pit)도 바닥에 찍는다
//  첫 촬영(0.12~/2.6)은 트인 바닥 밝기 중앙 15.7·b 1.8(사진 19.6·b 0.3)이라 조금 밝고 차게
//  노멀(_BumpMap): 같은 높이에서 구운 무늬·둥근 모서리 음영 (판 메시는 큰 높낮이만 갖고 잔 무늬는 이 텍스처가 그린다)
//  _EnvStrength: 금속은 비출 것이 없으면 검게만 보여서, 눈 기준 사진 조명(위 왼쪽 큰 소프트박스 + 오른쪽 보조 + 위 띠)을 반사에 더한다
//   (예시처럼 각도마다 하이라이트가 줄 윗면을 타고 흐름. 씬 반사 프로브가 있으면 그것도 같이 비친다)
// _Glow: 홈에 금빛이 스민다 (손을 대거나 기도 충전일 때 HealerPendantVisual.SetState가 넣는다)
Shader "BladeTrail/Healer/Pendant"
{
    Properties
    {
        _MetalColor ("Metal color", Color) = (0.86, 0.86, 0.88, 1)
        _PatinaColor ("Groove color", Color) = (0.13, 0.137, 0.152, 1)
        _PatinaLo ("Groove tarnished (A=0)", Range(0, 2)) = 0.6
        _PatinaHi ("Groove polished (A=1)", Range(0, 4)) = 3.4
        _PolishMetal ("Polished groove extra metallic", Range(0, 1)) = 0.3
        _PolishSmooth ("Polished groove extra smoothness", Range(0, 1)) = 0.2
        _MaskTex ("Mask (R raised, G AO, B wear, A grain/groove tone)", 2D) = "white" {}
        _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0, 2)) = 1
        _MetalLo ("Metallic grooves", Range(0, 1)) = 0.4
        _MetalHi ("Metallic raised", Range(0, 1)) = 0.9
        _SmoothLo ("Smoothness grooves", Range(0, 1)) = 0.25
        _SmoothHi ("Smoothness raised", Range(0, 1)) = 0.55
        _WearBoost ("Worn edge shine", Range(0, 2)) = 0.6
        _GrainAmt ("Grain", Range(0, 1)) = 0.5
        _EnvStrength ("Studio light in reflection", Range(0, 3)) = 1
        _EnvTop ("Studio top", Color) = (0.82, 0.84, 0.88, 1)
        _EnvBottom ("Studio bottom", Color) = (0.10, 0.10, 0.11, 1)
        _AmbientLift ("Self light", Range(0, 1)) = 0.03
        _PitFreq ("Pit frequency (per m)", Float) = 6000
        _PitNormal ("Pit bumpiness", Range(0, 1)) = 0.35
        _Dirt ("Patina blotches", Range(0, 1)) = 0.22
        _GlowColor ("Glow color", Color) = (1, 0.78, 0.3, 1)
        _Glow ("Glow", Range(0, 3)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0

        sampler2D _MaskTex, _BumpMap;
        fixed4 _MetalColor, _PatinaColor, _GlowColor, _EnvTop, _EnvBottom;
        half _BumpScale, _MetalLo, _MetalHi, _SmoothLo, _SmoothHi, _WearBoost, _GrainAmt, _EnvStrength, _AmbientLift, _Glow;
        half _PitFreq, _PitNormal, _Dirt, _PatinaLo, _PatinaHi, _PolishMetal, _PolishSmooth;

        struct Input
        {
            float2 uv_MaskTex;
            float3 worldRefl;
            float3 objPos;
            INTERNAL_DATA
        };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.objPos = v.vertex.xyz;   // 물체 기준 m. 잔 구멍·얼룩이 펜던트에 붙어 같이 돈다
        }

        float hash3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
        float vnoise3(float3 x)
        {
            float3 i = floor(x), f = frac(x);
            f = f * f * (3 - 2 * f);
            return lerp(lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }

        // 눈 기준 사진 조명: r = 시점 공간 반사 방향 (+z = 눈 쪽, +y = 위)
        half3 Studio(float3 r, half rough)
        {
            half g = smoothstep(-0.35, 0.75, r.y);
            half3 c = lerp(_EnvBottom.rgb, _EnvTop.rgb, g);
            half sharp = lerp(30.0, 6.0, rough);                                   // 거칠수록 넓고 흐린 하이라이트
            c += pow(saturate(dot(r, normalize(float3(-0.55, 0.55, 0.62)))), sharp) * 2.4;          // 위 왼쪽 큰 소프트박스
            c += pow(saturate(dot(r, normalize(float3(0.75, 0.05, 0.66)))), sharp * 1.6) * 0.9;     // 오른쪽 보조
            c += pow(saturate(dot(r, normalize(float3(0.05, 0.98, 0.15)))), sharp * 0.8) * 0.7;     // 위 띠
            c += pow(saturate(r.z), lerp(4.0, 1.5, rough)) * 0.38;                                   // 눈 뒤 넓은 빛 (0.55는 윗면이 하얗게 날아가고 0.28은 바닥과 대비가 약했다)
            return c;
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            half4 m = tex2D(_MaskTex, IN.uv_MaskTex);
            half raised = m.r, ao = m.g, wear = m.b, grain = m.a;   // A: 윗면은 결, 바닥은 얼룩 밝기(0 짙게 삭음 ~ 1 닦인 은)
            // 잔 구멍(0.17mm 칸)과 얼룩(2mm·0.7mm): 마스크가 없는 받침·끈 고리·옆·뒷면도 같은 주물 표면이 되게
            float3 P = IN.objPos * _PitFreq;
            half pit = vnoise3(P);
            half pitX = vnoise3(P + float3(0.37, 0, 0)), pitY = vnoise3(P + float3(0, 0.37, 0));
            half blot = vnoise3(IN.objPos * 480.0) * 0.6 + vnoise3(IN.objPos * 1400.0) * 0.4;
            half dirt = smoothstep(0.45, 0.85, blot) * _Dirt;                       // 윗면에도 군데군데 삭은 얼룩
            half k = saturate(raised * (1 - dirt) + wear * _WearBoost);
            half gr = (grain - 0.5) * _GrainAmt;
            half3 patina = _PatinaColor.rgb * lerp(_PatinaLo, _PatinaHi, grain) * lerp(0.55, 1.1, ao) * lerp(0.75, 1.25, pit);   // 얼룩 밝기(A)가 벽 옆 짙음까지 담아서 그늘은 약하게
            half3 metal = _MetalColor.rgb * (0.85 + gr * 0.6) * lerp(0.8, 1.06, pit) * (1 + wear * 0.3);   // 밝은 건 닳은 모서리(B)가 맡는다
            half3 albedo = lerp(patina, metal, k);
            half metallic = lerp(_MetalLo + grain * _PolishMetal, _MetalHi, k);
            half smooth = saturate(lerp(_SmoothLo + grain * _PolishSmooth, _SmoothHi, k) * lerp(0.75, 1.05, pit) - gr * 0.3 * k + wear * 0.15);
            o.Albedo = albedo;
            o.Metallic = metallic;
            o.Smoothness = smooth;
            o.Occlusion = ao;
            half3 n = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MaskTex), _BumpScale);
            n.xy += half2(pit - pitX, pit - pitY) * _PitNormal * (1 - saturate(wear * 1.5) * 0.8);   // 4회: 닳은 모서리에선 구멍 노멀을 줄여 하이라이트가 점점이 끊기지 않고 이어지게 (사진 줄 모서리는 이어진 선)
            o.Normal = normalize(n);

            float3 rw = WorldReflectionVector(IN, o.Normal);
            float3 rv = normalize(mul((float3x3)UNITY_MATRIX_V, rw));
            // 유니티 시점 공간: 눈이 -z를 보니, 눈 쪽으로 되돌아오는 반사는 이미 +z (12/7 2회 첫 촬영 때 부호를 뒤집어 정면 빛이 꺼져 있었다)
            half3 spec = lerp(half3(0.04, 0.04, 0.04), albedo, metallic);
            half3 env = Studio(rv, 1 - smooth) * spec * ao * ao * _EnvStrength * lerp(0.35, 1.0, smooth);

            // 홈 빛: 바닥 전체가 아니라 돋은 무늬 둘레 틈(그늘 G가 짙은 곳)에만 스민다
            half crevice = saturate((0.75 - ao) * 4.0) * (1 - raised);   // 좁은 팔 바닥은 그늘이 0.75~0.9라, 그보다 짙은 틈만
            o.Emission = env + albedo * _AmbientLift + _GlowColor.rgb * (_Glow * (crevice * 1.1 + (1 - raised) * 0.06));
        }
        ENDCG
    }
    FallBack "Diffuse"
}
