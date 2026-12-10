Shader "BladeTrail/Gatekeeper/Court Steel"
{
    Properties { _MainTex ("Armour, cloth and plume atlas", 2D) = "white" {}
        _EyeLight ("Visor light", Range(0,1)) = 1 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Court"
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            sampler2D _MainTex;
            half _EyeLight;
            struct Input
            {
                float4 vertex:POSITION; half3 normal:NORMAL; float2 uv:TEXCOORD0;
                half2 finish:TEXCOORD1; half4 pigment:COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Vary
            {
                float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half3 n:TEXCOORD1;
                float3 world:TEXCOORD2; half4 surface:TEXCOORD3;
                SHADOW_COORDS(4)
                UNITY_FOG_COORDS(5)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Vary vert(Input v)
            {
                Vary o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Vary,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.n=UnityObjectToWorldNormal(v.normal);o.uv=v.uv;
                o.surface=half4(v.finish,v.pigment.r*1.518,v.pigment.g);
                TRANSFER_SHADOW(o); UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            half4 frag(Vary i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 tex=tex2D(_MainTex,i.uv);
                half3 n=normalize(i.n), v=normalize(UnityWorldSpaceViewDir(i.world));
                half3 l=normalize(UnityWorldSpaceLightDir(i.world)), h=normalize(l+v);
                half m=i.surface.x, gloss=i.surface.y, visibility=SHADOW_ATTENUATION(i);
                half3 baseColor=tex.rgb*i.surface.z;
                half key=saturate(dot(n,l)*.80+.20);
                half3 ambient=clamp(ShadeSH9(half4(n,1)),.08,.56);
                half3 col=baseColor*(half3(.26,.22,.29)+ambient*.64+_LightColor0.rgb*(.75*key*visibility));
                half3 refl=reflect(-v,n);
                half sky=smoothstep(.28,.53,refl.y)*(1-smoothstep(.54,.86,refl.y));
                half reflection=saturate(dot(refl,half3(-.56,.52,.64)));
                half edgeLight=smoothstep(.78,.90,reflection);
                half shine=pow(saturate(dot(n,h)),lerp(14,105,gloss))*(.45+.70*tex.a);
                half rim=1-saturate(dot(n,v));rim*=rim;
                half3 metalTint=lerp(half3(.30,.30,.35),baseColor*.87+half3(.23,.16,.20),m);
                col+=metalTint*(shine*visibility*_LightColor0.rgb*(.25+1.20*m)
                    +sky*m*.26+rim*(.075+.11*m));
                half slit=smoothstep(.90,.985,reflection);
                col+=(half3(.18,.13,.15)*edgeLight+half3(.32,.28,.30)*slit)*m*(.48+.52*tex.a);
                // Only the gold and steel atlas tiles receive the polished longitudinal highlight.
                half sword=step(i.uv.y,.5)*step(.25,i.uv.x)*(1-step(.75,i.uv.x));
                half bevel=smoothstep(.45,.88,abs(frac(i.uv.x*4)*2-1));
                col+=sword*metalTint*(.19+.40*bevel)*(sky+pow(saturate(dot(n,h)),46)*visibility);
                col=lerp(col,lerp(half3(.09,.025,.036),half3(1.35,1.31,1.42),_EyeLight),i.surface.w);
                UNITY_APPLY_FOG(i.fogCoord,col);return half4(col,1);
            }
            ENDCG
        }
        Pass
        {
            Name "CastShadow"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Vary { V2F_SHADOW_CASTER; UNITY_VERTEX_OUTPUT_STEREO };
            Vary vert(appdata_base v)
            {
                Vary o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(Vary,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);TRANSFER_SHADOW_CASTER_NORMALOFFSET(o);return o;
            }
            float4 frag(Vary i):SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
}
