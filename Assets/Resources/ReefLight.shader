Shader "Abyss/ReefLight"
{
 Properties { _BaseColor("Rock",Color)=(1,1,1,1) }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
  Pass
  {
   Tags { "LightMode"="UniversalForwardOnly" }
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_fog
   #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
   #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial)
   half4 _BaseColor;
   CBUFFER_END
   struct Varyings { float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 n:TEXCOORD1; half fog:TEXCOORD2; };
   Varyings Vert(float4 pos:POSITION, float3 normal:NORMAL)
   {
      Varyings v;
      v.world=TransformObjectToWorld(pos.xyz);
      v.pos=TransformWorldToHClip(v.world);
      v.n=TransformObjectToWorldNormal(normal);
      v.fog=ComputeFogFactor(v.pos.z);
      return v;
   }
   half4 Frag(Varyings v):SV_Target
   {
      float2 p=v.world.xz;
      float t=_Time.y*.66;
      float2 q=p*.88+sin(p.yx*1.8+t)*.24+cos(p*.55-t)*.32;
      float u=sin(q.x*2.6+t)+cos(q.y*2.8-t)+sin(dot(q,float2(2,-1.7))+.46*t);
      float crest=1-smoothstep(.01,.24,abs(u));
      float wave=.88+.09*sin(p.x*5+sin(p.y*1.8)+cos(p.y*.45))+.055*cos(p.y*17+p.x*31);
      float shallows=saturate((v.world.y+88)/52);
      half3 n=normalize(v.n);
      Light sun=GetMainLight();
      half3 lit=SampleSH(n)+sun.color*saturate(dot(n,sun.direction))*.65+half3(.08,.15,.21);
      InputData inputData=(InputData)0;
      inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(v.pos);
      inputData.positionWS=v.world;
      uint count=GetAdditionalLightsCount();
      LIGHT_LOOP_BEGIN(count)
        Light lamp=GetAdditionalLight(lightIndex,v.world);
        lit+=lamp.color*lamp.distanceAttenuation*saturate(dot(n,lamp.direction));
      LIGHT_LOOP_END
      half3 color=_BaseColor.rgb*lit*wave;
      color+=half3(.10,.32,.34)*crest*shallows*saturate(n.y)*(.65+.35*sin(q.y*.65+t));
      return half4(MixFog(color,v.fog),1);
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/DepthOnly"
  UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
}
