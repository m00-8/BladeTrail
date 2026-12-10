Shader "BladeTrail/Rogue/Revenant"
{
    Properties
    {
        _Phase ("Cohesion", Range(0,1)) = 1
        _Pulse ("Strike", Range(0,1)) = 0
        _Release ("Dispersing", Float) = 0
        _SpiritOrigin ("Feet", Vector) = (0,0,0,0)
        _Vapor ("Density, filaments, curl", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent-25" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _Vapor;
        float4 _SpiritOrigin;
        half _Phase, _Pulse, _Release;

        struct Input
        {
            float4 vertex : POSITION;
            half3 normal : NORMAL;
            half4 pigment : COLOR;
            half2 finish : TEXCOORD1;
            half2 train : TEXCOORD2;
            half2 mist : TEXCOORD3;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Vary
        {
            float4 pos : SV_POSITION;
            float3 field : TEXCOORD0;
            half3 normal : TEXCOORD1;
            // Void, jewel/eye, facet lightness, loose hem.
            half4 region : TEXCOORD2;
            float3 world : TEXCOORD3;
            UNITY_FOG_COORDS(4)
            half3 mist : TEXCOORD5;
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Vary vert(Input v)
        {
            Vary o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_OUTPUT(Vary,o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 w = mul(unity_ObjectToWorld,v.vertex).xyz;
            float3 p = w-_SpiritOrigin.xyz;
            half loose = saturate(max(1-smoothstep(.03,.68,p.y),max(v.train.y*1.65,v.mist.x)));
            half face = 1-step(.009,v.finish.x);
            half jewel = step(.50,v.finish.y)*smoothstep(1.06,1.20,p.y);
            half flutter = (.016+.065*loose)*(1-smoothstep(1.40,1.56,p.y));
            // Grip vertices remain attached to the physical blade pivot. The cowl's
            // loose tips use the same wind field as the hem, even above the shoulders.
            flutter=flutter*(1-saturate(-v.mist.x))+.027*saturate(-v.finish.y);
            float clock = fmod(_Time.y,2048.0);
            float wave = clock*2.15+p.y*8.1+p.x*4+p.z*2;
            w.xz += flutter*float2(sin(wave),cos(wave*.71+p.y*3));
            // Surface fragments travel on curved paths as the dense core forms or breaks.
            half unwound = (1-_Phase)*(1-_Phase);
            float spin = p.y*4.7+clock*1.8+dot(p.xz,float2(3,5))+_Release*1.7;
            w.xz += unwound*(p.xz*(.55+.6*_Release)+float2(sin(spin),cos(spin))*(.16+.10*loose));
            w.y += unwound*(.17+_Release*.22+.10*sin(spin));
            o.pos=UnityWorldToClipPos(w);o.world=w;o.field=p;
            o.normal=UnityObjectToWorldNormal(v.normal);
            o.region=half4(face,jewel,v.pigment.g,loose);
            o.mist=half3(1-v.pigment.a,v.mist.y,v.train.y<0?v.train.x:0);
            UNITY_TRANSFER_FOG(o,o.pos);
            return o;
        }

        half4 vapor(Vary i)
        {
            float3 p=i.field;
            float t=fmod(_Time.y,2048.0);
            float2 uv=float2(.88*p.x+.48*p.z,.90*p.y-.21*p.z+.13*p.x);
            half3 flow=tex2D(_Vapor,uv+float2(t*.036,-t*.105)).rgb;
            // A solid centre survives against a bright sky. The moving trim, hem
            // and calves are porous and gradually lose density towards the floor.
            half3 n=normalize(i.normal);
            half rim=1-saturate(abs(dot(n,normalize(UnityWorldSpaceViewDir(i.world)))));
            half loose=i.region.w;
            half density=saturate(.74+.27*flow.r-.19*rim-.48*loose);
            half thin=step(1,i.mist.y),feather=i.mist.y-thin;
            half gaps=smoothstep(.075,.71,flow.r+.19*flow.g-.13*feather);
            density*=lerp(1,gaps,saturate(.32*rim+.24+.79*loose+feather*.31));
            density*=lerp(1,.65*(1-smoothstep(.08,1,feather)),thin);
            density*=smoothstep(-.025,.28,p.y+(flow.b-.5)*.105);
            half core=i.mist.x*(1-.68*rim*rim);
            density=lerp(density,.97+.025*flow.r,core);
            half radius=abs(p.y-1.18)*.64+length(p.xz)*.52;
            half gathering=smoothstep(-.10,.16,_Phase*1.65-.32-radius+(flow.r-.5)*.55);
            density=lerp(density,.97,_Pulse*.61);
            density=lerp(density,1,max(i.region.x,i.region.y));
            return half4(density*gathering*smoothstep(.015,.24,_Phase),flow.r,flow.g,rim);
        }
        ENDCG

        // Only the nearest surviving surface contributes colour. Embedded plates
        // and overlapping cloak leaves therefore read as one translucent volume.
        Pass
        {
            Name "Spirit depth"
            ZWrite On ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment depth
            #pragma multi_compile_instancing
            half4 depth(Vary i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                clip(.999-i.mist.y);
                clip(vapor(i).x-.09);
                return 0;
            }
            ENDCG
        }
        Pass
        {
            Name "Spirit colour"
            ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            half4 frag(Vary i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 body=vapor(i);
                clip(body.x-.009);
                float2 uv=float2(i.field.z*.8-i.field.x*.62,i.field.y*.79+i.field.x*.24);
                half3 fine=tex2D(_Vapor,uv*1.71+float2(body.y*.23,fmod(_Time.y,2048.0)*.068)).rgb;
                half lit=smoothstep(.12,.89,.68*body.y+.40*fine.b+.20*body.w);
                half curl=1-smoothstep(.018,.17,abs(fine.b-.27-.43*body.y));
                half strands=body.z*(.36+.64*fine.r)+fine.g*.35+.42*curl*(.28+body.y);
                half3 ink=lerp(half3(.020,.011,.045),half3(.225,.111,.32),lit);
                ink+=half3(.18,.082,.24)*strands*(.54+.55*body.w+.24*i.mist.y);
                // The sternum and palm centres absorb daylight. The same flowing
                // surface pattern and grazing rim remain visible at their edges.
                ink=lerp(ink,ink*half3(.45,.35,.58)+half3(.025,.007,.041),i.mist.x*(1-.70*body.w*body.w));
                ink*=1+.48*i.mist.z;
                ink+=(1-_Phase)*half3(.15,.052,.21)*(.33+strands);
                ink+=_Pulse*(.24+.63*body.w+.38*strands)*half3(.33,.16,.53);
                half facet=saturate((i.region.z-.10)*1.9+.19*dot(normalize(i.normal),half3(-.6,.7,.39)));
                half3 amethyst=lerp(half3(.51,.11,.90),half3(.99,.77,1),facet);
                ink=lerp(ink,amethyst*(1+.33*_Pulse),i.region.y);
                UNITY_APPLY_FOG(i.fogCoord,ink);
                ink=lerp(ink,half3(0,0,0),i.region.x);
                return half4(ink*body.x,body.x);
            }
            ENDCG
        }
    }
}
