// A piece of the real room. It writes nothing but a hole into the picture: colour 0 and alpha 0,
// which the headset's compositor fills with the passthrough camera. It still writes depth, so the
// valley behind a wall stays hidden until that piece of wall has fallen away.
// The edges of a piece light up as it cracks (vertex alpha), drawn opaque over the hole: a hot
// white line with a teal glow either side, so a wall that is giving way reads as cracked glass.
// The first crack hangs in the air in front of the player: a ragged slit on a plane of its own.
// A wall is not drawn where the line from the eye to it passes through that slit, so the valley
// shows through the crack itself, and shifts behind it as the head moves.
Shader "BladeTrail/RealityWindow"
{
    Properties
    {
        _Edge ("Crack colour", Color) = (0.25, 1, 0.9, 1)
        _Width ("Crack width", Range(0, 0.3)) = 0.075
    }
    SubShader
    {
        Tags { "Queue" = "Geometry-20" "RenderType" = "Opaque" "IgnoreProjector" = "True" }
        Pass
        {
            Cull Off
            ZWrite On
            ZTest LEqual
            Blend Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _Edge;
            float _Width;
            float4 _CrackAt;      // xyz a point on the slit's plane, w 1 while it is there
            float4 _CrackFace;    // the plane's normal
            float4 _CrackRight;   // its axes, divided by the slit's size
            float4 _CrackUp;
            float4 _CrackLine[8]; // xy the bends of the slit, z how wide it is there
            float _CrackWide;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 bary : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 bary : TEXCOORD0;
                fixed glow : TEXCOORD1;
                float3 world : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.bary = v.bary;
                o.glow = v.color.a;
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float nearest = min(i.bary.x, min(i.bary.y, i.bary.z));
                // A faint crack is a hairline; a strong one is wide and white at the heart.
                float wide = _Width * (0.35 + 0.65 * i.glow);
                float rim = (1 - smoothstep(0, wide, nearest)) * saturate(i.glow * 1.6);
                float heart = (1 - smoothstep(0, wide * 0.3, nearest)) * i.glow;
                if (_CrackAt.w > 0.5)
                {
                    float3 eye = _WorldSpaceCameraPos;
                    float3 ray = i.world - eye;
                    float slope = dot(ray, _CrackFace.xyz);
                    float along = abs(slope) > 1e-5 ? dot(_CrackAt.xyz - eye, _CrackFace.xyz) / slope : -1;
                    if (along > 0 && along < 1)
                    {
                        float3 through = eye + ray * along - _CrackAt.xyz;
                        float2 q = float2(dot(through, _CrackRight.xyz), dot(through, _CrackUp.xyz));
                        float gap = 1e5;
                        for (int k = 0; k < 7; k++)
                        {
                            float3 a = _CrackLine[k].xyz, b = _CrackLine[k + 1].xyz;
                            float2 ab = b.xy - a.xy;
                            float h = saturate(dot(q - a.xy, ab) / max(dot(ab, ab), 1e-6));
                            gap = min(gap, length(q - (a.xy + ab * h)) - lerp(a.z, b.z, h) * _CrackWide);
                        }
                        clip(gap);
                        float lip = 1 - smoothstep(0, 0.007, gap);
                        rim = max(rim, lip);
                        heart = max(heart, lip * lip);
                    }
                }
                fixed3 colour = lerp(_Edge.rgb, fixed3(1, 1, 1), heart * 0.85);
                return fixed4(colour * rim, rim);
            }
            ENDCG
        }
    }
}
