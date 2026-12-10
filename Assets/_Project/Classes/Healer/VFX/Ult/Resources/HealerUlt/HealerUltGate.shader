// 12/9 궁 "천상의 문" 문·열쇠 구멍 홈 그림 (설계 6.3·6.4 생김새, 7 피드백 "하늘 갈라지고 문 내려옴"·"홈 테두리가 각도만큼 금빛으로 참"·"홈 번쩍").
// UltGate·UltKeyhole이 머티리얼을 만들고 값을 넣는다 (판마다 다른 값은 MaterialPropertyBlock: _Size·_CrossOn).
//  판 한 장(uv 0~1, 크기 _Size m): 몸통 _BodyColor(반투명) + 가장자리 테두리 _RimColor(폭 _RimWidth m).
//  십자 문양(_CrossOn): 문짝 안쪽 변(u = 1)이 십자 세로 띠 가운데 → 두 문짝이 닫히면 십자 하나, 열리면 갈라진다.
//  _Fill: 테두리가 아래(v 0)부터 이 몫까지 금빛, 나머지는 _RimDim (1 = 다 금빛). _Flash: 흰빛으로 번쩍.
//  _Drop: 그림만 월드 위아래로 옮김(12/10부터 음수 = 땅 밑에서 솟으며 나타남, 물리 자리는 처음부터 제자리. 메시 경계 상자를 그만큼 아래로 늘려 둔다) · _Appear: 진하기.
//  _Dissolve: 0~1 흩어짐(얼룩 무늬로 빠지고 빠지는 경계가 금빛).
Shader "BladeTrail/Healer/UltGate"
{
    Properties
    {
        _BodyColor ("몸통 색 (알파 = 비침)", Color) = (1, 0.98, 0.92, 0.4)
        _RimColor ("테두리 금빛", Color) = (1, 0.8, 0.32, 1)
        _RimDim ("안 찬 테두리", Color) = (0.5, 0.42, 0.28, 0.7)
        _RimWidth ("테두리 폭 (m)", Float) = 0.12
        _CrossColor ("십자 문양 색", Color) = (1, 0.86, 0.45, 0.95)
        _Cross ("십자: 띠 반폭 m, 가로 팔 높이 m, 가로 팔 길이 m(안쪽 변에서), 세로 띠 아래·위 여백 m", Vector) = (0.18, 8, 2.4, 1.5)
        _Glow ("밝기", Range(0, 3)) = 1.2
        _Fill ("테두리 금빛 찬 몫 (아래부터)", Range(0, 1)) = 1
        _Flash ("번쩍 (0~1)", Range(0, 1)) = 0
        _Drop ("높이 차이 (m, 솟는 동안 음수)", Float) = 0
        _Appear ("나타남 (0~1)", Range(0, 1)) = 1
        _Dissolve ("흩어짐 (0~1)", Range(0, 1)) = 0
        _DissolveScale ("흩어짐 얼룩 크기 (/m)", Float) = 1.5
        [HideInInspector] _Size ("판 크기 (m, 스크립트)", Vector) = (1, 1, 0, 0)
        [HideInInspector] _CrossOn ("십자 문양 켬 (스크립트)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            float4 _BodyColor, _RimColor, _RimDim, _CrossColor, _Cross, _Size;
            float _RimWidth, _Glow, _Fill, _Flash, _Drop, _Appear, _Dissolve, _DissolveScale, _CrossOn;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_FOG_COORDS(1)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 w = mul(unity_ObjectToWorld, v.vertex).xyz;
                w.y += _Drop;
                o.pos = UnityWorldToClipPos(w);
                o.uv = v.uv;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }
            float ValueNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x), lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x), f.y);
            }
            // 0 → 1로 바뀌는 띠 (픽셀 폭만큼 부드럽게)
            float Band(float d, float halfW)
            {
                float aa = max(fwidth(d), 1e-5);
                return 1.0 - smoothstep(halfW - aa, halfW + aa, d);
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 m = i.uv * _Size.xy;                       // 판 위 자리 (m), uv (0,0) 모서리 = 0
                float2 e = min(m, _Size.xy - m);
                float rim = Band(min(e.x, e.y), _RimWidth);       // 가장자리에서 _RimWidth 안
                float4 c = _BodyColor;
                if (_CrossOn > 0.5)
                {
                    float dx = _Size.x - m.x;                     // 안쪽 변(u = 1)에서
                    float vbar = Band(dx, _Cross.x) * step(_Cross.w, m.y) * step(m.y, _Size.y - _Cross.w);
                    float harm = Band(abs(m.y - _Cross.y), _Cross.x) * step(dx, _Cross.z);
                    c = lerp(c, _CrossColor, saturate(max(vbar, harm)));
                }
                float lit = _Fill >= 0.999 ? 1.0 : step(i.uv.y, _Fill);
                c = lerp(c, lerp(_RimDim, _RimColor, lit), rim);
                c.rgb *= _Glow;
                c.rgb = lerp(c.rgb, float3(1.6, 1.6, 1.5), saturate(_Flash) * (0.35 + 0.65 * rim));
                c.a = saturate(c.a + _Flash * 0.4);
                if (_Dissolve > 0.001)
                {
                    float n = ValueNoise(m * _DissolveScale) * 0.7 + ValueNoise(m * _DissolveScale * 3.1 + 7.3) * 0.3;
                    float d = n - lerp(-0.05, 1.05, _Dissolve);
                    clip(d);
                    float edge = 1.0 - smoothstep(0.0, 0.08, d);
                    c.rgb = lerp(c.rgb, _RimColor.rgb * 1.8, edge);
                    c.a = max(c.a, edge * 0.9);
                }
                c.a *= saturate(_Appear);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
