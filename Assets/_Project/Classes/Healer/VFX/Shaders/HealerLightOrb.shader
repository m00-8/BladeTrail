// 힐러 빛손 불꽃 (시안용, 12/5 2차: "구체 말고 진짜 불처럼 화르륵").
// 메시 없이 사각형 한 장에 계산으로 그린다. 사각형은 카메라를 보되, 불꽃은 늘 세상 위쪽으로 탄다.
//  - 불꽃: 위로 흐르는 난류에 밀려 날름거리고, 위로 갈수록 가늘어지며 혀가 갈라진다(_Turbulence, _Erosion)
//  - 색: 밀도에 따라 낮음(가장자리) → 중간 → 높음(심지) (_ColorLow/Mid/High)
//  - 불씨: 바닥에서 튀어 올라 흔들리며 사라진다(_Embers)
//  - 바닥(쥔 손) 쪽 은은한 빛, 경계선 없음
//  - 스크립트(HealerOrbGlow)가 주는 값: _Flare 화르륵(켤 때·단계 오를 때 치솟음), _Lean 손 움직임 반대로 끌림,
//    _Stretch 위아래로 늘어남, _Dissolve 꺼짐, _Stage, _Seed
//  - 손·물체에 가려진 부분은 _Through 만큼 비친다
// 텍스처·후처리 없이 돌아간다 (빌트인 파이프라인에서 확인). URP는 미확인: 태그 없는 패스를 하나만 그린다면
// 첫 패스(보이는 픽셀)만 남고 '가려진 부분 비침'은 빠질 수 있다.
// 좌표: 사각형 반 변 = 1. 불꽃 바닥(쥔 자리)이 y = -0.55, 평소 꼭대기가 y = 0.95, 사각형 위 끝은 y = 1.7
Shader "BladeTrail/Healer/LightOrb"
{
    Properties
    {
        _ColorHigh ("심지 색", Color) = (1, 0.96, 0.82, 1)
        _ColorMid ("불꽃 색", Color) = (1, 0.62, 0.18, 1)
        _ColorLow ("가장자리 색", Color) = (0.85, 0.2, 0.04, 1)
        _EmberColor ("불씨 색", Color) = (1, 0.7, 0.3, 1)
        _Intensity ("밝기", Range(0, 3)) = 1.2
        _FlameWidth ("불꽃 굵기", Range(0.05, 0.8)) = 0.22
        _FlameHeight ("불꽃 높이", Range(0.2, 1.2)) = 0.85
        _Turbulence ("날름거림", Range(0, 2)) = 1
        _Erosion ("혀 갈라짐", Range(0, 1.5)) = 1
        _RiseSpeed ("타오르는 속도", Range(0, 4)) = 1.2
        _BaseGlow ("바닥 빛", Range(0, 1)) = 0.35
        _Coverage ("불꽃이 배경을 덮는 정도", Range(0, 1)) = 0.8
        _Embers ("불씨", Range(0, 1)) = 0.5
        _Flicker ("깜빡임", Range(0, 1)) = 0.2
        _Pull ("깊이만 눈 쪽으로 당김 (반 변 단위)", Range(0, 1)) = 0.45
        _Through ("가려진 부분 밝기", Range(0, 1)) = 0.25
        [HideInInspector] _Stage ("단계 (스크립트)", Float) = 2
        [HideInInspector] _Flare ("화르륵 (스크립트)", Float) = 0
        [HideInInspector] _Lean ("끌림 (스크립트)", Float) = 0
        [HideInInspector] _Stretch ("늘어남 (스크립트)", Float) = 0
        [HideInInspector] _Dissolve ("꺼짐 (스크립트)", Float) = 0
        [HideInInspector] _Seed ("씨앗 (스크립트)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" "PreviewType"="Plane" }

        CGINCLUDE
            #include "UnityCG.cginc"

            float4 _ColorHigh, _ColorMid, _ColorLow, _EmberColor;
            float _Intensity, _FlameWidth, _FlameHeight, _Turbulence, _Erosion, _RiseSpeed, _BaseGlow, _Coverage;
            float _Embers, _Flicker, _Pull, _Through;
            float _Stage, _Flare, _Lean, _Stretch, _Dissolve, _Seed;

            static const float BaseY = -0.55;
            static const float TopY = 1.7;   // 사각형 위쪽만 길게: 화르륵 치솟을 자리

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 p : TEXCOORD0;   // x: -1..1 (화면 가로), y: -1..1.7 (세상 위쪽)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // 카메라를 보는 사각형인데, 세로축을 '세상 위쪽이 화면에 비친 방향'에 맞춘다 (고개를 기울여도 불은 위로 탄다).
            // 불꽃 바닥(BaseY)이 물체 중심(쥔 자리)에 오게 사각형을 위로 민다
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 center = UnityObjectToViewPos(float3(0, 0, 0));
                float halfSize = length(float3(unity_ObjectToWorld[0].x, unity_ObjectToWorld[1].x, unity_ObjectToWorld[2].x)) * 0.5;
                float3 upV = mul((float3x3)UNITY_MATRIX_V, float3(0, 1, 0));
                float2 up2 = upV.xy;
                up2 = dot(up2, up2) > 1e-4 ? normalize(up2) : float2(0, 1);   // 바로 위·아래를 볼 때
                float2 right2 = float2(up2.y, -up2.x);
                float2 c = v.vertex.xy * 2.0;   // 유니티 Quad는 -0.5..0.5
                c.y = c.y > 0.0 ? TopY : -1.0;
                float2 off = (right2 * c.x + up2 * (c.y - BaseY)) * halfSize;
                // 쥔 손보다 앞에서 깊이 판정을 이기게 당기되, 눈에서 나온 광선을 따라 당긴다:
                // 화면 위치·크기와 두 눈 사이 깊이감은 손에 붙은 그대로, 깊이 값만 손보다 앞
                float3 viewPos = center + float3(off, 0.0);
                float k = min(_Pull * halfSize / max(-center.z, 1e-3), 0.5);
                viewPos *= 1.0 - k;
                o.pos = mul(UNITY_MATRIX_P, float4(viewPos, 1.0));
                o.p = c;
                return o;
            }

            float hash21(float2 q)
            {
                q = frac(q * float2(123.34, 456.21));
                q += dot(q, q + 45.32);
                return frac(q.x * q.y);
            }

            float vnoise(float2 q)
            {
                float2 i = floor(q), f = frac(q);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = hash21(i), b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1)), d = hash21(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // 기울기 노이즈: 값 노이즈보다 격자 무늬(네모난 덩어리)가 덜 보인다
            float2 hash22(float2 q)
            {
                float3 q3 = frac(q.xyx * float3(0.1031, 0.1030, 0.0973));
                q3 += dot(q3, q3.yzx + 33.33);
                return frac((q3.xx + q3.yz) * q3.zy) * 2.0 - 1.0;
            }

            float gnoise(float2 q)
            {
                float2 i = floor(q), f = frac(q);
                float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float a = dot(hash22(i), f);
                float b = dot(hash22(i + float2(1, 0)), f - float2(1, 0));
                float c = dot(hash22(i + float2(0, 1)), f - float2(0, 1));
                float d = dot(hash22(i + float2(1, 1)), f - float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y) * 0.75 + 0.5;   // 대략 0..1
            }

            // 옥타브마다 돌려서 겹친다 (격자 방향이 안 맞아 결이 자연스럽다)
            float fbm3(float2 q)
            {
                const float2x2 rot = float2x2(0.8, -0.6, 0.6, 0.8);
                float s = 0.0, a = 0.5;
                [unroll] for (int k = 0; k < 3; k++)
                {
                    s += a * gnoise(q);
                    q = mul(rot, q) * 2.03 + 17.1;
                    a *= 0.5;
                }
                return s / 0.875;   // 대략 0..1
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = i.p;
                float t = _Time.y * _RiseSpeed + _Seed * 13.7;
                float dis = saturate(_Dissolve);
                float flare = max(_Flare, 0.0);

                // 불꽃 높이: 숨 쉬듯 출렁이고, 화르륵·늘어남에 따라 치솟고, 꺼질 때 주저앉는다
                float breathe = 1.0 + 0.12 * (vnoise(float2(t * 1.3, _Seed)) - 0.5) * 2.0;
                float flameH = _FlameHeight * breathe * (1.0 + flare * 0.6 + _Stretch) * (1.0 - dis * 0.6);
                float hn = (p.y - BaseY) / max((0.95 - BaseY) * flameH, 1e-3);   // 0 바닥 .. 1 꼭대기 (밖으로도 나감)
                float hc = saturate(hn);

                // 위로 흐르는 난류로 가로를 민다. 위로 갈수록 크게, 손 움직임 반대로 끌린다
                float n1 = fbm3(float2(p.x * 2.0, p.y * 1.7 - t * 2.4) + _Seed) - 0.5;
                float n2 = vnoise(float2(p.x * 4.3 + 5.1, p.y * 3.6 - t * 3.9)) - 0.5;
                float x = p.x + (n1 * 0.55 + n2 * 0.2) * _Turbulence * (0.08 + hc * 0.9) - _Lean * hc * hc * 0.6;

                // 몸통: 바닥은 넓고 위로 가늘어진다
                float w = _FlameWidth * (1.0 + flare * 0.3) * (1.0 - pow(hc, 1.2) * 0.7) + 0.015;
                float core = exp(-(x * x) / (w * w));

                // 불꽃 혀: 세로로 길쭉한 노이즈가 위로 흐르고, 높을수록·가장자리일수록 문턱이 올라가 혀끝이 갈라져 떨어진다
                float sN = fbm3(float2(x * 6.0 + _Seed, p.y * 1.5 - t * 2.9));
                float bN = fbm3(float2(x * 3.2 - _Seed, p.y * 3.0 - t * 3.6));
                float field = sN * 0.6 + bN * 0.4;
                float below = max(BaseY - p.y, 0.0) / (_FlameWidth * 0.7);   // 바닥 아래는 문턱을 올려 둥글고 들쭉날쭉하게 닫는다
                float th = 0.06 + hc * 0.75 * _Erosion + (1.0 - core) * 0.65 + below * below * 0.7 - flare * 0.2 + dis * 0.8;
                float dens = saturate((field - th) * 4.5);
                dens *= smoothstep(0.03, 0.3, core) * (1.0 - smoothstep(0.85, 1.15, hn));   // 몸통 밖으로 번지는 옅은 얼룩 정리

                // 온도: 바닥 가운데가 가장 뜨겁고(흰 심지), 위·가장자리로 갈수록 식는다
                float temp = dens * (1.0 - hc * 0.85) * (0.5 + 0.5 * core);
                float3 c = lerp(_ColorLow.rgb, _ColorMid.rgb, smoothstep(0.08, 0.42, temp));
                c = lerp(c, _ColorHigh.rgb, smoothstep(0.62, 0.95, temp));
                float flick = 1.0 + _Flicker * (vnoise(float2(t * 9.0, _Seed * 3.0)) - 0.5) * 2.0;
                float3 col = c * dens * (0.8 + 0.4 * temp) * _Intensity * flick * (1.0 + flare * 0.35);
                float alpha = dens * _Coverage;

                // 바닥 쪽 은은한 빛 (쥔 손에서 새는 빛)
                float2 bp = float2(p.x, (p.y - BaseY) * 1.3);
                float baseGlow = exp(-dot(bp, bp) / (_FlameWidth * _FlameWidth * 2.2)) * _BaseGlow * (1.0 - dis);
                col += _ColorMid.rgb * baseGlow * 0.6;

                // 불씨: 바닥에서 튀어 올라 흔들리며 식는다
                float embers = 0.0;
                [unroll] for (int k = 0; k < 8; k++)
                {
                    float h = hash21(float2(k * 7.3, _Seed + 1.7));
                    float life = frac(t * (0.32 + h * 0.3) + h);
                    float ex = (h - 0.5) * _FlameWidth * 1.6 + sin(t * 3.0 + k * 1.7) * 0.06 * life + _Lean * life * 0.4;   // 불꽃과 같은 쪽으로 끌린다
                    float ey = BaseY + life * (0.95 - BaseY) * 1.15 * (_FlameHeight + flare * 0.5);
                    float2 d = p - float2(ex, ey);
                    float sz = 0.022 * (1.0 - life * 0.6);
                    float tw = 0.6 + 0.4 * sin(t * 23.0 + k * 3.1);
                    embers += exp(-dot(d, d) / (sz * sz)) * (1.0 - life) * smoothstep(0.0, 0.1, life) * tw * (1.0 - dis);
                }
                col += _EmberColor.rgb * embers * _Embers * 1.5;

                float edge = (1.0 - smoothstep(0.85, 1.0, abs(p.x))) * smoothstep(-1.0, -0.85, p.y)
                           * (1.0 - smoothstep(TopY - 0.2, TopY, p.y));   // 사각형 끝에선 반드시 0
                col *= edge * (1.0 - dis * 0.5);
                alpha = saturate(alpha) * edge * (1.0 - dis);
                return fixed4(col, alpha);
            }

            // 가려진 부분: 미리 곱한 알파라 색·알파를 같이 줄이면 된다
            fixed4 fragThrough(v2f i) : SV_Target { return frag(i) * _Through; }
        ENDCG

        // 미리 곱한 알파: 색은 더하고(빛), 알파만큼 뒤를 덮는다. 두 패스는 같은 픽셀을 안 그려서 순서는 상관없다
        // 1) 보이는 픽셀은 그대로
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            ENDCG
        }
        // 2) 손·물체 뒤에 가려진 픽셀만 (ZTest Greater) 옅게
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Greater
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragThrough
            #pragma target 3.0
            #pragma multi_compile_instancing
            ENDCG
        }
    }
}
