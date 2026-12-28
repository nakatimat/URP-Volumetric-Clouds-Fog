using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Serialization;

namespace Fog
{
    // Adds the volumetric fog to the renderer. It only does anything while a Volume with VolumetricFogVolume is on. Render Graph only.
    [Tooltip("Adds volumetric fog.")]
    [DisallowMultipleRendererFeature("Volumetric Fog")]
    public sealed class VolumetricFogRendererFeature : ScriptableRendererFeature
    {
        private const string ShaderName = "Hidden/nakatimat/Fog/Volumetric Fog";

        // Kept in the renderer asset, so both are in the build even though nothing else points to them.
        [HideInInspector]
        [FormerlySerializedAs("fogShader")]
        [SerializeField] private Shader _fogShader;
        [HideInInspector]
        [FormerlySerializedAs("noise")]
        [SerializeField] private Texture3D _noise;

        [HideInInspector]
        [FormerlySerializedAs("integrate")]
        [SerializeField] private ComputeShader _integrate;

        [Tooltip("On: the fog is drawn before the transparent things, and their shaders add the fog of their own distance "
            + "(FogTransparent.hlsl). Off: it is drawn over them, at the distance of what is behind; for scenes whose transparent "
            + "shaders do not know the fog.")]
        [FormerlySerializedAs("beforeTransparents")]
        [SerializeField] private bool _beforeTransparents = true;

        private Material _material;
        private VolumetricFogPass _pass;

        public override void Create()
        {
#if UNITY_EDITOR
            _fogShader = Shader.Find(ShaderName);
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("FogIntegrate t:ComputeShader"))
            {
                _integrate = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                break;
            }
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("CloudsNoise3D t:Texture3D"))
            {
                _noise = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture3D>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                break;
            }
#endif
            CoreUtils.Destroy(_material);
            _pass?.Dispose();
            _material = _fogShader != null ? CoreUtils.CreateEngineMaterial(_fogShader) : null;
            if (_material != null)
            {
                _material.SetTexture("_FogNoise", _noise);
            }
            _pass = new VolumetricFogPass(_material, _integrate);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            CameraData cameraData = renderingData.cameraData;
            // Each camera starts with no fog for the transparent things; the pass turns it on when it has drawn one.
            Shader.SetGlobalFloat(VolumetricFogPass.TransparentOnId, 0f);
            // Overlay cameras clear the depth, so only the Base camera draws the fog.
            bool isCameraOk = cameraData.cameraType != CameraType.Preview && cameraData.cameraType != CameraType.Reflection
                && !cameraData.camera.orthographic && cameraData.renderType == CameraRenderType.Base;
            if (!isCameraOk || _material == null || _integrate == null)
            {
                return;
            }
            VolumetricFogVolume volume = VolumeManager.instance.stack.GetComponent<VolumetricFogVolume>();
            if (volume == null || !volume.IsActive())
            {
                return;
            }
            _pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            // One after "before transparents", so effects that draw solid surfaces at that moment are inside the fog too.
            _pass.renderPassEvent = _beforeTransparents ? RenderPassEvent.BeforeRenderingTransparents + 1 : RenderPassEvent.BeforeRenderingPostProcessing;
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_material);
            _material = null;
            _pass?.Dispose();
            _pass = null;
        }
    }
}
