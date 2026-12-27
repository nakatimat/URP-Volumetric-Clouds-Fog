// Volumetric fog, drawn by VolumetricFogRendererFeature.
// Pass 0 marches the view ray through the fog for every pixel of a smaller picture and stores the light it scatters to the eye (rgb) and
// how much of the scene still shows (alpha). Passes 1 and 2 blur it, pass 3 lays it over the camera colour using the full depth.
// Pass 4 (optional god rays) walks from each pixel toward the sun on screen and adds up the bright sky it crosses (Mitchell,
// GPU Gems 3, chapter 13); pass 5 adds that picture to the camera colour.
// Techniques (see the README): Beer-Lambert extinction, Henyey-Greenstein (1941) phase, energy conserving step integration
// (Hillaire, 2015), Jimenez (2014) interleaved gradient noise.
Shader "Hidden/nakatimat/Fog/Volumetric Fog"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        ZTest Always
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
        };

        Varyings Vert(uint vertexID : SV_VertexID)
        {
            Varyings output;
            output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
            output.uv = GetFullScreenTriangleTexCoord(vertexID);
            return output;
        }

        float4 _FogTextureSize;
        ENDHLSL

        Pass
        {
            Name "Fog March"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment MarchFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
            #include "./SoftLimit.hlsl"

            float4 _FogAlbedo;
            float4 _FogShape;          // density, base height, height falloff, max distance
            float4 _FogLight;          // sun, ambient, local lights, anisotropy
            float4 _FogNoiseSettings;  // amount, 1 / size, steps, brightness limit
            float4 _FogWind;           // metres travelled
            TEXTURE3D(_FogNoise);
            SAMPLER(sampler_linear_repeat);

            // Henyey-Greenstein scaled by 4 PI, so light scattered evenly (g = 0) is 1. SoftLimit keeps the glow around the sun in range.
            float Phase(float cosine, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / pow(abs(1.0 + g2 - 2.0 * g * cosine), 1.5);
            }

            float Density(float3 positionWS)
            {
                float height = max(0.0, positionWS.y - _FogShape.y);
                float density = _FogShape.x * exp(-height * _FogShape.z);
                if (_FogNoiseSettings.x > 0.0)
                {
                    // One tile of the texture is four noise cells wide.
                    float3 p = (positionWS - _FogWind.xyz) * _FogNoiseSettings.y * 0.25;
                    float noise = SAMPLE_TEXTURE3D_LOD(_FogNoise, sampler_linear_repeat, p, 0).r;
                    density *= lerp(1.0, smoothstep(0.3, 0.7, noise) * 2.0, _FogNoiseSettings.x);
                }
                return density;
            }

            float3 MainLightAt(float3 positionWS, float3 direction)
            {
                Light sun = GetMainLight();
                float shadow = 1.0;
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS));
                    shadow = lerp(shadow, 1.0, GetMainLightShadowFade(positionWS));
                #endif
                return sun.color * (shadow * Phase(dot(direction, sun.direction), _FogLight.w) * _FogLight.x);
            }

            // Point and spot lights. Only with the cluster light loop (Forward+): the per object light lists do not exist in a full screen pass.
            float3 LocalLightsAt(float3 positionWS, float3 direction, float2 uv)
            {
                float3 total = 0.0;
                #if USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = positionWS;
                    inputData.normalizedScreenSpaceUV = uv;
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light light = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
                        total += light.color * (light.distanceAttenuation * light.shadowAttenuation * Phase(dot(direction, light.direction), _FogLight.w));
                    LIGHT_LOOP_END
                #endif
                return total * _FogLight.z;
            }

            float4 MarchFrag(Varyings input) : SV_Target
            {
                float depth = SampleSceneDepth(input.uv);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
                #endif
                float3 toScene = ComputeWorldSpacePosition(input.uv, depth, UNITY_MATRIX_I_VP) - _WorldSpaceCameraPos;
                float sceneDistance = length(toScene);
                float3 direction = toScene / max(sceneDistance, 0.0001);
                float rayLength = min(sceneDistance, _FogShape.w);

                int steps = (int)_FogNoiseSettings.z;
                float jitter = InterleavedGradientNoise(input.positionCS.xy, 0);
                float3 ambient = max(SampleSH(float3(0, 0, 0)), 0.0) * _FogLight.y;

                float3 scattered = 0.0;
                float transmittance = 1.0;
                [loop]
                for (int i = 0; i < steps; i++)
                {
                    // Short steps near the camera, long ones far away.
                    float a = (float)i / steps;
                    float b = (float)(i + 1) / steps;
                    float stepLength = rayLength * (b * b - a * a);
                    float t = lerp(a * a, b * b, jitter) * rayLength;
                    float3 positionWS = _WorldSpaceCameraPos + direction * t;

                    float density = Density(positionWS);
                    if (density <= 0.0001)
                    {
                        continue;
                    }
                    float3 light = ambient + MainLightAt(positionWS, direction);
                    if (_FogLight.z > 0.0)
                    {
                        light += LocalLightsAt(positionWS, direction, input.uv);
                    }
                    float stepTransmittance = exp(-density * stepLength);
                    scattered += transmittance * (1.0 - stepTransmittance) * light * _FogAlbedo.rgb;
                    transmittance *= stepTransmittance;
                    if (transmittance < 0.01)
                    {
                        break;
                    }
                }
                return float4(SoftLimit(scattered, transmittance, _FogNoiseSettings.w), transmittance);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Fog Blur Horizontal"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment BlurFrag

            #include "./DepthBlur.hlsl"

            float4 BlurFrag(Varyings input) : SV_Target
            {
                return DepthBlur(input.uv, float2(1.0, 0.0), 4);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Fog Blur Vertical"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment BlurFrag

            #include "./DepthBlur.hlsl"

            float4 BlurFrag(Varyings input) : SV_Target
            {
                return DepthBlur(input.uv, float2(0.0, 1.0), 4);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Fog Composite"
            // Result = fog light + what was there * how much of it still shows.
            Blend One SrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CompositeFrag

            TEXTURE2D(_FogTexture);
            SAMPLER(sampler_point_clamp);

            // A 3x3 filter that hides the grain of the march and only mixes pixels at a similar depth.
            float4 CompositeFrag(Varyings input) : SV_Target
            {
                float centre = LinearEyeDepth(SampleSceneDepth(input.uv), _ZBufferParams);
                float2 size = _FogTextureSize.xy;
                float2 base = floor(input.uv * size) + 0.5;

                float4 total = 0.0;
                float totalWeight = 0.0;
                [unroll]
                for (int y = -1; y <= 1; y++)
                {
                    [unroll]
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 uv = (base + float2(x, y)) / size;
                        float depth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                        float weight = (2.0 - abs(x)) * (2.0 - abs(y)) * exp(-abs(depth - centre) / (centre * 0.05));
                        total += SAMPLE_TEXTURE2D(_FogTexture, sampler_point_clamp, uv) * weight;
                        totalWeight += weight;
                    }
                }
                if (totalWeight < 0.001)
                {
                    return SAMPLE_TEXTURE2D(_FogTexture, sampler_point_clamp, input.uv);
                }
                return total / totalWeight;
            }
            ENDHLSL
        }

        Pass
        {
            Name "God Rays March"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment RaysFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

            float4 _FogRays;        // intensity, length, decay per sample, clouds (0 or 1)
            TEXTURE2D(_FogCloudsTexture);
            SAMPLER(sampler_linear_clamp);

            #define RAY_SAMPLES 48

            // How much sun light comes from this point of the screen: only the sky around the sun, less where a cloud is.
            float SunGlow(float2 uv, float2 sunUV)
            {
                float depth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    bool isSky = depth < 0.000001;
                #else
                    bool isSky = depth > 0.999999;
                #endif
                if (!isSky)
                {
                    return 0.0;
                }
                float2 offset = (uv - sunUV) * float2(_ScreenParams.x / _ScreenParams.y, 1.0);
                float glow = exp(-dot(offset, offset) * 12.0);
                if (_FogRays.w > 0.5)
                {
                    // The alpha of the clouds picture is how much of the sky shows through.
                    glow *= SAMPLE_TEXTURE2D_LOD(_FogCloudsTexture, sampler_linear_clamp, uv, 0).a;
                }
                return glow;
            }

            float4 RaysFrag(Varyings input) : SV_Target
            {
                Light sun = GetMainLight();
                float3 sunPosition = _WorldSpaceCameraPos + sun.direction * 1000.0;
                // Behind the camera there is no sun on screen to march toward.
                if (mul(UNITY_MATRIX_VP, float4(sunPosition, 1.0)).w <= 0.0)
                {
                    return 0.0;
                }
                float2 sunUV = ComputeNormalizedDeviceCoordinates(sunPosition, UNITY_MATRIX_VP);
                // Fades out as the sun leaves the screen, and turns off when it goes under the horizon.
                float onScreen = saturate(1.0 - (length(sunUV - 0.5) - 0.7) * 2.0);
                float daylight = smoothstep(-0.05, 0.1, sun.direction.y);
                float strength = onScreen * daylight * _FogRays.x;
                if (strength <= 0.0)
                {
                    return 0.0;
                }

                float2 stepUV = (sunUV - input.uv) * (_FogRays.y / RAY_SAMPLES);
                float2 uv = input.uv + stepUV * InterleavedGradientNoise(input.positionCS.xy, 0);
                float weight = 1.0;
                float total = 0.0;
                float light = 0.0;
                [loop]
                for (int i = 0; i < RAY_SAMPLES; i++)
                {
                    light += SunGlow(uv, sunUV) * weight;
                    total += weight;
                    weight *= _FogRays.z;
                    uv += stepUV;
                }
                return float4(sun.color * (light / total * strength), 0.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "God Rays Add"
            // Screen blend: brightens, but what is already white stays at white.
            Blend OneMinusDstColor One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment AddFrag

            TEXTURE2D(_FogRaysTexture);
            SAMPLER(sampler_linear_clamp);

            float4 AddFrag(Varyings input) : SV_Target
            {
                return saturate(SAMPLE_TEXTURE2D(_FogRaysTexture, sampler_linear_clamp, input.uv));
            }
            ENDHLSL
        }
    }
}
