// 손 테두리용 가림막 + 손 표면 빛 (HealerHandAura 짝, 12/5 7차: 가장자리 빛 + 표면 전체에 옅은 빛 _BodyFill).
// 손 모델이 화면에 보이는 픽셀에 스텐실 표시(128)를 남긴다. 테두리(BladeTrail/Healer/HandAura)는 이 표시가 없는 곳에만
// 그려진다(바깥 겹이 손을 덮지 않게).
// 같은 픽셀에 손 위 빛을 그린다(깊이 안 씀): 손가락 하나하나의 가장자리 빛(더하기만)과, 표면 전체에 무늬가 밝은 자리만
// 조금 덮는 빛(_BodyFill). 바깥 띠와 같은 손 기준 좌표·같은 시간의 빛 무늬라서 윤곽에서 한 줄로 이어진다.
// 손과 같은 메시·같은 뼈대라 깊이가 같다: Offset으로 살짝 당겨서 손 표면에서 통과하게 한다.
Shader "BladeTrail/Healer/HandAuraMask"
{
    Properties
    {
        _Col0 ("여명 주황 (바깥 끝·군데군데)", Color) = (1, 0.5, 0.12, 1)
        _Col1 ("노란 금빛 (손 쪽, 대부분)", Color) = (1, 0.84, 0.18, 1)
        _RimStrength ("손 가장자리 빛 세기", Range(0, 4)) = 1.1
        _BodyFill ("손·팔 표면 전체 빛 세기 (0 = 가장자리만)", Range(0, 1)) = 0
        _NearFade ("눈 가까이서 표면 빛 흐려짐 (x 다 사라지는 거리, y 다 보이는 거리, m)", Vector) = (0.05, 0.12, 0, 0)
        _RimStart ("손 가장자리 빛이 시작되는 각도 (클수록 윤곽 바로 안쪽에만)", Range(0, 0.99)) = 0.72
        _AuroraScale ("오로라 무늬 결 (1/m)", Range(2, 60)) = 26
        _AuroraSpeed ("오로라 속도", Range(0, 3)) = 0.5
        _AuroraFloor ("오로라 어두운 곳 밝기", Range(0, 1)) = 0.2
        _AuroraPeak ("오로라 밝은 곳 밝기", Range(0, 3)) = 1.5
        _HueScale ("색 바뀌는 결 (1/m)", Range(1, 60)) = 32
        _RidgeAmt ("가는 빛줄기 밝기 (0 = 덩어리만)", Range(0, 1)) = 0.5
        _DawnEdge ("바깥 끝이 주황으로 가는 정도", Range(0, 2)) = 0.9
        _DawnPatch ("군데군데 주황 자리 세기", Range(0, 6)) = 2
        _MaskInner ("빛 범위 안쪽 (m, 손 중심에서)", Range(0, 3)) = 2
        _MaskOuter ("빛 범위 바깥 (m)", Range(0, 3)) = 2.5
        [HideInInspector] _Amount ("세기 (스크립트)", Float) = 1
        [HideInInspector] _Flare ("화르륵 (스크립트)", Float) = 0
        [HideInInspector] _MaskCenter ("손 중심 (스크립트)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _UseSmoothNormal ("매끈한 노멀 (스크립트)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+9" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One OneMinusSrcAlpha   // 미리 곱한 알파: 가장자리 빛은 더하기만(알파 0), 표면 빛은 조금 덮는다
            ColorMask RGB
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1
            Stencil { Ref 128 ReadMask 128 WriteMask 128 Comp Always Pass Replace }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "HealerAuraCommon.cginc"

            float _RimStrength, _RimStart, _BodyFill;
            float4 _NearFade;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wPos : TEXCOORD0;
                float3 wN : TEXCOORD1;
                float3 hp : TEXCOORD2;
                float mask : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 nObj = _UseSmoothNormal > 0.5 ? v.tangent.xyz : v.normal;
                float3 wPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wPos = wPos;
                o.wN = normalize(UnityObjectToWorldNormal(nObj));
                o.hp = mul(_WorldToHand, float4(wPos, 1.0)).xyz;
                o.mask = AuraMask(wPos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 V = normalize(UnityWorldSpaceViewDir(i.wPos));
                float3 N = normalize(i.wN);
                float f = 1.0 - saturate(abs(dot(N, V)));   // 손 가장자리로 갈수록 1
                float rim = smoothstep(_RimStart, 1.0, f);
                rim *= rim;   // 손등처럼 넓게 비스듬한 면은 안 밝히고 윤곽 바로 안쪽만

                float t = _Time.y * _AuroraSpeed;
                float g;
                float a = AuroraAt(i.hp, t, g);
                float3 c = AuraColor(g, f * 0.3);
                float amt = i.mask * saturate(_Amount) * (1.0 + _Flare * 0.8);
                float k = rim * a * _RimStrength * amt;
                // 손·팔 표면 전체에도 같은 무늬의 빛을 두른다(12/5 "모델 전체를 두르게").
                // 고르게 더하면 손이 노란 페인트를 칠한 것처럼(청록 소매는 올리브색) 보여서, 무늬가 밝은 자리만 비치고
                // 가운데보다 가장자리 쪽이 진하다. 조금 덮어서(알파) 빛 막이 손을 감싼 것처럼. 눈 바로 앞 팔은 흐리게
                float near = saturate((distance(_WorldSpaceCameraPos, i.wPos) - _NearFade.x) / max(_NearFade.y - _NearFade.x, 0.001));
                float aN = saturate((a - _AuroraFloor) / max(_AuroraPeak - _AuroraFloor, 0.01));
                float kb = _BodyFill * near * aN * aN * lerp(0.35, 1.0, smoothstep(0.1, 0.7, f)) * 2.0 * amt;
                float3 cb = AuraColor(g, 0.45 + f * 0.4);   // 표면 빛은 호박색 쪽 (노랑을 청록 소매 위에 얹으면 올리브색이 돼서)
                return fixed4(c * k + cb * kb, saturate(kb * 0.7));
            }
            ENDCG
        }
    }
}
