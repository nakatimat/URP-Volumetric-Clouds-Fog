// Particles that receive the volumetric fog at their own distance, alpha blended or additive. They fade where they meet something
// solid. For spray and mist, Torn edges breaks each picture with a noise so it does not read as a disc; for fire and sparks,
// turn Lit off and use Additive.
Shader "nakatimat/Fog/Particle"
{
    Properties
    {
        _BaseMap("Picture", 2D) = "white" {}
        [HDR] _BaseColor("Color", Color) = (1, 1, 1, 1)
        [Enum(Alpha, 10, Additive, 1)] _DstBlend("Blending", Float) = 10
        [ToggleUI] _Lit("Lit by the scene", Float) = 1
        _Tear("Torn edges", Range(0, 1)) = 0
        _Soft("Fade near solids (m)", Range(0.01, 3)) = 0.35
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
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "./FogTransparent.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float _Tear;
                float _Soft;
                float _Lit;
                float _DstBlend;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 color : COLOR;
                float2 uv : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.color = input.color;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Noise(float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                    lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float4 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor * input.color;

                // Shreds that drift downward, shared by neighbouring particles so they merge into one cloud.
                float3 p = input.positionWS * 1.6 + float3(0.0, _Time.y * 1.4, 0.0);
                float shreds = Noise(p) * 0.65 + Noise(p * 2.7) * 0.35;
                color.a *= lerp(1.0, smoothstep(0.3, 0.75, shreds) * 1.8, _Tear);

                // No straight cut where the picture goes into something solid, nor right in front of the camera.
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float behind = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams) - input.positionCS.w;
                color.a *= saturate(behind / _Soft) * saturate(input.positionCS.w - 0.5);

                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float3 sunColor = sun.color;
                #if defined(_LIGHT_COOKIES)
                    sunColor *= SampleMainLightCookie(input.positionWS);
                #endif
                float3 light = max(SampleSH(float3(0, 1, 0)), 0.0) * 2.4 + sunColor * (sun.shadowAttenuation * 0.7) + 0.12;
                color.rgb *= _Lit > 0.5 ? light : float3(1.0, 1.0, 1.0);
                // Additive light only fades with distance: the fog's own glow is already on the screen behind it.
                color.rgb = _DstBlend < 5.0 ? ApplyVolumetricFogAdditive(color.rgb, input.positionCS, input.positionWS)
                    : ApplyVolumetricFog(color.rgb, input.positionCS, input.positionWS);
                return color;
            }
            ENDHLSL
        }
    }
}
