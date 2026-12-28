using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Clouds
{
    // Draws the clouds in two steps. First the clouds are marched into a small picture (half of the screen by default), where each
    // pixel holds the light the clouds send to the eye (rgb) and how much of the sky behind them still shows (alpha). Then that picture is laid
    // over the camera's colour, but only on the pixels where the scene's depth says "nothing here": the sky. So a mountain or a house in front
    // of a cloud hides it exactly, whatever the size of the small picture.
    internal sealed class VolumetricCloudsPass : ScriptableRenderPass
    {
        private const int MarchPass = 0;
        private const int BlurHorizontalPass = 1;
        private const int BlurVerticalPass = 2;
        private const int TemporalPass = 3;
        private const int CompositePass = 5;

        private static readonly int CloudsTextureId = Shader.PropertyToID("_CloudsTexture");
        private static readonly int HistoryTextureId = Shader.PropertyToID("_CloudsHistory");
        private static readonly int BlurSourceId = Shader.PropertyToID("_BlurSource");

        private readonly Material material;
        private readonly Dictionary<Camera, FrameHistory> histories = new Dictionary<Camera, FrameHistory>();
        // The wind is added up here: speed times total time would make the clouds jump whenever the speed changes.
        private Vector3 windOffset;
        private float lastTime;

        public VolumetricCloudsPass(Material material)
        {
            this.material = material;
            profilingSampler = new ProfilingSampler("Volumetric Clouds");
            // After the sky is drawn and before the transparent things, so a particle or a glass in front of the sky still draws over the clouds.
            renderPassEvent = RenderPassEvent.AfterRenderingSkybox;
            requiresIntermediateTexture = false;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            VolumetricCloudsVolume volume = VolumeManager.instance.stack.GetComponent<VolumetricCloudsVolume>();
            if (volume == null || !resourceData.cameraDepthTexture.IsValid())
            {
                return;
            }

            CloudsQuality.Limits limits = CloudsQuality.Get(CloudsQuality.Level);
            RenderTextureDescriptor descriptor = cameraData.cameraTargetDescriptor;
            // A lower quality level never makes the picture finer than its own limit.
            int divisor = Mathf.Max((int)volume.resolution.value, limits.minDivisor);
            SetMaterialProperties(volume, limits, divisor);
            descriptor.width = Mathf.Max(1, descriptor.width / divisor);
            descriptor.height = Mathf.Max(1, descriptor.height / divisor);
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            descriptor.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
            TextureHandle clouds = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_VolumetricClouds", false, FilterMode.Bilinear);
            TextureHandle blurred = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_VolumetricCloudsBlur", false, FilterMode.Bilinear);

            if (!histories.TryGetValue(cameraData.camera, out FrameHistory history))
            {
                history = new FrameHistory();
                histories.Add(cameraData.camera, history);
            }
            history.Prepare(descriptor, "_Clouds");
            Matrix4x4 viewProjection = GL.GetGPUProjectionMatrix(cameraData.GetProjectionMatrix(), true) * cameraData.GetViewMatrix();
            material.SetMatrix("_CloudsPreviousViewProjection", history.ViewProjection);
            material.SetVector("_CloudsWindDelta", windOffset - history.WindOffset);
            // How much of the old picture is kept. None on the first frame.
            material.SetFloat("_CloudsHistoryWeight", history.IsValid ? 0.92f : 0f);
            material.SetFloat("_CloudsFrame", history.Frame % 32);

            TextureHandle previous = renderGraph.ImportTexture(history.Previous);
            TextureHandle accumulated = renderGraph.ImportTexture(history.Next);
            frameData.GetOrCreate<CloudsFrameData>().texture = accumulated;

            TextureHandle depth = resourceData.cameraDepthTexture;
            FullscreenPass.Add(renderGraph, "Clouds March", material, MarchPass, clouds, AccessFlags.WriteAll, depth);
            FullscreenPass.Add(renderGraph, "Clouds Blur H", material, BlurHorizontalPass, blurred, AccessFlags.WriteAll, depth, clouds, BlurSourceId);
            FullscreenPass.Add(renderGraph, "Clouds Blur V", material, BlurVerticalPass, clouds, AccessFlags.WriteAll, depth, blurred, BlurSourceId);
            // The blurred picture of this frame is mixed with the moved picture of the frames before.
            material.SetTexture(HistoryTextureId, history.Previous);
            FullscreenPass.Add(renderGraph, "Clouds Temporal", material, TemporalPass, accumulated, AccessFlags.WriteAll, depth, clouds, BlurSourceId,
                previous);
            // Blended onto what the camera has drawn so far, so no copy of the whole screen is needed.
            FullscreenPass.Add(renderGraph, "Clouds Composite", material, CompositePass, resourceData.activeColorTexture, AccessFlags.ReadWrite,
                depth, accumulated, CloudsTextureId);
            history.Commit(viewProjection, windOffset);
        }

        public void Dispose()
        {
            foreach (FrameHistory history in histories.Values)
            {
                history.Release();
            }
            histories.Clear();
        }

        // Everything the shader needs, taken from the Volume and turned into the units the shader uses.
        internal void SetMaterialProperties(VolumetricCloudsVolume volume, CloudsQuality.Limits limits, int divisor)
        {
            // The weather (a set of numbers, or the Volume's own when it is Custom) decides these; everything else comes from the Volume.
            CloudsWeatherValues weather = volume.EffectiveWeather();
            float bottom = volume.bottomAltitude.value;
            float top = bottom + volume.thickness.value;
            material.SetVector("_CloudsLayer", new Vector4(bottom, top, volume.fadeDistance.value, 0f));

            material.SetVector("_CloudsShape", new Vector4(weather.coverage, weather.density, 1f / volume.cloudSize.value, volume.detail.value));
            material.SetFloat("_CloudsDetailScale", volume.detailScale.value);

            float angle = volume.windDirection.value * Mathf.Deg2Rad;
            float elapsed = Mathf.Max(0f, Time.time - lastTime);
            lastTime = Time.time;
            windOffset += new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (weather.windSpeed * elapsed);
            material.SetVector("_CloudsWind", windOffset);

            material.SetVector("_CloudsLight", new Vector4(volume.sunIntensity.value, weather.ambientIntensity, weather.absorption, volume.silverLining.value));
            material.SetColor("_CloudsLightTint", weather.lightTint);
            material.SetColor("_CloudsShadowTint", weather.shadowTint);

            int steps = limits.maxSteps > 0 ? Mathf.Min(volume.steps.value, limits.maxSteps) : volume.steps.value;
            int lightSteps = limits.maxLightSteps > 0 ? Mathf.Min(volume.lightSteps.value, limits.maxLightSteps) : volume.lightSteps.value;
            material.SetVector("_CloudsSteps", new Vector4(steps, lightSteps, volume.maxBrightness.value, 0f));

            material.SetVector("_CloudsStyle", new Vector4(divisor, limits.hasErosion ? 1f : 0f, 0f, 0f));
        }
    }
}
