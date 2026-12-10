Shader "BladeTrail/Relic Feather" {
 // The white feathers of the bow of cleansing. Light wraps round a feather and comes through it a little
 // from behind; where it is turned from the light it goes to a cool shade, never to grey. The barbs are a
 // normal map, the shade at the root and the brightness of the tip come with the vertex colour (rgb, a).
 // It keeps a little light of its own, so the wings stay white in the hollow's dark.
 Properties {
  _Color("Color",Color)=(1,1,1,1) _MainTex("Tone",2D)="white"{}
  _BumpMap("Barbs",2D)="bump"{} _BumpScale("Barb depth",Float)=1
  _Shade("Shade",Color)=(.6,.7,.9,1) _Through("Light through",Range(0,1))=.35
  _Self("Own light",Range(0,1))=.1 _Sky("Sky light",Range(0,2))=1
  _Rim("Rim",Color)=(.7,.9,1,1)
  _Glossiness("Smoothness",Range(0,1))=.3 _Metallic("Metallic",Range(0,1))=0
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Feather fullforwardshadows addshadow noambient
  #pragma target 3.0
  sampler2D _MainTex, _BumpMap; fixed4 _Color; half _BumpScale, _Through, _Self, _Sky; half4 _Shade, _Rim;
  struct Input { float2 uv_MainTex; float3 viewDir; fixed4 color:COLOR; float3 worldNormal; INTERNAL_DATA };
  half4 LightingFeather(SurfaceOutput s, half3 lightDir, half3 viewDir, half atten)
  {
   half ndl=dot(s.Normal,lightDir);
   half wrap=saturate((ndl+.6)/1.6);
   half through=saturate(-ndl)*_Through;
   half spec=pow(saturate(dot(s.Normal,normalize(lightDir+viewDir))),22)*.1;
   half3 lit=lerp(_Shade.rgb*.7,half3(1,1,1),smoothstep(0,1,wrap))*(1+through*.35);
   half4 c; c.rgb=(s.Albedo*lit+spec)*_LightColor0.rgb*atten; c.a=1;
   // White under a strong light keeps its barbs: it comes up to the light's own brightness and no further.
   c.rgb=c.rgb/(1+c.rgb*.6);
   // A second light and a third add less than the first, or the wings would be a white blank beside a fire.
   #ifdef UNITY_PASS_FORWARDADD
   c.rgb*=.55;
   #endif
   return c;
  }
  void surf(Input i, inout SurfaceOutput o)
  {
   fixed4 t=tex2D(_MainTex,i.uv_MainTex);
   o.Albedo=t.rgb*_Color.rgb*i.color.rgb;
   o.Normal=UnpackScaleNormal(tex2D(_BumpMap,i.uv_MainTex),_BumpScale);
   half rim=pow(1-saturate(dot(normalize(i.viewDir),o.Normal)),3);
   half3 sky=ShadeSH9(half4(WorldNormalVector(i,o.Normal),1));
   o.Emission=o.Albedo*(sky*_Sky+_Self)+_Rim.rgb*(rim*.16*i.color.a);
   o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Diffuse"
}
