using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Fog
{
    // Adds the volumetric fog to the renderer. It only does anything while a Volume with VolumetricFogVolume is on. Render Graph only.
    [Tooltip("Adds raymarched volumetric fog.")]
    [DisallowMultipleRendererFeature("Volumetric Fog")]
    public sealed class VolumetricFogRendererFeature : ScriptableRendererFeature
    {
        private const string ShaderName = "Hidden/nakatimat/Fog/Volumetric Fog";

        // Kept in the renderer asset, so both are in the build even though nothing else points to them.
        [HideInInspector]
        [SerializeField] private Shader fogShader;
        [HideInInspector]
        [SerializeField] private Texture3D noise;

        private Material material;
        private VolumetricFogPass pass;

        public override void Create()
        {
#if UNITY_EDITOR
            fogShader = Shader.Find(ShaderName);
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("CloudsNoise3D t:Texture3D"))
            {
                noise = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture3D>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                break;
            }
#endif
            CoreUtils.Destroy(material);
            material = fogShader != null ? CoreUtils.CreateEngineMaterial(fogShader) : null;
            if (material != null)
            {
                material.SetTexture("_FogNoise", noise);
            }
            pass = new VolumetricFogPass(material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            CameraData cameraData = renderingData.cameraData;
            // Overlay cameras clear the depth, so only the Base camera draws the fog.
            bool isCameraOk = cameraData.cameraType != CameraType.Preview && cameraData.cameraType != CameraType.Reflection
                && !cameraData.camera.orthographic && cameraData.renderType == CameraRenderType.Base;
            if (!isCameraOk || material == null)
            {
                return;
            }
            VolumetricFogVolume volume = VolumeManager.instance.stack.GetComponent<VolumetricFogVolume>();
            if (volume == null || !volume.IsActive())
            {
                return;
            }
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            material = null;
            pass = null;
        }
    }
}
