using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Clouds
{
    // The shade of the clouds on the world: a small picture seen from the sun, given to the main light as its cookie. URP's own
    // materials and the terrain follow a light cookie by themselves; custom shaders sample it with SampleMainLightCookie.
    internal sealed class CloudsShadowPass : ScriptableRenderPass
    {
        private const int ShadowShaderPass = 4;
        private const int Size = 512;
        private const float Metres = 6000f;

        private readonly Material material;
        private readonly VolumetricCloudsPass clouds;
        private RTHandle texture;
        private Light sun;
        private VolumetricCloudsVolume volume;

        public CloudsShadowPass(Material material, VolumetricCloudsPass clouds)
        {
            this.material = material;
            this.clouds = clouds;
            profilingSampler = new ProfilingSampler("Volumetric Clouds Shadow");
            // Before anything is lit.
            renderPassEvent = RenderPassEvent.BeforeRendering;
        }

        /// <summary>Puts the cookie on the main light. False when there is nothing to draw.</summary>
        public bool Prepare(in RenderingData renderingData, VolumetricCloudsVolume settings)
        {
            int index = renderingData.lightData.mainLightIndex;
            Light light = index >= 0 ? renderingData.lightData.visibleLights[index].light : null;
            if (light == null || light.type != LightType.Directional || settings.shadowStrength.value <= 0f)
            {
                Remove();
                return false;
            }
            if (texture == null || texture.rt == null)
            {
                texture?.Release();
                texture = RTHandles.Alloc(Size, Size, GraphicsFormat.R8_UNorm, filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp,
                    name: "_CloudsShadow");
            }
            // A cookie someone else put on the sun is left alone.
            if (light.cookie != null && light.cookie != texture.rt)
            {
                return false;
            }
            sun = light;
            volume = settings;
            sun.cookie = texture.rt;
            UniversalAdditionalLightData data = sun.GetUniversalAdditionalLightData();
            if (data.lightCookieSize != new Vector2(Metres, Metres))
            {
                data.lightCookieSize = new Vector2(Metres, Metres);
            }
            return true;
        }

        public void Remove()
        {
            if (sun != null && texture != null && sun.cookie == texture.rt)
            {
                sun.cookie = null;
            }
            sun = null;
        }

        private sealed class Data
        {
            public Material material;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            clouds.SetMaterialProperties(volume, CloudsQuality.Get(CloudsQuality.Level),
                Mathf.Max((int)volume.resolution.value, CloudsQuality.Get(CloudsQuality.Level).minDivisor));
            Transform t = sun.transform;
            Vector3 position = t.position;
            material.SetVector("_CloudsShadowOrigin", new Vector4(position.x, position.y, position.z, Metres));
            material.SetVector("_CloudsShadowRight", t.right);
            material.SetVector("_CloudsShadowUp", t.up);
            material.SetVector("_CloudsShadowToSun", -t.forward);
            Vector2 offset = sun.GetUniversalAdditionalLightData().lightCookieOffset;
            material.SetVector("_CloudsShadowSetup", new Vector4(offset.x, offset.y, volume.shadowStrength.value,
                volume.shadowSize.value > 0f ? volume.cloudSize.value / volume.shadowSize.value : 1f));

            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Clouds Ground Shadow", out Data passData, profilingSampler))
            {
                passData.material = material;
                builder.SetRenderAttachment(renderGraph.ImportTexture(texture), 0, AccessFlags.WriteAll);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, RasterGraphContext context) =>
                    context.cmd.DrawProcedural(Matrix4x4.identity, d.material, ShadowShaderPass, MeshTopology.Triangles, 3, 1));
            }
        }

        public void Dispose()
        {
            Remove();
            texture?.Release();
            texture = null;
        }
    }
}
