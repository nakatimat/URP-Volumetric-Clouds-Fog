using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace Clouds
{
    // One full screen triangle drawn into a target, as a Render Graph pass. Shared by the clouds and the fog.
    internal static class FullscreenPass
    {
        private sealed class Data
        {
            public Material material;
            public int shaderPass;
            public TextureHandle source;
            public int sourceId;
        }

        /// <summary>Draws a pass of the material. If there is a source, the shader sees it under the given name.</summary>
        public static void Add(RenderGraph renderGraph, string name, Material material, int shaderPass, TextureHandle target, AccessFlags access,
            TextureHandle depth, TextureHandle source = default, int sourceId = 0,
            TextureHandle alsoRead = default)
        {
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass(name, out Data data))
            {
                data.material = material;
                data.shaderPass = shaderPass;
                data.source = source;
                data.sourceId = sourceId;

                builder.SetRenderAttachment(target, 0, access);
                builder.UseTexture(depth);
                // The shadow maps are global textures.
                builder.UseAllGlobalTextures(true);
                if (source.IsValid())
                {
                    builder.UseTexture(source);
                    builder.AllowGlobalStateModification(true);
                }
                // A texture the material already has, declared so the graph knows it is read.
                if (alsoRead.IsValid())
                {
                    builder.UseTexture(alsoRead);
                }
                builder.SetRenderFunc(static (Data passData, RasterGraphContext context) =>
                {
                    if (passData.source.IsValid())
                    {
                        context.cmd.SetGlobalTexture(passData.sourceId, passData.source);
                    }
                    context.cmd.DrawProcedural(Matrix4x4.identity, passData.material, passData.shaderPass, MeshTopology.Triangles, 3, 1);
                });
            }
        }
    }
}
