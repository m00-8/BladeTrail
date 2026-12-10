// The desktop archer's bloom (TrailBloom): the part of the picture brighter than white (the camera draws
// in HDR, so stacked light goes past 1 while lit ground stays under it) cut out, blurred down a chain of
// halving textures and laid back over it.
Shader "Hidden/BladeTrail/Bloom"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _Source, _Low;
    float4 _MainTex_TexelSize;
    // x threshold, y threshold - knee, z 2 * knee, w .25 / knee
    half4 _Curve;
    half _Intensity, _Cap, _Calm;
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
    v2f vert (appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }
    // Four taps in a square `d` texels out: a cheap, even blur when the texture halves or doubles.
    half3 Box (float2 uv, float d)
    {
        float4 o = _MainTex_TexelSize.xyxy * float4(-d, -d, d, d);
        return (tex2D(_MainTex, uv + o.xy).rgb + tex2D(_MainTex, uv + o.zy).rgb + tex2D(_MainTex, uv + o.xw).rgb + tex2D(_MainTex, uv + o.zw).rgb) * .25;
    }
    // Only what is brighter than the threshold, coming in softly over the knee below it.
    half3 Bright (half3 c)
    {
        half b = max(c.r, max(c.g, c.b));
        half soft = clamp(b - _Curve.y, 0, _Curve.z);
        soft = _Curve.w * soft * soft;
        return c * (max(soft, b - _Curve.x) / max(b, 1e-4));
    }
    // A pixel gives at most this much, so one blinding core does not swamp the rest.
    half4 Pick (v2f i) : SV_Target { return half4(Bright(min(Box(i.uv, 1), _Cap)), 1); }
    half4 Down (v2f i) : SV_Target { return half4(Box(i.uv, 1), 1); }
    half4 Up (v2f i) : SV_Target { return half4(Box(i.uv, .5), 1); }
    // How much of the view is already past white, read off the smallest level: little for a far blow,
    // a lot when a great one fills the eyes.
    half Crowd ()
    {
        half3 s = tex2D(_Low, float2(.5, .5)).rgb * 2 + tex2D(_Low, float2(.3, .3)).rgb + tex2D(_Low, float2(.7, .3)).rgb
                + tex2D(_Low, float2(.3, .7)).rgb + tex2D(_Low, float2(.7, .7)).rgb;
        return max(s.r, max(s.g, s.b)) / 6;
    }
    half4 Lay (v2f i) : SV_Target
    {
        half4 c = tex2D(_Source, i.uv);
        // The glow eases off as more of the view is bright, so a blow that already fills the eyes is
        // not whited out by it, while a far one still glows in full.
        half3 glow = Box(i.uv, .5) * _Intensity / (1 + _Calm * Crowd());
        // Laid on like light, but kept from flattening what is already bright to white.
        c.rgb = c.rgb + glow * (1 - saturate(c.rgb) * .5);
        return c;
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment Pick
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment Down
            ENDCG }
        Pass { Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment Up
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment Lay
            ENDCG }
    }
    Fallback Off
}
