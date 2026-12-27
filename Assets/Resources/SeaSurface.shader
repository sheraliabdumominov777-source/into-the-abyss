Shader "Abyss/SeaSurface"
{
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
  Pass
  {
   Blend SrcAlpha OneMinusSrcAlpha
   Cull Off ZWrite Off
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   struct Varyings { float4 pos:SV_POSITION; float3 world:TEXCOORD0; half fog:TEXCOORD1; };
   Varyings Vert(float4 pos:POSITION)
   {
      Varyings v;
      v.world=TransformObjectToWorld(pos.xyz);
      v.pos=TransformWorldToHClip(v.world);
      v.fog=ComputeFogFactor(v.pos.z);
      return v;
   }
   half4 Frag(Varyings v):SV_Target
   {
      float2 p=v.world.xz;
      float t=_Time.y;
      float3 view=GetWorldSpaceNormalizeViewDir(v.world);
      float falloff=saturate(1-distance(v.world,_WorldSpaceCameraPos)/260);
      float2 a=p+float2(.52,-.32)*t;
      float2 q=float2(a.x+a.y*.42,a.y-a.x*.3);
      float2 swell=sin(q*float2(.65,1.77)+sin(a.yx*.74-t*.4));
      float2 chop=cos(q*float2(3.3,6.2)-t*1.7+swell*1.7+sin(a.yx*4.2));
      float2 slope=(swell*.054+chop*.036+sin(q*12.3+t+chop)*.016)*falloff;
      float3 n=normalize(float3(slope.x,1,slope.y));
      float facing=saturate(dot(n,view));
      if(view.y<0)
          return half4(MixFog(half3(.07,.38,.44)+swell.x*.037,v.fog),.62);
      float fresnel=pow(1-facing,4);
      float3 reflection=reflect(-view,n);
      Light sun=GetMainLight();
      float glint=pow(saturate(dot(reflection,sun.direction)),320);
      float broad=pow(saturate(dot(reflection,sun.direction)),12);
      half3 sky=lerp(half3(.15,.39,.62),half3(.54,.76,.91),1-saturate(abs(reflection.y)*2.6));
      half3 color=lerp(half3(.007,.118,.179),sky,.08+.68*fresnel);
      color+=half3(.023,.065,.081)*swell.x*falloff+sun.color*(glint*1.4+broad*.048);
      return half4(MixFog(color,v.fog),.82+.17*fresnel);
   }
   ENDHLSL
  }
 }
}
