using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;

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
        [FormerlySerializedAs("cloudsShader")]
        [SerializeField] private Shader _cloudsShader;

        // The baked noises the clouds are shaped with (see CloudsShapeNoiseGenerator). Kept here for the same reason.
        [HideInInspector]
        [FormerlySerializedAs("shapeNoise")]
        [SerializeField] private Texture3D _shapeNoise;
        [HideInInspector]
        [FormerlySerializedAs("detailNoise")]
        [SerializeField] private Texture3D _detailNoise;

        private Material _cloudsMaterial;
        private VolumetricCloudsPass _pass;
        private CloudsShadowPass _shadowPass;

        public override void Create()
        {
#if UNITY_EDITOR
            _cloudsShader = Shader.Find(ShaderName);
            // Found by name, not by path: the folder can be moved anywhere in the project.
            _shapeNoise = FindNoise("CloudsShape3D");
            _detailNoise = FindNoise("CloudsDetail3D");
#endif
            CoreUtils.Destroy(_cloudsMaterial);
            _cloudsMaterial = _cloudsShader != null ? CoreUtils.CreateEngineMaterial(_cloudsShader) : null;
            if (_cloudsMaterial != null)
            {
                if (_shapeNoise == null || _detailNoise == null)
                {
                    Debug.LogWarning("Volumetric Clouds: the noise textures are missing (Textures/CloudsShape3D and CloudsDetail3D).");
                }
                _cloudsMaterial.SetTexture("_CloudsShapeNoise", _shapeNoise);
                _cloudsMaterial.SetTexture("_CloudsDetailNoise", _detailNoise);
            }
            _pass?.Dispose();
            _pass = new VolumetricCloudsPass(_cloudsMaterial);
            _shadowPass?.Dispose();
            _shadowPass = new CloudsShadowPass(_cloudsMaterial, _pass);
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
            // Tells other shaders (a reflection, for example) whether this camera has a clouds picture.
            Shader.SetGlobalFloat("_CloudsReflectionOn", 0f);
            if (!CanDrawOn(cameraData) || _cloudsMaterial == null || CloudsQuality.Level == CloudsQualityLevel.Off)
            {
                if (cameraData.cameraType == CameraType.Game && CloudsQuality.Level == CloudsQualityLevel.Off) { _shadowPass?.Remove(); }
                return;
            }
            VolumetricCloudsVolume volume = VolumeManager.instance.stack.GetComponent<VolumetricCloudsVolume>();
            if (volume == null || !volume.IsActive())
            {
                _shadowPass?.Remove();
                return;
            }
            if (_shadowPass.Prepare(renderingData, volume))
            {
                renderer.EnqueuePass(_shadowPass);
            }
            // The clouds are drawn only where the sky is seen, so they need to know where the scene's geometry is.
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            Shader.SetGlobalFloat("_CloudsReflectionOn", 1f);
            renderer.EnqueuePass(_pass);
        }

        // An Overlay camera (like the one for the hands) is drawn on top of another camera's picture and clears the depth, so for it everything
        // looks like sky: the clouds would be painted over the walls. Only the Base camera, which has the real depth, draws them.
        private static bool CanDrawOn(CameraData cameraData)
        {
            return cameraData.cameraType != CameraType.Preview && cameraData.cameraType != CameraType.Reflection && !cameraData.camera.orthographic
                && cameraData.renderType == CameraRenderType.Base;
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_cloudsMaterial);
            _cloudsMaterial = null;
            _pass?.Dispose();
            _pass = null;
            _shadowPass?.Dispose();
            _shadowPass = null;
        }
    }
}
