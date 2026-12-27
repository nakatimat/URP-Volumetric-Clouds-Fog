using Clouds;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Fog
{
    // Two steps: the fog is marched into a smaller picture (rgb = light sent to the eye, alpha = how much of the scene still shows), then
    // that picture is filtered and laid over the camera colour, using the full resolution depth so it does not bleed over edges.
    internal sealed class VolumetricFogPass : ScriptableRenderPass
    {
        private const int MarchPass = 0;
        private const int BlurHorizontalPass = 1;
        private const int BlurVerticalPass = 2;
        private const int CompositePass = 3;
        private const int RaysMarchPass = 4;
        private const int RaysAddPass = 5;
        // The rays are soft, so a quarter size picture is enough.
        private const int RaysDivisor = 4;

        private static readonly int FogTextureId = Shader.PropertyToID("_FogTexture");
        private static readonly int RaysTextureId = Shader.PropertyToID("_FogRaysTexture");
        private static readonly int CloudsTextureId = Shader.PropertyToID("_FogCloudsTexture");
        private static readonly int BlurSourceId = Shader.PropertyToID("_BlurSource");

        private readonly Material material;
        // The wind is added up here: speed times total time would make the fog jump whenever the speed changes.
        private Vector3 windOffset;
        private float lastTime;

        public VolumetricFogPass(Material material)
        {
            this.material = material;
            profilingSampler = new ProfilingSampler("Volumetric Fog");
            // After the transparent things, so they are inside the fog too (they take the depth of what is behind them).
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            VolumetricFogVolume volume = VolumeManager.instance.stack.GetComponent<VolumetricFogVolume>();
            if (volume == null || !resourceData.cameraDepthTexture.IsValid())
            {
                return;
            }

            int divisor = (int)volume.resolution.value;
            RenderTextureDescriptor descriptor = SmallDescriptor(cameraData, divisor);
            SetMaterialProperties(volume, descriptor.width, descriptor.height);
            TextureHandle fog = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_VolumetricFog", false, FilterMode.Point);
            TextureHandle blurred = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_VolumetricFogBlur", false, FilterMode.Point);

            TextureHandle depth = resourceData.cameraDepthTexture;
            FullscreenPass.Add(renderGraph, "Fog March", material, MarchPass, fog, AccessFlags.WriteAll, depth);
            Blur(renderGraph, "Fog Blur", fog, blurred, depth);
            FullscreenPass.Add(renderGraph, "Fog Composite", material, CompositePass, resourceData.activeColorTexture, AccessFlags.ReadWrite,
                depth, fog, FogTextureId);

            if (volume.godRaysIntensity.value > 0f)
            {
                RecordGodRays(renderGraph, frameData, volume);
            }
        }

        private void RecordGodRays(RenderGraph renderGraph, ContextContainer frameData, VolumetricFogVolume volume)
        {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle clouds = frameData.Contains<CloudsFrameData>() ? frameData.Get<CloudsFrameData>().texture : TextureHandle.nullHandle;
            material.SetVector("_FogRays", new Vector4(volume.godRaysIntensity.value, volume.godRaysLength.value, volume.godRaysDecay.value,
                clouds.IsValid() ? 1f : 0f));

            RenderTextureDescriptor descriptor = SmallDescriptor(frameData.Get<UniversalCameraData>(), RaysDivisor);
            TextureHandle rays = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_GodRays", false, FilterMode.Bilinear);
            TextureHandle blurred = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_GodRaysBlur", false, FilterMode.Bilinear);

            TextureHandle depth = resourceData.cameraDepthTexture;
            FullscreenPass.Add(renderGraph, "God Rays March", material, RaysMarchPass, rays, AccessFlags.WriteAll, depth, clouds, CloudsTextureId);
            Blur(renderGraph, "God Rays Blur", rays, blurred, depth);
            FullscreenPass.Add(renderGraph, "God Rays Add", material, RaysAddPass, resourceData.activeColorTexture, AccessFlags.ReadWrite,
                depth, rays, RaysTextureId);
        }

        // Horizontal into the spare picture, then vertical back into the first one.
        private void Blur(RenderGraph renderGraph, string name, TextureHandle picture, TextureHandle spare, TextureHandle depth)
        {
            FullscreenPass.Add(renderGraph, name + " H", material, BlurHorizontalPass, spare, AccessFlags.WriteAll, depth, picture, BlurSourceId);
            FullscreenPass.Add(renderGraph, name + " V", material, BlurVerticalPass, picture, AccessFlags.WriteAll, depth, spare, BlurSourceId);
        }

        private static RenderTextureDescriptor SmallDescriptor(UniversalCameraData cameraData, int divisor)
        {
            RenderTextureDescriptor descriptor = cameraData.cameraTargetDescriptor;
            descriptor.width = Mathf.Max(1, descriptor.width / divisor);
            descriptor.height = Mathf.Max(1, descriptor.height / divisor);
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            descriptor.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
            return descriptor;
        }

        private void SetMaterialProperties(VolumetricFogVolume volume, int width, int height)
        {
            float angle = volume.windDirection.value * Mathf.Deg2Rad;
            float elapsed = Mathf.Max(0f, Time.time - lastTime);
            lastTime = Time.time;
            windOffset += new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (volume.windSpeed.value * elapsed);

            material.SetColor("_FogAlbedo", volume.color.value);
            material.SetVector("_FogShape", new Vector4(volume.density.value, volume.baseHeight.value, volume.heightFalloff.value, volume.maxDistance.value));
            material.SetVector("_FogLight", new Vector4(volume.sunIntensity.value, volume.ambientIntensity.value, volume.localLightsIntensity.value, volume.anisotropy.value));
            material.SetVector("_FogNoiseSettings", new Vector4(volume.noiseAmount.value, 1f / volume.noiseSize.value, volume.steps.value, volume.maxBrightness.value));
            material.SetVector("_FogWind", windOffset);
            material.SetVector("_FogTextureSize", new Vector4(width, height, 0f, 0f));
        }
    }
}
