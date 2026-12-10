Shader "BladeTrail/Rogue/Nightthorn"
{
    Properties {
        _MainTex ("Obsidian and chased metal", 2D) = "white" {}
        _EmissionMap ("Rune inlay", 2D) = "black" {}
        _Color ("Equipment tint", Color) = (1,1,1,1)
        [HDR] _EmissionColor ("Equipment highlight", Color) = (0,0,0,1)
        _Surge ("Blade charge", Range(0,1)) = 0
    }
    SubShader {
        Tags { "RenderType"="Opaque" }
        Pass {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vary { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half3 n:TEXCOORD1; float3 w:TEXCOORD2; float h:TEXCOORD3; UNITY_FOG_COORDS(4) UNITY_VERTEX_OUTPUT_STEREO };
            sampler2D _MainTex, _EmissionMap; half _Surge; half4 _Color, _EmissionColor;
            Vary vert(Input v) {
                Vary o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Vary,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex); o.w=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.n=UnityObjectToWorldNormal(v.normal); o.uv=v.uv; o.h=v.vertex.y; UNITY_TRANSFER_FOG(o,o.pos); return o;
            }
            fixed4 frag(Vary i):SV_Target {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n=normalize(i.n), eye=normalize(UnityWorldSpaceViewDir(i.w)), light=normalize(UnityWorldSpaceLightDir(i.w));
                half3 albedo=tex2D(_MainTex,i.uv).rgb;
                half rim=1-saturate(dot(n,eye)); rim*=rim;
                half spec=pow(saturate(dot(n,normalize(eye+light))),32);
                half3 base=albedo*(.66+saturate(dot(n,light))*.72)+rim*half3(.105,.068,.16)+spec*_LightColor0.rgb*.49;
                half pulse=1-abs(frac(i.h*2.6-_Time.y*.68)*2-1); pulse*=pulse;
                half3 inlay=tex2D(_EmissionMap,i.uv).rgb;
                half gem=step(.908,i.uv.x);
                half facet=saturate(dot(n,normalize(eye+half3(-.52,.72,.38))));
                // Echo the amethyst cabochon and cold silver setting worn by the revenant.
                half glint=pow(facet,18);
                base+=gem*(half3(.24,.044,.40)*facet+half3(.76,.59,.94)*glint);
                // Amethyst inlay retains a quiet violet edge between attacks.
                inlay*=half3(.87,.74,1);
                base+=inlay*half3(.25,.055,.40)*rim;
                base+=rim*rim*(1-gem)*half3(.034,.014,.074);
                half3 highlight=_EmissionColor.rgb*(.12+.68*rim+.28*gem);
                fixed4 col=fixed4(base*_Color.rgb+inlay*(.65+1.2*pulse+_Surge*2.2)+highlight,1); UNITY_APPLY_FOG(i.fogCoord,col);return col;
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
