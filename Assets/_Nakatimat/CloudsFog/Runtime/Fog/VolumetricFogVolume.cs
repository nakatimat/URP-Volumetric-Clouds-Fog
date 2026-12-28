using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Fog
{
    // The settings of the volumetric fog, as a Volume override. The view is cut into cells that are lit and added up, lit by the main light
    // (with its shadows, which make the light shafts), the ambient light and, on Forward+, the point and spot lights.
    [VolumeComponentMenu("nakatimat/Volumetric Fog")]
    [VolumeRequiresRendererFeatures(typeof(VolumetricFogRendererFeature))]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class VolumetricFogVolume : VolumeComponent, IPostProcessComponent
    {
        [HideInInspector]
        public BoolParameter enabled = new BoolParameter(false, BoolParameter.DisplayType.EnumPopup, true);

        [Header("Fog")]
        [Tooltip("How much fog there is in a metre of air.")]
        public ClampedFloatParameter density = new ClampedFloatParameter(0.03f, 0f, 1f);
        [Tooltip("The colour of the fog: how much of each colour of light it sends back.")]
        public ColorParameter color = new ColorParameter(new Color(0.85f, 0.88f, 0.92f), false, false, true);
        [Tooltip("Up to this altitude (metres) the fog is at full density.")]
        public FloatParameter baseHeight = new FloatParameter(0f);
        [Tooltip("How fast the fog thins above the base height. 0 is the same fog at every altitude.")]
        public ClampedFloatParameter heightFalloff = new ClampedFloatParameter(0.15f, 0f, 2f);
        [Tooltip("The fog is computed up to this distance, in metres.")]
        public MinFloatParameter maxDistance = new MinFloatParameter(100f, 1f);

        [Header("Light")]
        [Tooltip("How bright the main light makes the fog.")]
        public ClampedFloatParameter sunIntensity = new ClampedFloatParameter(1f, 0f, 8f);
        [Tooltip("How bright the ambient light makes the fog.")]
        public ClampedFloatParameter ambientIntensity = new ClampedFloatParameter(1f, 0f, 4f);
        [Tooltip("Point and spot lights in the fog (Forward+ only). 0 turns them off.")]
        public ClampedFloatParameter localLightsIntensity = new ClampedFloatParameter(1f, 0f, 8f);
        [Tooltip("How much the fog glows around the light you look toward.")]
        public ClampedFloatParameter anisotropy = new ClampedFloatParameter(0.6f, 0f, 0.85f);

        [Tooltip("The fog never gets brighter than this; darker tones are untouched. Above 1 it can burn to white without tone mapping.")]
        public ClampedFloatParameter maxBrightness = new ClampedFloatParameter(0.9f, 0.2f, 4f);

        [Header("God rays (screen space)")]
        [Tooltip("Warm rays streaming from the sun while it is on screen. 0 turns them off.")]
        public ClampedFloatParameter godRaysIntensity = new ClampedFloatParameter(0f, 0f, 4f);
        [Tooltip("How far toward the sun each pixel looks. More makes longer rays.")]
        public ClampedFloatParameter godRaysLength = new ClampedFloatParameter(0.9f, 0.1f, 1f);
        [Tooltip("How much of the light is kept from one sample to the next. Lower fades the rays sooner.")]
        public ClampedFloatParameter godRaysDecay = new ClampedFloatParameter(0.95f, 0.8f, 1f);

        [Header("Banks of fog")]
        [Tooltip("0 is an even fog, 1 is separate banks.")]
        public ClampedFloatParameter noiseAmount = new ClampedFloatParameter(0.35f, 0f, 1f);
        [Tooltip("The size of the banks, in metres.")]
        public MinFloatParameter noiseSize = new MinFloatParameter(12f, 1f);
        [Tooltip("Where the wind blows, in degrees: 0 is +Z, 90 is +X.")]
        public ClampedFloatParameter windDirection = new ClampedFloatParameter(90f, 0f, 360f);
        [Tooltip("Metres per second.")]
        public MinFloatParameter windSpeed = new MinFloatParameter(1f, 0f);

        [Header("Quality")]
        [Tooltip("The size of a fog cell on screen, in pixels. Smaller is finer and slower.")]
        public ClampedIntParameter cellSize = new ClampedIntParameter(6, 4, 16);
        [Tooltip("How much of the fog of the frames before is kept. Higher is smoother and slower to react to changes.")]
        public ClampedFloatParameter smoothing = new ClampedFloatParameter(0.93f, 0f, 0.97f);

        public bool IsActive()
        {
            return enabled.value && (density.value > 0f || godRaysIntensity.value > 0f);
        }
    }
}
