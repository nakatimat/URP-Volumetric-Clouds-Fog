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

        private readonly Material _material;
        private readonly Dictionary<Camera, FrameHistory> _histories = new Dictionary<Camera, FrameHistory>();
        // The wind is added up here: speed times total time would make the clouds jump whenever the speed changes.
        private Vector3 _windOffset;
        private float _lastTime;

        public VolumetricCloudsPass(Material material)
        {
            _material = material;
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
            // A lower quality level never makes the picture finer than its own limit.
            int divisor = Mathf.Max((int)volume.resolution.value, limits.minDivisor);
            SetMaterialProperties(volume, limits, divisor);
            RenderTextureDescriptor descriptor = SmallPicture(cameraData, divisor);
            FrameHistory history = HistoryOf(cameraData.camera, descriptor);
            SetHistoryProperties(history);
            Matrix4x4 viewProjection = GL.GetGPUProjectionMatrix(cameraData.GetProjectionMatrix(), true) * cameraData.GetViewMatrix();
            RecordDraws(renderGraph, frameData, descriptor, history);
            history.Commit(viewProjection, _windOffset);
        }

        private static RenderTextureDescriptor SmallPicture(UniversalCameraData cameraData, int divisor)
        {
            RenderTextureDescriptor descriptor = cameraData.cameraTargetDescriptor;
            descriptor.width = Mathf.Max(1, descriptor.width / divisor);
            descriptor.height = Mathf.Max(1, descriptor.height / divisor);
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            descriptor.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
            return descriptor;
        }

        private FrameHistory HistoryOf(Camera camera, RenderTextureDescriptor descriptor)
        {
            if (!_histories.TryGetValue(camera, out FrameHistory history))
            {
                history = new FrameHistory();
                _histories.Add(camera, history);
            }
            history.Prepare(descriptor, "_Clouds");
            return history;
        }

        private void SetHistoryProperties(FrameHistory history)
        {
            _material.SetMatrix("_CloudsPreviousViewProjection", history.ViewProjection);
            _material.SetVector("_CloudsWindDelta", _windOffset - history.WindOffset);
            // How much of the old picture is kept. None on the first frame.
            _material.SetFloat("_CloudsHistoryWeight", history.IsValid ? 0.92f : 0f);
            _material.SetFloat("_CloudsFrame", history.Frame % 32);
        }

        // March, blur both ways, mix with the frames before and lay over the camera's colour.
        private void RecordDraws(RenderGraph renderGraph, ContextContainer frameData, RenderTextureDescriptor descriptor, FrameHistory history)
        {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle clouds = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_VolumetricClouds", false, FilterMode.Bilinear);
            TextureHandle blurred = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_VolumetricCloudsBlur", false, FilterMode.Bilinear);
            TextureHandle previous = renderGraph.ImportTexture(history.Previous);
            TextureHandle accumulated = renderGraph.ImportTexture(history.Next);
            frameData.GetOrCreate<CloudsFrameData>().texture = accumulated;

            TextureHandle depth = resourceData.cameraDepthTexture;
            FullscreenPass.Add(renderGraph, "Clouds March", _material, MarchPass, clouds, AccessFlags.WriteAll, depth);
            FullscreenPass.Add(renderGraph, "Clouds Blur H", _material, BlurHorizontalPass, blurred, AccessFlags.WriteAll, depth, clouds, BlurSourceId);
            FullscreenPass.Add(renderGraph, "Clouds Blur V", _material, BlurVerticalPass, clouds, AccessFlags.WriteAll, depth, blurred, BlurSourceId);
            // The blurred picture of this frame is mixed with the moved picture of the frames before.
            _material.SetTexture(HistoryTextureId, history.Previous);
            FullscreenPass.Add(renderGraph, "Clouds Temporal", _material, TemporalPass, accumulated, AccessFlags.WriteAll, depth, clouds, BlurSourceId,
                previous);
            // Blended onto what the camera has drawn so far, so no copy of the whole screen is needed.
            FullscreenPass.Add(renderGraph, "Clouds Composite", _material, CompositePass, resourceData.activeColorTexture, AccessFlags.ReadWrite,
                depth, accumulated, CloudsTextureId);
        }

        public void Dispose()
        {
            foreach (FrameHistory history in _histories.Values)
            {
                history.Release();
            }
            _histories.Clear();
        }

        // Everything the shader needs, taken from the Volume and turned into the units the shader uses.
        internal void SetMaterialProperties(VolumetricCloudsVolume volume, CloudsQuality.Limits limits, int divisor)
        {
            // The weather (a set of numbers, or the Volume's own when it is Custom) decides these; everything else comes from the Volume.
            CloudsWeatherValues weather = volume.EffectiveWeather();
            float bottom = volume.bottomAltitude.value;
            float top = bottom + volume.thickness.value;
            _material.SetVector("_CloudsLayer", new Vector4(bottom, top, volume.fadeDistance.value, 0f));

            _material.SetVector("_CloudsShape", new Vector4(weather.coverage, weather.density, 1f / volume.cloudSize.value, volume.detail.value));
            _material.SetFloat("_CloudsDetailScale", volume.detailScale.value);

            float angle = volume.windDirection.value * Mathf.Deg2Rad;
            float elapsed = Mathf.Max(0f, Time.time - _lastTime);
            _lastTime = Time.time;
            _windOffset += new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (weather.windSpeed * elapsed);
            _material.SetVector("_CloudsWind", _windOffset);

            _material.SetVector("_CloudsLight", new Vector4(volume.sunIntensity.value, weather.ambientIntensity, weather.absorption, volume.silverLining.value));
            _material.SetColor("_CloudsLightTint", weather.lightTint);
            _material.SetColor("_CloudsShadowTint", weather.shadowTint);

            int steps = limits.maxSteps > 0 ? Mathf.Min(volume.steps.value, limits.maxSteps) : volume.steps.value;
            int lightSteps = limits.maxLightSteps > 0 ? Mathf.Min(volume.lightSteps.value, limits.maxLightSteps) : volume.lightSteps.value;
            _material.SetVector("_CloudsSteps", new Vector4(steps, lightSteps, volume.maxBrightness.value, 0f));

            _material.SetVector("_CloudsStyle", new Vector4(divisor, limits.hasErosion ? 1f : 0f, 0f, 0f));
        }
    }
}
