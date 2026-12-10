// 12/8 즉발 검기 빔 끝점 빛 덩어리 (기획 "우리 검기있잖아? 그거 평타인데 즉발로 해야겠어. 빔 느낌").
// 정면으로 쏘면 빔이 시선과 겹쳐 주먹 뒤에 숨고, 낮 화면에선 점광(Light)이 안 보여서 맞은 자리에 카메라를 보는 사각형 한 장으로 둥근 빛을 그린다.
// 메시는 유니티 기본 Quad(반 변 0.5). 크기 = 오브젝트 x 배율(m). 깊이만 눈 쪽으로 _Pull(m) 당겨 맞은 물체에 반쯤 묻히지 않게 한다.
// 색은 흰 심 + 금빛 번짐 (빔 머티리얼과 같은 premultiplied 더하기). _Fade는 스크립트(HealerSlashBeam)가 준다
Shader "BladeTrail/Healer/SlashGlow"
{
    Properties
    {
        _Color ("번지는 빛 색", Color) = (1, 0.78, 0.32, 1)
        _Intensity ("밝기", Range(0, 4)) = 1.8
        _Coverage ("배경을 덮는 정도", Range(0, 1)) = 0.5
        _Core ("흰 심 반지름 (반 변 대비)", Range(0.02, 0.6)) = 0.16
        _CoreWhite ("심이 흰빛 쪽으로 가는 정도", Range(0, 1)) = 0.9
        _Pull ("눈 쪽으로 당김 (m)", Range(0, 1)) = 0.3
        [HideInInspector] _Fade ("세기 (스크립트)", Float) = 1
    }
    SubShader
    {
        // 빔(3892) 바로 다음, 손 빛(3900~) 아래
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" "PreviewType"="Plane" }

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
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Intensity, _Coverage, _Core, _CoreWhite, _Pull, _Fade;

            // VR 한 번에 두 눈 그리기(Single Pass Instanced)에서 두 눈 다 나오게 손 빛줄기 셰이더와 같은 매크로
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 q : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 c = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                float size = length(unity_ObjectToWorld._m00_m10_m20);
                float3 toCam = _WorldSpaceCameraPos - c;
                float d = length(toCam);
                toCam = d > 1e-4 ? toCam / d : float3(0, 0, 1);
                float3 r = UNITY_MATRIX_V[0].xyz, u = UNITY_MATRIX_V[1].xyz;
                float3 wp = c + toCam * min(_Pull, d * 0.5) + (r * v.vertex.x + u * v.vertex.y) * size;
                o.pos = UnityWorldToClipPos(wp);
                o.q = v.vertex.xy * 2.0;   // -1 ~ 1
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float r = length(i.q);
                float core = exp(-(r * r) / max(_Core * _Core, 1e-4));
                float halo = saturate(1.0 - r);
                halo *= halo * halo;
                float e = (core + halo * 0.7) * saturate(_Fade);
                float3 col = lerp(_Color.rgb, float3(1.0, 0.97, 0.88), saturate(core * _CoreWhite)) * e * _Intensity;
                return fixed4(col, saturate(e * _Coverage));
            }
            ENDCG
        }
    }
}
