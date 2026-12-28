// Volumetric clouds: one flat layer between two altitudes (metres), drawn by VolumetricCloudsRendererFeature.
// Pass 0 marches a ray through the layer for every pixel of a smaller picture and stores the light the clouds send to the eye (rgb) and
// how much of the sky still shows through (alpha). Two passes blur it, one mixes it with the frames before, and the last one lays that picture over the camera colour, only where the depth says "sky".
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
        [HideInInspector] [NoScaleOffset] _CloudsShapeNoise("Shape noise (3D)", 3D) = "white" {}
        [HideInInspector] [NoScaleOffset] _CloudsDetailNoise("Detail noise (3D)", 3D) = "white" {}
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
        TEXTURE3D(_CloudsShapeNoise);
        TEXTURE3D(_CloudsDetailNoise);
        float _CloudsFrame;
        SAMPLER(sampler_linear_repeat);
        SAMPLER(sampler_linear_clamp);

        // How much of the view a metre of the densest cloud takes away. Tuned so a thick cloud of the default layer is nearly opaque.
        static const float Extinction = 0.012;
        // The same for the light on its way to the sun. Lower than the view's: a cloud that hides the sky still lets plenty of light through.
        static const float LightExtinction = 0.008;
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

        // The clouds lie on a very large ball, so far away they come down to meet the horizon.
        static const float PlanetRadius = 600000.0;

        // Altitude above the ground of the ball, for a point not too far from the camera (compared with the radius).
        float Altitude(float3 positionWS)
        {
            float2 away = positionWS.xz - _WorldSpaceCameraPos.xz;
            return positionWS.y + dot(away, away) / (2.0 * PlanetRadius);
        }

        // How far a ray goes before it reaches an altitude above the camera.
        float DistanceToAltitude(float3 direction, float altitude)
        {
            float a = (1.0 - direction.y * direction.y) / (2.0 * PlanetRadius);
            float c = _WorldSpaceCameraPos.y - altitude;
            return -2.0 * c / (direction.y + sqrt(max(direction.y * direction.y - 4.0 * a * c, 0.0)));
        }

        // ---- The cloud: how dense the air is at a point (0 to 1, times the density setting) ----
        // Shape and detail noises are equalised: every value from 0 to 1 is as common as any other.

        float CloudDensity(float3 positionWS, float height01, bool isCheap, float mip)
        {
            float coverage = _CloudsShape.x;
            float densityScale = _CloudsShape.y;
            float inverseSize = _CloudsShape.z;
            float detail = _CloudsShape.w;

            // One tile of the shape noise is four "cloud sizes" wide.
            float3 p = (positionWS + _CloudsWind.xyz) * inverseSize * 0.25;
            float shape = SAMPLE_TEXTURE3D_LOD(_CloudsShapeNoise, sampler_linear_repeat, p, mip).r;

            // Flat bottom that rounds off, and a top that thins out.
            float profile = smoothstep(0.0, 0.1, height01) * smoothstep(1.0, 0.35, height01);
            float threshold = 1.0 - coverage * 0.75;
            // The last tenth closes the sky.
            threshold = lerp(threshold, -0.2, saturate((coverage - 0.9) * 10.0));
            float density = saturate((shape * profile - threshold) / max(1.0 - threshold, 0.05) * 2.4);

            if (!isCheap && _CloudsStyle.y > 0.5 && density > 0.0)
            {
                float3 q = p * _CloudsDetailScale + float3(0.0, _Time.y * 0.004, 0.0);
                // Two sizes of puffs: the big ones shape the edge, the small ones roughen it.
                float cells = SAMPLE_TEXTURE3D_LOD(_CloudsDetailNoise, sampler_linear_repeat, q, mip).r * 0.65
                    + SAMPLE_TEXTURE3D_LOD(_CloudsDetailNoise, sampler_linear_repeat, q * 2.9 + 0.31, mip).r * 0.35;
                // Wispy underneath, round like cauliflower higher up (Schneider, 2015).
                float erosion = lerp(cells, 1.0 - cells, saturate(height01 * 4.0)) * detail * 0.6;
                density = saturate((density - erosion) / max(1.0 - erosion, 0.05));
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
                if (direction.y < 0.0 || cameraPosition.y > bottom)
                {
                    return float4(0, 0, 0, 1);
                }
                float start = DistanceToAltitude(direction, bottom);
                float end = DistanceToAltitude(direction, top);
                if (start > fadeDistance)
                {
                    return float4(0, 0, 0, 1);
                }
                // A ray that grazes the layer would cross a huge length: keep the steps small enough to still see shapes.
                end = min(end, start + 8000.0);

                int steps = (int)_CloudsSteps.x;
                int lightSteps = (int)_CloudsSteps.y;
                float stepLength = (end - start) / steps;
                // A different offset every frame: the temporal pass averages them.
                float jitter = InterleavedGradientNoise(input.positionCS.xy, (int)_CloudsFrame);
                // Smaller noise levels far away, so the horizon does not sparkle.
                float mip = saturate(start / fadeDistance * 4.0) * 2.0;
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
                    float height01 = saturate((Altitude(position) - bottom) / layerHeight);
                    float density = CloudDensity(position, height01, false, mip);
                    if (density > 0.002)
                    {
                        // How much cloud lies between this point and the sun.
                        float lightDepth = 0.0;
                        for (int k = 1; k <= lightSteps; k++)
                        {
                            float3 lightPosition = position + sun.direction * (lightStepLength * k);
                            float lightHeight = saturate((Altitude(lightPosition) - bottom) / layerHeight);
                            lightDepth += CloudDensity(lightPosition, lightHeight, true, mip) * lightStepLength;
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
                fade = fade * fade * (3.0 - 2.0 * fade) * smoothstep(0.0, 0.02, direction.y);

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
                return DepthBlur(input.uv, float2(1.0, 0.0), 1);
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
                return DepthBlur(input.uv, float2(0.0, 1.0), 1);
            }
            ENDHLSL
        }

        // Mixes this frame with the frames before, moved to where the clouds are now. The grain of the march averages out.
        Pass
        {
            Name "Clouds Temporal"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment TemporalFrag

            TEXTURE2D(_BlurSource);
            TEXTURE2D(_CloudsHistory);
            SAMPLER(sampler_point_clamp);
            float4x4 _CloudsPreviousViewProjection;
            float4 _CloudsWindDelta;
            float _CloudsHistoryWeight;

            float4 TemporalFrag(Varyings input) : SV_Target
            {
                float4 current = SAMPLE_TEXTURE2D_LOD(_BlurSource, sampler_point_clamp, input.uv, 0);
                float3 farPosition = ComputeWorldSpacePosition(input.uv, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                float3 direction = normalize(farPosition - _WorldSpaceCameraPos);
                if (_CloudsHistoryWeight <= 0.0 || direction.y <= 0.0)
                {
                    return current;
                }

                // Where this piece of cloud was on screen in the last frame: the camera and the wind have both moved.
                float3 cloud = _WorldSpaceCameraPos + direction * DistanceToAltitude(direction, _CloudsLayer.x);
                float2 previousUV = ComputeNormalizedDeviceCoordinates(cloud + _CloudsWindDelta.xyz, _CloudsPreviousViewProjection);
                if (any(previousUV < 0.0) || any(previousUV > 1.0))
                {
                    return current;
                }

                // The old colour may not stray from what is around this pixel now, so nothing leaves a trail.
                float2 texel = float2(abs(ddx(input.uv.x)), abs(ddy(input.uv.y)));
                float4 low = current;
                float4 high = current;
                for (int y = -1; y <= 1; y++)
                {
                    for (int x = -1; x <= 1; x++)
                    {
                        float4 near = SAMPLE_TEXTURE2D_LOD(_BlurSource, sampler_point_clamp, input.uv + texel * float2(x, y) * 2.0, 0);
                        low = min(low, near);
                        high = max(high, near);
                    }
                }
                float4 history = SAMPLE_TEXTURE2D_LOD(_CloudsHistory, sampler_linear_clamp, previousUV, 0);
                return lerp(current, clamp(history, low, high), _CloudsHistoryWeight);
            }
            ENDHLSL
        }

        // The shade the clouds throw on the ground, as the sun's light cookie: each texel is one ray toward the sun, and keeps
        // how much light gets through the layer along it.
        Pass
        {
            Name "Clouds Ground Shadow"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ShadowFrag

            float4 _CloudsShadowOrigin;     // the sun's position, metres covered by the picture
            float4 _CloudsShadowRight;      // the sun's axes
            float4 _CloudsShadowUp;
            float4 _CloudsShadowToSun;
            float4 _CloudsShadowSetup;      // offset of the cookie, strength, how many times smaller than the clouds the patches are

            float4 ShadowFrag(Varyings input) : SV_Target
            {
                float3 toSun = _CloudsShadowToSun.xyz;
                // A sun at the horizon would cross the layer for tens of kilometres: no shade then.
                float height = saturate((toSun.y - 0.03) * 10.0);
                if (height <= 0.0)
                {
                    return 1.0;
                }
                float2 local = (input.uv - 0.5) * _CloudsShadowOrigin.w + _CloudsShadowSetup.xy;
                float3 origin = _CloudsShadowOrigin.xyz + _CloudsShadowRight.xyz * local.x + _CloudsShadowUp.xyz * local.y;
                float bottom = _CloudsLayer.x;
                float layer = _CloudsLayer.y - bottom;
                // The ground point of this ray. The patches can be made smaller than the clouds of the sky, or a small map would be
                // all in the sun or all in the shade: the place is stretched, the ray through the layer stays as it is.
                // The wind is not stretched with it, so small patches also drift slower, in step with the calm look of the sky.
                origin -= toSun * (origin.y / toSun.y);
                origin.xz *= _CloudsShadowSetup.w;
                float start = bottom / toSun.y;
                float stepLength = layer / toSun.y / 12.0;
                float depth = 0.0;
                [loop]
                for (int i = 0; i < 12; i++)
                {
                    float3 position = origin + toSun * (start + stepLength * (i + 0.5));
                    depth += CloudDensity(position, (i + 0.5) / 12.0, true, 1.0) * stepLength;
                }
                float through = exp(-depth * Extinction * 2.0 * _CloudsLight.z);    // darker than inside the cloud: it has to read on the ground
                return lerp(1.0, through, _CloudsShadowSetup.z * height);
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
