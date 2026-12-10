Shader "BladeTrail/Gatekeeper/Court masonry"
{
    Properties { _MainTex("Court atlas",2D)="white"{} _Awakening("Awakening", Range(0,1))=0 _Eclipse("Eclipse", Range(0,1))=0 _Judgement("Crimson moon",Float)=0 _After("Moonlight",Float)=0 }
    SubShader { Tags {"RenderType"="Opaque"} Pass {
        Cull Off
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma multi_compile_instancing
        #pragma multi_compile_fog
        #include "UnityCG.cginc"
        sampler2D _MainTex; half _Awakening,_Eclipse,_Judgement,_After;
        struct app {float4 vertex:POSITION;float2 uv:TEXCOORD0;fixed4 color:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
        struct vary {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;half3 color:COLOR0;UNITY_FOG_COORDS(1) UNITY_VERTEX_OUTPUT_STEREO};
        vary vert(app v){vary o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(vary,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color.rgb;UNITY_TRANSFER_FOG(o,o.pos);return o;}
        fixed4 frag(vary i):SV_Target{
            half3 c=tex2D(_MainTex,i.uv).rgb*i.color;
            half window=(1-step(.5,i.uv.y))*(1-step(.25,i.uv.x));
            c*=lerp(half3(1,1,1),half3(1.27,.64,.76),_Awakening*(.48+.52*window));
            c*=lerp(half3(1,1,1),half3(.60,.39,.54),_Eclipse);
            c+=window*_Judgement*half3(.37,.025,.035);c=lerp(c,dot(c,half3(.29,.56,.15))*half3(.77,.86,1.14),_After*.82);
            UNITY_APPLY_FOG(i.fogCoord,c);return half4(c,1);}
        ENDCG
    }}
}
