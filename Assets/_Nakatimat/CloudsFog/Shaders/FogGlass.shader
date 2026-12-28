// Example of a transparent surface with the volumetric fog: tinted glass that mirrors the sky more at grazing angles.
Shader "nakatimat/Fog/Glass"
{
    Properties
    {
        _Tint("Tint", Color) = (0.55, 0.8, 0.85, 1)
        _Opacity("Opacity seen straight on", Range(0, 1)) = 0.18
        _Shine("Sun shine", Range(0, 4)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "./FogTransparent.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Opacity;
                float _Shine;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 view = normalize(_WorldSpaceCameraPos - input.positionWS);
                float3 normal = normalize(input.normalWS);
                float mirrored = 0.04 + 0.96 * pow(1.0 - saturate(dot(normal, view)), 5.0);
                Light sun = GetMainLight();
                #if defined(_LIGHT_COOKIES)
                    sun.color *= SampleMainLightCookie(input.positionWS);
                #endif
                float3 sky = max(SampleSH(reflect(-view, normal)), 0.0);
                float3 color = lerp(_Tint.rgb * (SampleSH(normal) + sun.color * 0.15), sky * 1.4, mirrored);
                float glint = pow(saturate(dot(normal, normalize(sun.direction + view))), 300.0) * _Shine;
                color += sun.color * glint;
                float alpha = saturate(lerp(_Opacity, 1.0, mirrored) + glint);
                return float4(ApplyVolumetricFog(color, input.positionCS, input.positionWS), alpha);
            }
            ENDHLSL
        }
    }
}
