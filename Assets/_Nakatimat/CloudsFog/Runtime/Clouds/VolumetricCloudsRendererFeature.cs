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

        // The baked noises the clouds are shaped with (see CloudsShapeNoiseGenerator). Kept here for the same reason.
        [HideInInspector]
        [SerializeField] private Texture3D shapeNoise;
        [HideInInspector]
        [SerializeField] private Texture3D detailNoise;

        private Material cloudsMaterial;
        private VolumetricCloudsPass pass;
        private CloudsShadowPass shadowPass;

        public override void Create()
        {
#if UNITY_EDITOR
            cloudsShader = Shader.Find(ShaderName);
            // Found by name, not by path: the folder can be moved anywhere in the project.
            shapeNoise = FindNoise("CloudsShape3D");
            detailNoise = FindNoise("CloudsDetail3D");
#endif
            CoreUtils.Destroy(cloudsMaterial);
            cloudsMaterial = cloudsShader != null ? CoreUtils.CreateEngineMaterial(cloudsShader) : null;
            if (cloudsMaterial != null)
            {
                if (shapeNoise == null || detailNoise == null)
                {
                    Debug.LogWarning("Volumetric Clouds: the noise textures are missing (Textures/CloudsShape3D and CloudsDetail3D).");
                }
                cloudsMaterial.SetTexture("_CloudsShapeNoise", shapeNoise);
                cloudsMaterial.SetTexture("_CloudsDetailNoise", detailNoise);
            }
            pass?.Dispose();
            pass = new VolumetricCloudsPass(cloudsMaterial);
            shadowPass?.Dispose();
            shadowPass = new CloudsShadowPass(cloudsMaterial, pass);
        }

#if UNITY_EDITOR
        private static Texture3D FindNoise(string name)
        {
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets(name + " t:Texture3D"))
            {
                return UnityEditor.AssetDatabase.LoadAssetAtPath<Texture3D>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            }
            return null;
        }
#endif

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            CameraData cameraData = renderingData.cameraData;
            // Tells other shaders whether this camera has a clouds picture.
            Shader.SetGlobalFloat("_CloudsReflectionOn", 0f);
            // An Overlay camera (like the one for the hands) is drawn on top of another camera's picture and clears the depth, so for it everything
            // looks like sky: the clouds would be painted over the walls. Only the Base camera, which has the real depth, draws them.
            bool isCameraOk = cameraData.cameraType != CameraType.Preview && cameraData.cameraType != CameraType.Reflection && !cameraData.camera.orthographic
                && cameraData.renderType == CameraRenderType.Base;
            if (!isCameraOk || cloudsMaterial == null || CloudsQuality.Level == CloudsQualityLevel.Off)
            {
                if (cameraData.cameraType == CameraType.Game && CloudsQuality.Level == CloudsQualityLevel.Off) { shadowPass?.Remove(); }
                return;
            }
            VolumetricCloudsVolume volume = VolumeManager.instance.stack.GetComponent<VolumetricCloudsVolume>();
            if (volume == null || !volume.IsActive())
            {
                shadowPass?.Remove();
                return;
            }
            if (shadowPass.Prepare(renderingData, volume))
            {
                renderer.EnqueuePass(shadowPass);
            }
            // The clouds are drawn only where the sky is seen, so they need to know where the scene's geometry is.
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            Shader.SetGlobalFloat("_CloudsReflectionOn", 1f);
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(cloudsMaterial);
            cloudsMaterial = null;
            pass?.Dispose();
            pass = null;
            shadowPass?.Dispose();
            shadowPass = null;
        }
    }
}
