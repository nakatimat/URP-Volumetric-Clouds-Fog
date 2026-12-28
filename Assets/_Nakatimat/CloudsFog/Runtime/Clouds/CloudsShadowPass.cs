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

        private readonly Material _material;
        private readonly VolumetricCloudsPass _clouds;
        private RTHandle _texture;
        private Light _sun;
        private VolumetricCloudsVolume _volume;

        public CloudsShadowPass(Material material, VolumetricCloudsPass clouds)
        {
            _material = material;
            _clouds = clouds;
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
            EnsureTexture();
            // A cookie someone else put on the sun is left alone.
            if (light.cookie != null && light.cookie != _texture.rt)
            {
                return false;
            }
            _sun = light;
            _volume = settings;
            _sun.cookie = _texture.rt;
            UniversalAdditionalLightData data = _sun.GetUniversalAdditionalLightData();
            if (data.lightCookieSize != new Vector2(Metres, Metres))
            {
                data.lightCookieSize = new Vector2(Metres, Metres);
            }
            return true;
        }

        private void EnsureTexture()
        {
            if (_texture == null || _texture.rt == null)
            {
                _texture?.Release();
                _texture = RTHandles.Alloc(Size, Size, GraphicsFormat.R8_UNorm, filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp,
                    name: "_CloudsShadow");
            }
        }

        public void Remove()
        {
            if (_sun != null && _texture != null && _sun.cookie == _texture.rt)
            {
                _sun.cookie = null;
            }
            _sun = null;
        }

        private sealed class Data
        {
            public Material material;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            _clouds.SetMaterialProperties(_volume, CloudsQuality.Get(CloudsQuality.Level),
                Mathf.Max((int)_volume.resolution.value, CloudsQuality.Get(CloudsQuality.Level).minDivisor));
            Transform t = _sun.transform;
            Vector3 position = t.position;
            _material.SetVector("_CloudsShadowOrigin", new Vector4(position.x, position.y, position.z, Metres));
            _material.SetVector("_CloudsShadowRight", t.right);
            _material.SetVector("_CloudsShadowUp", t.up);
            _material.SetVector("_CloudsShadowToSun", -t.forward);
            Vector2 offset = _sun.GetUniversalAdditionalLightData().lightCookieOffset;
            _material.SetVector("_CloudsShadowSetup", new Vector4(offset.x, offset.y, _volume.shadowStrength.value,
                _volume.shadowSize.value > 0f ? _volume.cloudSize.value / _volume.shadowSize.value : 1f));

            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass("Clouds Ground Shadow", out Data passData, profilingSampler))
            {
                passData.material = _material;
                builder.SetRenderAttachment(renderGraph.ImportTexture(_texture), 0, AccessFlags.WriteAll);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, RasterGraphContext context) =>
                    context.cmd.DrawProcedural(Matrix4x4.identity, d.material, ShadowShaderPass, MeshTopology.Triangles, 3, 1));
            }
        }

        public void Dispose()
        {
            Remove();
            _texture?.Release();
            _texture = null;
        }
    }
}
