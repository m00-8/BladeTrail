// 12/7 6회 펜던트 광채 가림막 (HealerPendantHalo 짝): 펜던트 판·받침·보석이 화면에 보이는 픽셀에 스텐실 표시(64)만 남긴다 (색·깊이는 안 씀)
// 광채는 이 표시가 없는 곳에만 그려져서 판 앞면 무늬를 덮지 않는다 (기울여서 가까운 빛 판이 먼 쪽 판 위로 올라와도)
// 처음엔 은·보석 표면 셰이더(HealerPendant·HealerPendantGem) SubShader에 Stencil을 바로 넣었는데
//  그 뒤로 펜던트 촬영마다 유니티가 끝날 때 D3D12Core.dll 접근 위반으로 죽었다(5번 중 5번, 그 두 줄만 빼면 정상 종료). 왜인지는 추정만(표면 셰이더가 Stencil을 생성 패스 전부에 붙여서일 것)
//  그래서 손 가림막(HealerHandAuraMask)처럼 패스 하나짜리로 따로 둔다 (이렇게 바꾼 diag90은 정상 종료)
// HealerPendantVisual이 판·받침·보석과 같은 메시로 자식 셋(HaloMask_*)을 만들고, 광채가 켜져 있을 때만 켠다
// 손 빛은 비트 128을 쓴다 (서로 ReadMask·WriteMask로 나눠 씀)
Shader "BladeTrail/Healer/PendantHaloMask"
{
    SubShader
    {
        Tags { "Queue"="Geometry+1" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ColorMask 0
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1   // 같은 메시·같은 변환이라 깊이가 같다: 살짝 당겨서 표면에서 통과하게
            Stencil { Ref 64 ReadMask 64 WriteMask 64 Comp Always Pass Replace }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
    Fallback Off
}
