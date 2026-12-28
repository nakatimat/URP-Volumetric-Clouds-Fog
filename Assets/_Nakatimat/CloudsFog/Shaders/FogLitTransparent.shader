// A plain transparent surface that receives the volumetric fog at its own distance: a picture and a color, lit by the sun (with
// its shadows and the clouds') and the ambient light, alpha blended or additive.
Shader "nakatimat/Fog/Transparent"
{
    Properties
    {
        _BaseMap("Picture", 2D) = "white" {}
        _BaseColor("Color", Color) = (1, 1, 1, 0.5)
        [HDR] _EmissionColor("Own light", Color) = (0, 0, 0, 0)
        [Enum(Alpha, 10, Additive, 1)] _DstBlend("Blending", Float) = 10
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Faces hidden", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha [_DstBlend]
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "./FogTransparent.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float4 _EmissionColor;
                float _DstBlend;
                float _Cull;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                float3 normal = normalize(input.normalWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                #if defined(_LIGHT_COOKIES)
                    sun.color *= SampleMainLightCookie(input.positionWS);
                #endif
                // Lit from either side: a thin pane or leaf has no dark back.
                float facing = abs(dot(normal, sun.direction));
                float3 light = max(SampleSH(normal), 0.0) + sun.color * (facing * sun.shadowAttenuation);
                color.rgb = color.rgb * light + _EmissionColor.rgb;
                color.rgb = _DstBlend < 5.0 ? ApplyVolumetricFogAdditive(color.rgb, input.positionCS, input.positionWS)
                    : ApplyVolumetricFog(color.rgb, input.positionCS, input.positionWS);
                return color;
            }
            ENDHLSL
        }
    }
}
