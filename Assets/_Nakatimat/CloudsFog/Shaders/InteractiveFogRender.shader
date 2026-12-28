// Draws the reacting fog (InteractiveFog.cs) by walking a ray through its box for every pixel of a half size picture: finer than
// the fog grid of the rest of the air, which is too coarse for a layer half a metre thick. Pass 0 marches, pass 1 lays it over
// the camera, choosing the neighbours of each pixel that are at its depth so edges stay clean.
Shader "Hidden/nakatimat/Fog/Interactive Fog"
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
        ENDHLSL

        Pass
        {
            Name "Interactive Fog March"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment MarchFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
            #include "./FogTransparent.hlsl"

            #define STEPS 80

            TEXTURE2D(_InteractiveFogMap);          // fog over each cell (r low, g high) and the ground under it (b): InteractiveFog.compute
            TEXTURE2D(_InteractiveFogDrag);         // how far bodies carried the drawing over each cell (x, z, metres)
            float4 _InteractiveFogDragBox;          // corner x, z of the simulated box, 1 / its width, 1 / its depth
            TEXTURE3D(_FogNoise);
            SAMPLER(sampler_linear_clamp);
            SAMPLER(sampler_linear_repeat);
            float4 _InteractiveFogMin;
            float4 _InteractiveFogInverseSize;
            float4 _InteractiveFogLook;     // density, height of the layer (m), glow, puffiness
            float4 _InteractiveFogColor;
            float4 _InteractiveFogWind;     // drift of the room's air (x, z, m/s)
            // From the fog volume of the air (VolumetricFogPass), so both fogs are lit and tinted alike.
            float4 _VolumetricFogLight;     // sun, ambient, local lights, anisotropy
            float4 _VolumetricFogTint;

            float Noise(float3 p)
            {
                return SAMPLE_TEXTURE3D_LOD(_FogNoise, sampler_linear_repeat, p, 0).r;
            }

            // The ragged detail that eats into the banks: two sizes sliding past each other, slowly rising.
            float Detail(float3 p)
            {
                float3 wind = float3(_InteractiveFogWind.x, 0.0, _InteractiveFogWind.y) * _Time.y;
                float big = Noise((p - wind * 1.3 - float3(0.0, 0.03 * _Time.y, 0.0)) * 1.1);
                float small = Noise((p - wind * 0.6 - float3(0.05 * _Time.y, 0.06 * _Time.y, 0.0)) * 2.7);
                return saturate((big * 0.6 + small * 0.4 - 0.38) / 0.25);
            }

            // The fog and the ground under a point; far above any ground outside the box.
            float4 Cell(float3 positionWS)
            {
                float2 uv = (positionWS.xz - _InteractiveFogMin.xz) * _InteractiveFogInverseSize.xz;
                if (any(uv <= 0.0) || any(uv >= 1.0))
                {
                    return float4(0.0, 0.0, -10000.0, 0.0);
                }
                return SAMPLE_TEXTURE2D_LOD(_InteractiveFogMap, sampler_linear_clamp, uv, 0);
            }

            // The smooth body of the fog at a point: its amount, and how deep under its top the point is.
            float Body(float3 positionWS, float4 cell)
            {
                float height = positionWS.y - cell.b;
                float layer = _InteractiveFogLook.y;
                if (height < -0.05 || height >= layer)
                {
                    return 0.0;
                }
                float amount = lerp(cell.r, cell.g, saturate(height / layer));
                float top = layer * (0.3 + 0.7 * amount);
                if (amount <= 0.001 || height >= top)
                {
                    return 0.0;
                }
                return amount * saturate((top - height) / (top * 0.7));
            }

            // Where the wisps seen at a point came from, before the bodies carried them there.
            float3 Undragged(float3 positionWS)
            {
                float2 uv = (positionWS.xz - _InteractiveFogDragBox.xy) * _InteractiveFogDragBox.zw;
                if (any(uv <= 0.0) || any(uv >= 1.0))
                {
                    return positionWS;
                }
                float2 drag = SAMPLE_TEXTURE2D_LOD(_InteractiveFogDrag, sampler_linear_clamp, uv, 0).xy;
                return positionWS - float3(drag.x, 0.0, drag.y);
            }

            // The body frayed by the detail.
            // Far away the frays are finer than the steps of the march and would flicker, so they give way to their average.
            float Density(float3 positionWS, float4 cell, float distanceHere)
            {
                float shape = Body(positionWS, cell);
                if (shape <= 0.0)
                {
                    return 0.0;
                }
                float detail = lerp(Detail(Undragged(positionWS)), 0.55, saturate((distanceHere - 10.0) / 25.0));
                float eaten = (1.0 - detail) * _InteractiveFogLook.w * 0.8;
                return saturate((shape - eaten) / max(1.0 - eaten, 0.05));
            }

            float4 MarchFrag(Varyings input) : SV_Target
            {
                float depth = SampleSceneDepth(input.uv);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, depth);
                #endif
                float3 scene = ComputeWorldSpacePosition(input.uv, depth, UNITY_MATRIX_I_VP);
                float3 toScene = scene - _WorldSpaceCameraPos;
                float sceneDistance = length(toScene);
                float3 direction = toScene / sceneDistance;

                // The ray against the box, cut at the highest the fog can stand.
                float3 safe = float3(direction.x >= 0.0 ? 1.0 : -1.0, direction.y >= 0.0 ? 1.0 : -1.0, direction.z >= 0.0 ? 1.0 : -1.0)
                    * max(abs(direction), 1e-4);
                float3 boxMax = _InteractiveFogMin.xyz + 1.0 / _InteractiveFogInverseSize.xyz;
                float3 low = (_InteractiveFogMin.xyz - _WorldSpaceCameraPos) / safe;
                float3 high = (boxMax - _WorldSpaceCameraPos) / safe;
                float3 near3 = min(low, high), far3 = max(low, high);
                float start = max(max(near3.x, max(near3.y, near3.z)), 0.0);
                float end = min(min(far3.x, min(far3.y, far3.z)), sceneDistance);
                if (end <= start)
                {
                    return float4(0, 0, 0, 1);
                }

                float t = start + 0.06 * InterleavedGradientNoise(input.positionCS.xy, 0);
                Light sun = GetMainLight();
                // With no air fog on this camera, the values it would have in the stone room.
                bool hasAir = _VolumetricFogOn > 0.5;
                float4 volume = hasAir ? _VolumetricFogLight : float4(1.6, 2.5, 1.2, 0.45);
                float3 tint = _InteractiveFogColor.rgb;
                if (hasAir)
                {
                    tint *= _VolumetricFogTint.rgb / max(max(_VolumetricFogTint.r, _VolumetricFogTint.g), max(_VolumetricFogTint.b, 0.001));
                }
                // The fog gathers the light of the whole room, more than a wall turned one way does.
                float3 ambient = max(SampleSH(float3(0, 1, 0)), 0.0) * (volume.y * 1.55) + _InteractiveFogLook.z;
                float3 light = 0.0;
                float through = 1.0;
                float depthSum = 0.0;
                float lastAbove = -1.0;     // where the ray last was over the fog, -1 when it is inside
                [loop]
                for (int i = 0; i < STEPS && t < end && through > 0.02; i++)
                {
                    float3 positionWS = _WorldSpaceCameraPos + direction * t;
                    float4 cell = Cell(positionWS);
                    float above = positionWS.y - cell.b - _InteractiveFogLook.y;
                    // High over the fog the ray takes long strides; inside it short ones, a little longer with distance.
                    if (above > 0.0)
                    {
                        lastAbove = t;
                        t += clamp(above * 0.7, max(0.08, t * 0.025), 4.0);
                        continue;
                    }
                    // A long stride lands anywhere inside the fog, a different place each time the camera moves. Find the
                    // surface between the two, so it holds still.
                    if (lastAbove >= 0.0)
                    {
                        float low = lastAbove, high = t;
                        for (int j = 0; j < 4; j++)
                        {
                            float middle = (low + high) * 0.5;
                            float3 at = _WorldSpaceCameraPos + direction * middle;
                            if (at.y - Cell(at).b - _InteractiveFogLook.y > 0.0) { low = middle; } else { high = middle; }
                        }
                        t = high + max(0.06, high * 0.018) * InterleavedGradientNoise(input.positionCS.xy, 0);
                        lastAbove = -1.0;
                        continue;
                    }
                    float stepLength = max(0.06, t * 0.018);
                    float distanceHere = t;
                    t += stepLength;
                    float density = Density(positionWS, cell, distanceHere) * _InteractiveFogLook.x;
                    if (density <= 0.01)
                    {
                        continue;
                    }
                    // How much fog lies above and toward the sun: what gives the layer its shape.
                    // One look up toward the light for all lamps: what a puff hides from itself.
                    float sunward = Body(positionWS + normalize(sun.direction + float3(0, 1, 0)) * 0.15, cell) * 0.7 * _InteractiveFogLook.x;

                    float shadow = 1.0;
                    #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                        shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS));
                    #endif
                    float3 sunColor = sun.color * volume.x;
                    #if defined(_LIGHT_COOKIES)
                        sunColor *= SampleMainLightCookie(positionWS);
                    #endif
                    float forward = 0.6 + 0.9 * pow(saturate(dot(direction, sun.direction)), 4.0);
                    // Bright hills, dim hollows: by the height above the floor, or every first touch of the surface looks the same.
                    float height = saturate((positionWS.y - cell.b) / _InteractiveFogLook.y);
                    float crest = lerp(0.55, 1.7, height) * lerp(1.0, 0.45, saturate(sunward * 0.35));
                    float3 received = ambient * crest + sunColor * (shadow * exp(-sunward * 0.6) * forward * 0.22);

                    #if USE_CLUSTER_LIGHT_LOOP
                        InputData inputData = (InputData)0;
                        inputData.positionWS = positionWS;
                        inputData.normalizedScreenSpaceUV = input.uv;
                        uint count = GetAdditionalLightsCount();
                        LIGHT_LOOP_BEGIN(count)
                            Light torch = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
                            received += torch.color * (torch.distanceAttenuation * torch.shadowAttenuation * volume.z * 0.46 * crest);
                        LIGHT_LOOP_END
                    #endif

                    float absorbed = 1.0 - exp(-density * stepLength);
                    light += through * absorbed * received * tint;
                    depthSum += through * absorbed * distanceHere;
                    through *= 1.0 - absorbed;
                }

                // The air fog is already on the screen, over the whole way to the wall. Put this fog inside it, at its own
                // distance: the air before it dims its light, and what it hides of the air behind is handed back.
                if (through < 0.999)
                {
                    float3 centre = _WorldSpaceCameraPos + direction * (depthSum / (1.0 - through));
                    float4 air = VolumetricFogAtUV(input.uv, centre);
                    light = light * air.a + air.rgb * (1.0 - through);
                }
                // The alpha of the colour fades the whole fog.
                return float4(light * _InteractiveFogColor.a, lerp(1.0, through, _InteractiveFogColor.a));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Interactive Fog Composite"
            // Fog light + what was there * how much of it still shows.
            Blend One SrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CompositeFrag

            TEXTURE2D(_InteractiveFogPicture);
            SAMPLER(sampler_linear_clamp);
            float4 _InteractiveFogPictureSize;  // width, height, 1 / width, 1 / height

            float4 CompositeFrag(Varyings input) : SV_Target
            {
                float depth = LinearEyeDepth(SampleSceneDepth(input.uv), _ZBufferParams);
                float4 total = 0.0;
                float weights = 0.0;
                // A small soft cross: hides the grain of the march, skipping neighbours that are at another depth.
                const float2 offsets[5] = { float2(0, 0), float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1) };
                for (int i = 0; i < 5; i++)
                {
                    float2 uv = input.uv + offsets[i] * _InteractiveFogPictureSize.zw * 1.3;
                    float other = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                    float weight = exp(-abs(other - depth) / (depth * 0.04 + 0.05)) * (i == 0 ? 2.0 : 1.0);
                    total += SAMPLE_TEXTURE2D_LOD(_InteractiveFogPicture, sampler_linear_clamp, uv, 0) * weight;
                    weights += weight;
                }
                return weights > 0.001 ? total / weights : SAMPLE_TEXTURE2D_LOD(_InteractiveFogPicture, sampler_linear_clamp, input.uv, 0);
            }
            ENDHLSL
        }
    }
}
