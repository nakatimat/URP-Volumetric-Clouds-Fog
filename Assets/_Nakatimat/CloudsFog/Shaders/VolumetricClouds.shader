// Volumetric clouds: one flat layer between two altitudes (metres), drawn by VolumetricCloudsRendererFeature.
// Pass 0 marches a ray through the layer for every pixel of a smaller picture and stores the light the clouds send to the eye (rgb) and
// how much of the sky still shows through (alpha). Two passes blur it and the last one lays that picture over the camera colour, only where the depth says "sky".
// Techniques (see the README): Schneider & Vos (Horizon Zero Dawn, 2015) for the cloud layer and powder term; Wrenninge et al. (2013)
// for the multiple-scattering octaves; Henyey-Greenstein (1941) phase; Jimenez (2014) interleaved gradient noise.
Shader "Hidden/nakatimat/Clouds/Volumetric Clouds"
{
    Properties
    {
        [HideInInspector] _CloudsLayer("Bottom, top, fade distance", Vector) = (1200, 2100, 30000, 0)
        [HideInInspector] _CloudsShape("Coverage, density, 1/size, detail", Vector) = (0.5, 1, 0.000333, 0.35)
        [HideInInspector] _CloudsDetailScale("Detail scale", Float) = 4
        [HideInInspector] _CloudsWind("Wind (metres per second)", Vector) = (10, 0, 0, 0)
        [HideInInspector] _CloudsLight("Sun, ambient, absorption, silver", Vector) = (1.2, 1, 1, 0.7)
        [HideInInspector] _CloudsLightTint("Sun tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _CloudsShadowTint("Shadow tint", Color) = (1, 1, 1, 1)
        [HideInInspector] _CloudsSteps("Steps, light steps, brightness limit", Vector) = (64, 5, 0.95, 0)
        [HideInInspector] _CloudsStyle("Picture divisor, erosion (0 or 1)", Vector) = (2, 1, 0, 0)
        [HideInInspector] [NoScaleOffset] _CloudsNoise("Baked noise (3D)", 3D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        ZTest Always
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
        #include "./SoftLimit.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _CloudsLayer;
            float4 _CloudsShape;
            float _CloudsDetailScale;
            float4 _CloudsWind;
            float4 _CloudsLight;
            float4 _CloudsLightTint;
            float4 _CloudsShadowTint;
            float4 _CloudsSteps;
            float4 _CloudsStyle;
        CBUFFER_END

        TEXTURE2D(_CloudsTexture);
        float4 _CloudsNightLight;
        TEXTURE3D(_CloudsNoise);
        SAMPLER(sampler_linear_repeat);
        SAMPLER(sampler_linear_clamp);

        // How much of the view a metre of the densest cloud takes away. Tuned so a thick cloud of the default layer is nearly opaque.
        static const float Extinction = 0.012;
        // The same for the light on its way to the sun. Lower than the view's: a cloud that hides the sky still lets plenty of light through.
        static const float LightExtinction = 0.0045;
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

        // ---- Noise: read from the baked 3D texture (see CloudsNoiseGenerator). R big billowy shapes, G fine shapes. ----
        // One tile of the texture is four cells wide, so a cell is one unit of the cloud size.

        float4 Noise(float3 p)
        {
            return SAMPLE_TEXTURE3D_LOD(_CloudsNoise, sampler_linear_repeat, p * 0.25, 0);
        }

        // ---- The cloud: how dense the air is at a point (0 to 1, times the density setting) ----

        float CloudDensity(float3 positionWS, float height01, bool isCheap)
        {
            float coverage = _CloudsShape.x;
            float densityScale = _CloudsShape.y;
            float inverseSize = _CloudsShape.z;
            float detail = _CloudsShape.w;

            float3 p = (positionWS + _CloudsWind.xyz) * inverseSize;
            float shape = Noise(p).r;

            // Flat bottom that rounds off, and a top that thins out.
            float profile = smoothstep(0.0, 0.14, height01) * smoothstep(1.0, 0.45, height01);
            // More coverage lowers the line the noise has to rise above to become cloud.
            float threshold = lerp(0.72, 0.28, coverage);
            // The last tenth closes the sky: at full coverage no gap of blue is left.
            threshold = lerp(threshold, 0.02, saturate((coverage - 0.9) * 10.0));
            float density = saturate((shape - threshold) * 2.6) * profile;

            if (!isCheap && _CloudsStyle.y > 0.5 && density > 0.0)
            {
                // The small shapes eat into the edges more than the middle.
                float erosion = Noise(p * _CloudsDetailScale + float3(0.0, _Time.y * 0.02, 0.0)).g;
                density = saturate(density - erosion * detail * (1.0 - density) * 0.7);
            }
            return density * densityScale;
        }

        // How much of the sun's light gets through a stretch of cloud. Light that scatters inside the cloud keeps reaching the inside, so
        // this adds three versions of Beer's law, each one going deeper and each one weaker, and the middle of a cloud is never black.
        float LightEnergy(float opticalDepth)
        {
            float energy = 0.0;
            float weight = 1.0;
            float total = 0.0;
            [unroll]
            for (int i = 0; i < 3; i++)
            {
                energy += weight * exp(-opticalDepth * pow(0.5, i));
                total += weight;
                weight *= 0.5;
            }
            return energy / total;
        }

        float HenyeyGreenstein(float cosine, float g)
        {
            float g2 = g * g;
            return (1.0 - g2) / (4.0 * PI * pow(abs(1.0 + g2 - 2.0 * g * cosine), 1.5));
        }

        bool IsSkyDepth(float2 uv)
        {
            float depth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                return depth < 0.000001;
            #else
                return depth > 0.999999;
            #endif
        }

        // True where the whole pixel of the small picture is behind geometry, so there is no sky to draw there. A pixel bigger than one screen
        // pixel is checked at its centre and its four corners, so the edge of a wall does not lose a sliver of cloud.
        bool IsHidden(float2 uv)
        {
            if (IsSkyDepth(uv))
            {
                return false;
            }
            float divisor = _CloudsStyle.x;
            if (divisor > 1.5)
            {
                float2 reach = 0.5 * divisor / _ScreenParams.xy;
                if (IsSkyDepth(uv + reach) || IsSkyDepth(uv - reach) || IsSkyDepth(uv + float2(reach.x, -reach.y)) || IsSkyDepth(uv + float2(-reach.x, reach.y)))
                {
                    return false;
                }
            }
            return true;
        }

        ENDHLSL

        // Pass 0: march through the layer, for each pixel of the small picture.
        Pass
        {
            Name "Clouds March"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment MarchFrag

            float4 MarchFrag(Varyings input) : SV_Target
            {
                if (IsHidden(input.uv))
                {
                    return float4(0, 0, 0, 1);
                }
                float3 cameraPosition = _WorldSpaceCameraPos;
                float3 farPosition = ComputeWorldSpacePosition(input.uv, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                float3 direction = normalize(farPosition - cameraPosition);

                float bottom = _CloudsLayer.x;
                float top = _CloudsLayer.y;
                float fadeDistance = _CloudsLayer.z;

                // Clouds are in the sky above the camera: rays that go down, or a camera above the layer, see none.
                if (direction.y < 0.003 || cameraPosition.y > top)
                {
                    return float4(0, 0, 0, 1);
                }
                float start = max(0.0, (bottom - cameraPosition.y) / direction.y);
                float end = (top - cameraPosition.y) / direction.y;
                if (start > fadeDistance)
                {
                    return float4(0, 0, 0, 1);
                }
                // A ray that grazes the layer would cross a huge length: keep the steps small enough to still see shapes.
                end = min(end, start + 8000.0);

                int steps = (int)_CloudsSteps.x;
                int lightSteps = (int)_CloudsSteps.y;
                float stepLength = (end - start) / steps;
                float jitter = InterleavedGradientNoise(input.positionCS.xy, 0);
                float distance = start + stepLength * jitter;

                Light sun = GetMainLight();
                // Optional: a script can set the global _CloudsNightLight (rgb) to light the clouds with a moon. Not set = black.
                float3 sunColor = (sun.color + _CloudsNightLight.rgb) * _CloudsLightTint.rgb * _CloudsLight.x;
                float cosine = dot(direction, sun.direction);
                float silver = _CloudsLight.w;
                // Light scatters mostly forward (the bright rim around the sun) and a bit backward; silver makes the forward lobe sharper.
                float phase = lerp(HenyeyGreenstein(cosine, -0.3), HenyeyGreenstein(cosine, lerp(0.4, 0.9, silver)), 0.5) * 4.0 * PI;
                float3 ambientTop = SampleSH(float3(0, 1, 0));
                float3 ambientBottom = SampleSH(float3(0, -1, 0));
                float3 ambientTint = _CloudsShadowTint.rgb * _CloudsLight.y;
                float absorption = _CloudsLight.z;

                float lightStepLength = (top - bottom) * 0.45 / lightSteps;
                float layerHeight = top - bottom;

                float3 scattered = 0.0;
                float transmittance = 1.0;
                [loop]
                for (int i = 0; i < steps; i++)
                {
                    float3 position = cameraPosition + direction * distance;
                    float height01 = saturate((position.y - bottom) / layerHeight);
                    float density = CloudDensity(position, height01, false);
                    if (density > 0.002)
                    {
                        // How much cloud lies between this point and the sun.
                        float lightDepth = 0.0;
                        for (int k = 1; k <= lightSteps; k++)
                        {
                            float3 lightPosition = position + sun.direction * (lightStepLength * k);
                            float lightHeight = saturate((lightPosition.y - bottom) / layerHeight);
                            lightDepth += CloudDensity(lightPosition, lightHeight, true) * lightStepLength;
                        }
                        float opticalDepth = lightDepth * LightExtinction * absorption;
                        float powder = 1.0 - exp(-opticalDepth * 2.0);
                        // The inside gets darker, but never black; the powder term keeps the sunny edge from looking flat.
                        float energy = LightEnergy(opticalDepth) * lerp(1.0, powder * 2.0, 0.35);

                        float stepAbsorbed = 1.0 - exp(-density * Extinction * stepLength);
                        float weight = transmittance * stepAbsorbed;
                        float3 ambient = lerp(ambientBottom, ambientTop, height01) * ambientTint * (0.35 + 0.65 * height01);
                        float3 light = sunColor * energy * phase + ambient;
                        scattered += weight * light;
                        transmittance *= 1.0 - stepAbsorbed;
                        if (transmittance < 0.01)
                        {
                            break;
                        }
                    }
                    distance += stepLength;
                }

                // Far away, and low on the horizon, the clouds melt into the sky.
                float fade = saturate(1.0 - start / fadeDistance);
                fade = fade * fade * (3.0 - 2.0 * fade) * smoothstep(0.003, 0.08, direction.y);

                return float4(SoftLimit(scattered, transmittance, _CloudsSteps.z) * fade, lerp(1.0, transmittance, fade));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Clouds Blur Horizontal"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment BlurFrag

            #include "./DepthBlur.hlsl"

            float4 BlurFrag(Varyings input) : SV_Target
            {
                return DepthBlur(input.uv, float2(1.0, 0.0), 2);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Clouds Blur Vertical"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment BlurFrag

            #include "./DepthBlur.hlsl"

            float4 BlurFrag(Varyings input) : SV_Target
            {
                return DepthBlur(input.uv, float2(0.0, 1.0), 2);
            }
            ENDHLSL
        }

        // Last pass: lay the picture of the clouds over the camera's colour, on the sky only.
        Pass
        {
            Name "Clouds Composite"
            // The result is clouds light + what was there * how much sky shows through.
            Blend One SrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CompositeFrag

            float4 CompositeFrag(Varyings input) : SV_Target
            {
                float depth = SampleSceneDepth(input.uv);
                #if UNITY_REVERSED_Z
                    bool isSky = depth < 0.000001;
                #else
                    bool isSky = depth > 0.999999;
                #endif
                if (!isSky)
                {
                    return float4(0, 0, 0, 1);
                }
                return SAMPLE_TEXTURE2D(_CloudsTexture, sampler_linear_clamp, input.uv);
            }
            ENDHLSL
        }
    }
}
