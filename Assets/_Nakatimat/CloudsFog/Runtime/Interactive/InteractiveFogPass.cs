using Clouds;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Fog
{
    // The reacting fog, marched at half size and laid over the picture (InteractiveFogRender.shader).
    internal sealed class InteractiveFogPass : ScriptableRenderPass
    {
        private static readonly int PictureId = Shader.PropertyToID("_InteractiveFogPicture");
        private static readonly int PictureSizeId = Shader.PropertyToID("_InteractiveFogPictureSize");

        private readonly Material _material;

        public InteractiveFogPass(Material material)
        {
            _material = material;
            profilingSampler = new ProfilingSampler("Interactive Fog");
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resources = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (!resources.cameraDepthTexture.IsValid()) { return; }

            RenderTextureDescriptor descriptor = cameraData.cameraTargetDescriptor;
            descriptor.width = Mathf.Max(1, descriptor.width / 2);
            descriptor.height = Mathf.Max(1, descriptor.height / 2);
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            descriptor.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
            _material.SetVector(PictureSizeId, new Vector4(descriptor.width, descriptor.height, 1f / descriptor.width, 1f / descriptor.height));
            TextureHandle picture = UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, "_InteractiveFog", false, FilterMode.Bilinear);

            TextureHandle depth = resources.cameraDepthTexture;
            FullscreenPass.Add(renderGraph, "Interactive Fog March", _material, 0, picture, AccessFlags.WriteAll, depth);
            FullscreenPass.Add(renderGraph, "Interactive Fog Composite", _material, 1, resources.activeColorTexture, AccessFlags.ReadWrite,
                depth, picture, PictureId);
        }
    }
}
