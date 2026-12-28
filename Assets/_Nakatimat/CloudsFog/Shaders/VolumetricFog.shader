// Volumetric fog, drawn by VolumetricFogRendererFeature.
// The view is cut into a grid of cells ("froxels"): small tiles of the screen times 64 slices of depth, thin near the camera and
// thick far away. The 64 slices are laid side by side in one 2D picture (8 x 8), so no compute shader is needed.
//   Scatter    for each cell: how much fog there is and how much light it sends to the camera, mixed with the cell of the frames
//              before (a different depth inside the cell every frame, so the accumulation sees more than one point).
//   Integrate  for each cell: everything between the camera and the far side of the cell, added up.
//   Composite  for each screen pixel: reads the integrated grid at the depth of the scene, so edges stay sharp.
// The blur and god rays passes draw the screen space rays (Mitchell, GPU Gems 3, chapter 13).
// Ideas (see the README): froxel volumetric fog (Wronski, 2014; Hillaire, 2015), Beer-Lambert extinction, Henyey-Greenstein
// phase, Jimenez (2014) interleaved gradient noise. All code written for this project.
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

        // Set by anything that puts the camera where there is no air: the fog and its rays are not drawn.
        float _AirEffectsOff;

        #define FOG_SLICES 64
        #define FOG_COLUMNS 8

        float4 _FogGrid;       // tile width, tile height (cells), 0, 0
        float4 _FogDepthRange; // near, far (view depth, metres)

        // View depth of a point of the grid, s from 0 (near) to 1 (far): slices are thin near the camera.
        float SliceDepth(float s)
        {
            return _FogDepthRange.x + (_FogDepthRange.y - _FogDepthRange.x) * s * s;
        }

        float DepthToSlice(float depth)
        {
            return sqrt(saturate((depth - _FogDepthRange.x) / (_FogDepthRange.y - _FogDepthRange.x)));
        }

        // Where a slice sits in the picture. uv is inside the slice; it is kept half a cell from the border, so neighbours do not mix.
        float2 AtlasUV(float2 uv, int slice)
        {
            float2 inside = clamp(uv, 0.5 / _FogGrid.xy, 1.0 - 0.5 / _FogGrid.xy);
            return (inside + float2((uint)slice % FOG_COLUMNS, (uint)slice / FOG_COLUMNS)) / FOG_COLUMNS;
        }

        // The cell of the grid this pixel of the atlas is: its place on screen and its slice.
        void AtlasCell(float2 pixel, out float2 uv, out int slice)
        {
            uint2 cell = uint2(pixel);
            uint2 size = uint2(_FogGrid.xy);
            uint2 tile = cell / size;
            slice = tile.y * FOG_COLUMNS + tile.x;
            uv = (float2(cell % size) + 0.5) / _FogGrid.xy;
        }
        ENDHLSL

        Pass
        {
            Name "Fog Scatter"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ScatterFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

            float4 _FogAlbedo;
            float4 _FogShape;          // density, base height, height falloff, max distance
            float4 _FogLight;          // sun, ambient, local lights, anisotropy
            float4 _FogNoiseSettings;  // amount, 1 / size, unused, brightness limit
            float4 _FogWind;           // metres travelled
            TEXTURE3D(_FogNoise);
            SAMPLER(sampler_linear_repeat);
            SAMPLER(sampler_linear_clamp);

            TEXTURE2D(_FogHistory);
            float4x4 _FogPreviousViewProjection;
            float _FogHistoryWeight;
            float _FogFrame;

            // Metres of view depth the light sample keeps in front of a surface, clear of the surface's own shadow.
            #define SURFACE_GAP 0.05
            // How many slices behind a surface still sample in front of it.
            #define BEHIND_SLICES 3.0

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
                // Under a cloud the air is in its shade too.
                #if defined(_LIGHT_COOKIES)
                    sun.color *= SampleMainLightCookie(positionWS);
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

            // The history grid, read between two slices.
            float4 SampleHistory(float2 uv, float s)
            {
                float z = clamp(s * FOG_SLICES - 0.5, 0.0, FOG_SLICES - 1.0);
                int low = (int)z;
                int high = min(low + 1, FOG_SLICES - 1);
                float4 a = SAMPLE_TEXTURE2D_LOD(_FogHistory, sampler_linear_clamp, AtlasUV(uv, low), 0);
                float4 b = SAMPLE_TEXTURE2D_LOD(_FogHistory, sampler_linear_clamp, AtlasUV(uv, high), 0);
                return lerp(a, b, z - low);
            }

            // rgb = light the fog of this cell sends to the camera per metre, a = how much fog there is per metre.
            float4 ScatterFrag(Varyings input) : SV_Target
            {
                float2 uv;
                int slice;
                AtlasCell(input.uv * _FogGrid.xy * FOG_COLUMNS, uv, slice);

                float3 farPosition = ComputeWorldSpacePosition(uv, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                float3 direction = normalize(farPosition - _WorldSpaceCameraPos);
                // Metres along this ray for each metre of view depth.
                float stretch = 1.0 / max(dot(direction, -UNITY_MATRIX_V[2].xyz), 0.01);

                // A different depth inside the cell every frame.
                float jitter = _FogHistoryWeight > 0.0
                    ? frac(InterleavedGradientNoise(input.positionCS.xy, 0) + _FogFrame * 0.618034)
                    : 0.5;
                float depth = SliceDepth((slice + jitter) / FOG_SLICES);
                // And a different place across the cell, so shadow edges do not come out as steps of one cell.
                float2 offset = _FogHistoryWeight > 0.0 ? frac(_FogFrame * float2(0.754878, 0.569840)) - 0.5 : 0.0;
                // A cell at a surface must not take its light from the other side of it: the light of a lit outside would
                // leak through a wall, once per slice, as stripes. Its sample stays in front of the surface. This also holds
                // for the cells just behind, which the picture mixes in with their neighbours on a wall seen at an angle.
                float nearDepth = SliceDepth((float)slice / FOG_SLICES);
                float thickness = SliceDepth((slice + 1.0) / FOG_SLICES) - nearDepth;
                float surface = LinearEyeDepth(SampleSceneDepth(uv + offset / _FogGrid.xy), _ZBufferParams) - SURFACE_GAP;
                if (surface < nearDepth + thickness && surface > nearDepth - BEHIND_SLICES * thickness)
                {
                    depth = lerp(min(nearDepth, surface - 0.5 * thickness), surface, jitter);
                }
                float3 sampleFar = ComputeWorldSpacePosition(uv + offset / _FogGrid.xy, UNITY_RAW_FAR_CLIP_VALUE, UNITY_MATRIX_I_VP);
                float3 sampleDirection = normalize(sampleFar - _WorldSpaceCameraPos);
                float3 positionWS = _WorldSpaceCameraPos + sampleDirection * (depth * stretch);

                float density = Density(positionWS);
                float4 current = float4(0, 0, 0, density);
                if (density > 0.0001)
                {
                    float3 light = max(SampleSH(float3(0, 0, 0)), 0.0) * _FogLight.y + MainLightAt(positionWS, sampleDirection);
                    if (_FogLight.z > 0.0)
                    {
                        light += LocalLightsAt(positionWS, sampleDirection, uv);
                    }
                    current.rgb = light * _FogAlbedo.rgb * density;
                }

                // The same cell in the last frame: where its centre was on screen and how deep.
                float3 centre = _WorldSpaceCameraPos + direction * (SliceDepth((slice + 0.5) / FOG_SLICES) * stretch);
                float previousDepth = mul(_FogPreviousViewProjection, float4(centre, 1.0)).w;
                float2 previousUV = ComputeNormalizedDeviceCoordinates(centre, _FogPreviousViewProjection);
                bool wasSeen = previousDepth > _FogDepthRange.x && previousDepth < _FogDepthRange.y
                    && all(previousUV > 0.0) && all(previousUV < 1.0);
                if (wasSeen && _FogHistoryWeight > 0.0)
                {
                    current = lerp(current, SampleHistory(previousUV, DepthToSlice(previousDepth)), _FogHistoryWeight);
                }
                return current;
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

            #include "./SoftLimit.hlsl"

            TEXTURE2D(_FogTexture);
            SAMPLER(sampler_linear_clamp);
            float _FogMaxBrightness;
            float _FogOpacity;

            // The integrated grid holds, for each slice, the fog up to its far side.
            float4 SampleSlice(float2 uv, int slice)
            {
                if (slice < 0)
                {
                    return float4(0, 0, 0, 1);
                }
                return SAMPLE_TEXTURE2D_LOD(_FogTexture, sampler_linear_clamp, AtlasUV(uv, slice), 0);
            }

            float4 CompositeFrag(Varyings input) : SV_Target
            {
                if (_AirEffectsOff > 0.5)
                {
                    return float4(0, 0, 0, 1);
                }
                float depth = LinearEyeDepth(SampleSceneDepth(input.uv), _ZBufferParams);
                float z = DepthToSlice(min(depth, _FogDepthRange.y)) * FOG_SLICES - 1.0;
                int low = (int)floor(z);
                float4 fog = lerp(SampleSlice(input.uv, low), SampleSlice(input.uv, min(low + 1, FOG_SLICES - 1)), z - low);
                return float4(SoftLimit(fog.rgb, fog.a, _FogMaxBrightness) * _FogOpacity, lerp(1.0, fog.a, _FogOpacity));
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

            #define RAY_SAMPLES 32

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
                if (_AirEffectsOff > 0.5)
                {
                    return 0.0;
                }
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
