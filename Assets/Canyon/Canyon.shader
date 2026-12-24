Shader "Canyon/StoneAndLeaf" {
 Properties {
 _BaseMap("Albedo",2D)="white"{}
 [Normal] _NormalTex("Normal",2D)="bump"{}
 _Tint("Linear tint",Vector)=(1,1,1,1)
 _Cutoff("Coverage",Range(0,1))=0
 _Glow("Lamp",Float)=0
 _Soil("Ground mix",Float)=0
 [HideInInspector] _BaseColor("Base",Color)=(1,1,1,1)
 [HideInInspector] _Cull("Cull",Float)=0
 }
 SubShader {
 Tags{"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass {
 Tags{"LightMode"="UniversalForwardOnly"}
 Cull Off
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_instancing
 #pragma multi_compile_fog
 #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
 #pragma multi_compile_fragment _ _SHADOWS_SOFT
 #pragma shader_feature_local _CANYON_NORMAL
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
 TEXTURE2D(_NormalTex); SAMPLER(sampler_NormalTex);
 CBUFFER_START(UnityPerMaterial)
 float4 _Tint;
 float _Cutoff;
 float _Glow; float _Soil;
 CBUFFER_END
 struct Attr {float3 p:POSITION;float3 n:NORMAL;float4 t:TANGENT;float2 uv:TEXCOORD0;half4 col:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
 struct Inter {float4 clipPos:SV_POSITION;float3 ws:TEXCOORD0;float2 uv:TEXCOORD1;half3 n:TEXCOORD2;half4 t:TEXCOORD3;half4 c:COLOR;half fog:TEXCOORD4;};
 Inter vert(Attr a){
 UNITY_SETUP_INSTANCE_ID(a);
 Inter o;o.ws=TransformObjectToWorld(a.p);o.clipPos=TransformWorldToHClip(o.ws);o.n=TransformObjectToWorldNormal(a.n);
 o.t=half4(TransformObjectToWorldDir(a.t.xyz),a.t.w*GetOddNegativeScale());
 o.uv=a.uv;o.c=a.col;o.fog=ComputeFogFactor(o.clipPos.z);return o;}
 half4 frag(Inter i):SV_Target{
 half4 baseCol=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);clip(baseCol.a-_Cutoff);
 half3 n=NormalizeNormalPerPixel(i.n);
 #ifdef _CANYON_NORMAL
 half3 tn=UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalTex,sampler_NormalTex,i.uv),.44);
 n=normalize(i.t.xyz*tn.x+cross(n,i.t.xyz)*i.t.w*tn.y+n*tn.z);
 #endif
 float4 sc=TransformWorldToShadowCoord(i.ws);
 #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
 sc=ComputeScreenPos(TransformWorldToHClip(i.ws));
 #endif
 Light sun=GetMainLight(sc);
 half3 ambient=half3(.115,.175,.25)+saturate(n.y)*half3(.093,.12,.14);
 half bare=saturate((baseCol.r-baseCol.g)*19+.34)*_Soil;
 baseCol.rgb=lerp(baseCol.rgb,baseCol.rgb*half3(1.17,1.01,.88)+half3(.115,.074,.035),bare);
 half3 lit=baseCol.rgb*_Tint.rgb*i.c.rgb*(ambient+sun.color*saturate(dot(n,sun.direction))*sun.shadowAttenuation+_Glow);
 half haze=max(smoothstep(1,19,-i.ws.y)*.78,smoothstep(21,40,i.ws.z*.831+i.ws.x*.556)*.60);
 lit=lerp(lit,half3(.053,.139,.198),haze);
 return half4(MixFog(lit,i.fog),1);}
 ENDHLSL
 }
 UsePass "Universal Render Pipeline/Lit/ShadowCaster"
 UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
}

