using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Clouds
{
    // Adds the volumetric clouds to the renderer: a flat layer of clouds in the sky, drawn after the skybox. It only does anything while a
    // Volume with the VolumetricCloudsVolume override is on (see that class). Render Graph only (no Compatibility Mode). The pass is added only for the Base cameras that show the game and the Scene view.
    [Tooltip("Adds volumetric clouds to the sky.")]
    [DisallowMultipleRendererFeature("Volumetric Clouds")]
    public sealed class VolumetricCloudsRendererFeature : ScriptableRendererFeature
    {
        private const string ShaderName = "Hidden/nakatimat/Clouds/Volumetric Clouds";

        // Kept in the renderer asset, so the shader is in the build even though nothing else points to it.
        [HideInInspector]
        [SerializeField] private Shader cloudsShader;

        // The baked noise the clouds are made of (see CloudsNoiseGenerator). Kept here for the same reason.
        [HideInInspector]
        [SerializeField] private Texture3D cloudsNoise;

        private Material cloudsMaterial;
        private VolumetricCloudsPass pass;

        public override void Create()
        {
#if UNITY_EDITOR
            cloudsShader = Shader.Find(ShaderName);
            // Found by name, not by path: the plugin folder can be moved anywhere in the project.
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("CloudsNoise3D t:Texture3D"))
            {
                cloudsNoise = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture3D>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                break;
            }
#endif
            CoreUtils.Destroy(cloudsMaterial);
            cloudsMaterial = cloudsShader != null ? CoreUtils.CreateEngineMaterial(cloudsShader) : null;
            if (cloudsMaterial != null)
            {
                if (cloudsNoise == null)
                {
                    Debug.LogWarning("Volumetric Clouds: the noise texture (Textures/CloudsNoise3D) is missing from the plugin.");
                }
                cloudsMaterial.SetTexture("_CloudsNoise", cloudsNoise);
            }
            pass = new VolumetricCloudsPass(cloudsMaterial);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            CameraData cameraData = renderingData.cameraData;
            // An Overlay camera (like the one for the hands) is drawn on top of another camera's picture and clears the depth, so for it everything
            // looks like sky: the clouds would be painted over the walls. Only the Base camera, which has the real depth, draws them.
            bool isCameraOk = cameraData.cameraType != CameraType.Preview && cameraData.cameraType != CameraType.Reflection && !cameraData.camera.orthographic
                && cameraData.renderType == CameraRenderType.Base;
            if (!isCameraOk || cloudsMaterial == null || CloudsQuality.Level == CloudsQualityLevel.Off)
            {
                return;
            }
            VolumetricCloudsVolume volume = VolumeManager.instance.stack.GetComponent<VolumetricCloudsVolume>();
            if (volume == null || !volume.IsActive())
            {
                return;
            }
            // The clouds are drawn only where the sky is seen, so they need to know where the scene's geometry is.
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(cloudsMaterial);
            cloudsMaterial = null;
            pass = null;
        }
    }
}
