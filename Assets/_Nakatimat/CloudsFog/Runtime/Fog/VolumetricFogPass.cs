using System.Collections.Generic;
using Clouds;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Fog
{
    // The screen space rays of the sun. A pass of their own, drawn after the transparent things: added before them, glass and
    // spray covered the rays instead of being lit by them.
    internal sealed class GodRaysPass : ScriptableRenderPass
    {
        private readonly VolumetricFogPass _fog;

        public GodRaysPass(VolumetricFogPass fog)
        {
            _fog = fog;
            profilingSampler = new ProfilingSampler("God Rays");
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            VolumetricFogVolume volume = VolumeManager.instance.stack.GetComponent<VolumetricFogVolume>();
            if (volume == null || volume.godRaysIntensity.value <= 0f || !frameData.Get<UniversalResourceData>().cameraDepthTexture.IsValid())
            {
                return;
            }
            _fog.RecordGodRays(renderGraph, frameData, volume);
        }
    }

    // The fog grid (see the shader): scatter and light each cell, add the cells up front to back, then read the result at every
    // screen pixel. The lit cells of the last frame are kept per camera and mixed in, which removes the grain.
    internal sealed class VolumetricFogPass : ScriptableRenderPass
    {
        private const int ScatterPass = 0;
        private const int BlurHorizontalPass = 1;
        private const int BlurVerticalPass = 2;
        private const int CompositePass = 3;
        private const int RaysMarchPass = 4;
        private const int RaysAddPass = 5;
        // The slices are laid out 8 x 8 in one picture.
        private const int Columns = 8;
        // The rays are soft, so a quarter size picture is enough.
        private const int RaysDivisor = 4;

        private static readonly int FogTextureId = Shader.PropertyToID("_FogTexture");
        private static readonly int RaysTextureId = Shader.PropertyToID("_FogRaysTexture");
        private static readonly int CloudsTextureId = Shader.PropertyToID("_FogCloudsTexture");
        private static readonly int HistoryTextureId = Shader.PropertyToID("_FogHistory");
        private static readonly int AirEffectsOffId = Shader.PropertyToID("_AirEffectsOff");
        private static readonly int BlurSourceId = Shader.PropertyToID("_BlurSource");

        private static readonly int TransparentTextureId = Shader.PropertyToID("_VolumetricFogForTransparents");
        private static readonly int TransparentGridId = Shader.PropertyToID("_VolumetricFogGrid");
        private static readonly int TransparentRangeId = Shader.PropertyToID("_VolumetricFogRange");
        internal static readonly int TransparentOnId = Shader.PropertyToID("_VolumetricFogOn");

        private readonly Material _material;
        private readonly ComputeShader _integrate;

        private sealed class IntegrateData
        {
            public ComputeShader compute;
            public TextureHandle scatter;
            public TextureHandle integrated;
            public Vector4 grid, depthRange, frustum;
            public float maxBrightness;
            public float opacity;
            public int width, height;
        }
        private readonly Dictionary<Camera, FrameHistory> _histories = new Dictionary<Camera, FrameHistory>();
        // The wind is added up here: speed times total time would make the fog jump whenever the speed changes.
        private Vector3 _windOffset;
        private float _lastTime;

        public VolumetricFogPass(Material material, ComputeShader integrate)
        {
            _material = material;
            _integrate = integrate;
            profilingSampler = new ProfilingSampler("Volumetric Fog");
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
            // Something put this camera where there is no air: skip the whole work, not only its result.
            if (Shader.GetGlobalFloat(AirEffectsOffId) > 0.5f)
            {
                return;
            }

            Grid grid = GridFor(cameraData, volume);
            FrameHistory history = HistoryOf(cameraData.camera, grid.atlas);
            SetMaterialProperties(volume);
            SetGridProperties(grid, history, volume);
            RecordFog(renderGraph, frameData, grid, history, volume);
            Matrix4x4 viewProjection = GL.GetGPUProjectionMatrix(cameraData.GetProjectionMatrix(), true) * cameraData.GetViewMatrix();
            history.Commit(viewProjection, Vector3.zero);
        }

        // The size of the grid of cells for a camera, and how deep it goes.
        private struct Grid
        {
            public int tileWidth, tileHeight;
            public float near, far;
            public RenderTextureDescriptor atlas;
        }

        private static Grid GridFor(UniversalCameraData cameraData, VolumetricFogVolume volume)
        {
            var grid = new Grid();
            RenderTextureDescriptor target = cameraData.cameraTargetDescriptor;
            grid.tileWidth = Mathf.Clamp(target.width / volume.cellSize.value, 32, 320);
            grid.tileHeight = Mathf.Clamp(target.height / volume.cellSize.value, 18, 200);
            grid.near = cameraData.camera.nearClipPlane;
            grid.far = Mathf.Max(volume.maxDistance.value, grid.near + 1f);
            grid.atlas = SmallDescriptor(cameraData, 1);
            grid.atlas.width = grid.tileWidth * Columns;
            grid.atlas.height = grid.tileHeight * Columns;
            return grid;
        }

        private FrameHistory HistoryOf(Camera camera, RenderTextureDescriptor atlas)
        {
            if (!_histories.TryGetValue(camera, out FrameHistory history))
            {
                history = new FrameHistory();
                _histories.Add(camera, history);
            }
            history.Prepare(atlas, "_Fog");
            return history;
        }

        private void SetGridProperties(Grid grid, FrameHistory history, VolumetricFogVolume volume)
        {
            _material.SetVector("_FogGrid", new Vector4(grid.tileWidth, grid.tileHeight, 0f, 0f));
            _material.SetVector("_FogDepthRange", new Vector4(grid.near, grid.far, 0f, 0f));
            _material.SetMatrix("_FogPreviousViewProjection", history.ViewProjection);
            _material.SetFloat("_FogHistoryWeight", history.IsValid ? volume.smoothing.value : 0f);
            _material.SetFloat("_FogFrame", history.Frame % 64);
            _material.SetTexture(HistoryTextureId, history.Previous);
        }

        // Light every cell, add the cells up front to back and lay the result over the picture.
        private void RecordFog(RenderGraph renderGraph, ContextContainer frameData, Grid grid, FrameHistory history, VolumetricFogVolume volume)
        {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle previous = renderGraph.ImportTexture(history.Previous);
            TextureHandle scatter = renderGraph.ImportTexture(history.Next);
            RenderTextureDescriptor atlas = grid.atlas;
            atlas.enableRandomWrite = true;
            TextureHandle integrated = UniversalRenderer.CreateRenderGraphTexture(renderGraph, atlas, "_VolumetricFog", false, FilterMode.Bilinear);

            TextureHandle depth = resourceData.cameraDepthTexture;
            FullscreenPass.Add(renderGraph, "Fog Scatter", _material, ScatterPass, scatter, AccessFlags.WriteAll, depth, alsoRead: previous);
            Matrix4x4 projection = frameData.Get<UniversalCameraData>().GetProjectionMatrix();
            RecordIntegrate(renderGraph, scatter, integrated, grid.tileWidth, grid.tileHeight, new Vector4(grid.near, grid.far, 0f, 0f),
                new Vector4(1f / projection.m00, 1f / projection.m11, 0f, 0f), volume.maxBrightness.value,
                volume.color.value.a);
            FullscreenPass.Add(renderGraph, "Fog Composite", _material, CompositePass, resourceData.activeColorTexture, AccessFlags.ReadWrite,
                depth, integrated, FogTextureId);
        }

        public void Dispose()
        {
            foreach (FrameHistory history in _histories.Values)
            {
                history.Release();
            }
            _histories.Clear();
        }

        private void RecordIntegrate(RenderGraph renderGraph, TextureHandle scatter, TextureHandle integrated, int tileWidth, int tileHeight,
            Vector4 depthRange, Vector4 frustum, float maxBrightness, float opacity)
        {
            using (IComputeRenderGraphBuilder builder = renderGraph.AddComputePass("Fog Integrate", out IntegrateData data, profilingSampler))
            {
                data.compute = _integrate;
                data.scatter = scatter;
                data.integrated = integrated;
                data.grid = new Vector4(tileWidth, tileHeight, 0f, 0f);
                data.depthRange = depthRange;
                data.frustum = frustum;
                data.maxBrightness = maxBrightness;
                data.opacity = opacity;
                data.width = (tileWidth + 7) / 8;
                data.height = (tileHeight + 7) / 8;
                builder.UseTexture(scatter);
                builder.UseTexture(integrated, AccessFlags.Write);
                // Left for the transparent things, which are drawn after and add the fog of their own distance (FogTransparent.hlsl).
                builder.SetGlobalTextureAfterPass(integrated, TransparentTextureId);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (IntegrateData passData, ComputeGraphContext context) =>
                {
                    context.cmd.SetComputeVectorParam(passData.compute, "_FogGrid", passData.grid);
                    context.cmd.SetComputeVectorParam(passData.compute, "_FogDepthRange", passData.depthRange);
                    context.cmd.SetComputeVectorParam(passData.compute, "_FogFrustum", passData.frustum);
                    context.cmd.SetComputeTextureParam(passData.compute, 0, "_FogScatter", passData.scatter);
                    context.cmd.SetComputeTextureParam(passData.compute, 0, "_FogIntegrated", passData.integrated);
                    context.cmd.DispatchCompute(passData.compute, 0, passData.width, passData.height, 1);
                    context.cmd.SetGlobalVector(TransparentGridId, new Vector4(passData.grid.x, passData.grid.y, passData.maxBrightness, passData.opacity));
                    context.cmd.SetGlobalVector(TransparentRangeId, passData.depthRange);
                    context.cmd.SetGlobalFloat(TransparentOnId, 1f);
                });
            }
        }

        internal void RecordGodRays(RenderGraph renderGraph, ContextContainer frameData, VolumetricFogVolume volume)
        {
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            TextureHandle clouds = frameData.Contains<CloudsFrameData>() ? frameData.Get<CloudsFrameData>().texture : TextureHandle.nullHandle;
            _material.SetVector("_FogRays", new Vector4(volume.godRaysIntensity.value, volume.godRaysLength.value, volume.godRaysDecay.value,
                clouds.IsValid() ? 1f : 0f));

            RenderTextureDescriptor descriptor = SmallDescriptor(frameData.Get<UniversalCameraData>(), RaysDivisor);
            TextureHandle rays = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_GodRays", false, FilterMode.Bilinear);
            TextureHandle blurred = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_GodRaysBlur", false, FilterMode.Bilinear);

            TextureHandle depth = resourceData.cameraDepthTexture;
            FullscreenPass.Add(renderGraph, "God Rays March", _material, RaysMarchPass, rays, AccessFlags.WriteAll, depth, clouds, CloudsTextureId);
            Blur(renderGraph, "God Rays Blur", rays, blurred, depth);
            FullscreenPass.Add(renderGraph, "God Rays Add", _material, RaysAddPass, resourceData.activeColorTexture, AccessFlags.ReadWrite,
                depth, rays, RaysTextureId);
        }

        // Horizontal into the spare picture, then vertical back into the first one.
        private void Blur(RenderGraph renderGraph, string name, TextureHandle picture, TextureHandle spare, TextureHandle depth)
        {
            FullscreenPass.Add(renderGraph, name + " H", _material, BlurHorizontalPass, spare, AccessFlags.WriteAll, depth, picture, BlurSourceId);
            FullscreenPass.Add(renderGraph, name + " V", _material, BlurVerticalPass, picture, AccessFlags.WriteAll, depth, spare, BlurSourceId);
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

        private void SetMaterialProperties(VolumetricFogVolume volume)
        {
            float angle = volume.windDirection.value * Mathf.Deg2Rad;
            float elapsed = Mathf.Max(0f, Time.time - _lastTime);
            _lastTime = Time.time;
            _windOffset += new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (volume.windSpeed.value * elapsed);

            // The reacting fog on the floor (InteractiveFogRender.shader) is lit and tinted by the same volume.
            Shader.SetGlobalVector("_VolumetricFogLight", new Vector4(volume.sunIntensity.value, volume.ambientIntensity.value,
                volume.localLightsIntensity.value, volume.anisotropy.value));
            Shader.SetGlobalColor("_VolumetricFogTint", volume.color.value);
            _material.SetColor("_FogAlbedo", volume.color.value);
            _material.SetVector("_FogShape", new Vector4(volume.density.value, volume.baseHeight.value, volume.heightFalloff.value, volume.maxDistance.value));
            _material.SetVector("_FogLight", new Vector4(volume.sunIntensity.value, volume.ambientIntensity.value, volume.localLightsIntensity.value, volume.anisotropy.value));
            _material.SetVector("_FogNoiseSettings", new Vector4(volume.noiseAmount.value, 1f / volume.noiseSize.value, 0f, volume.maxBrightness.value));
            _material.SetFloat("_FogMaxBrightness", volume.maxBrightness.value);
            // The alpha of the colour is how much of the finished fog is laid over the picture.
            _material.SetFloat("_FogOpacity", volume.color.value.a);
            _material.SetVector("_FogWind", _windOffset);
        }
    }
}
