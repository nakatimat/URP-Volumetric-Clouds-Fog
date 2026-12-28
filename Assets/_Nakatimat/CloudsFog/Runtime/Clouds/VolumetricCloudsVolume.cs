using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Clouds
{
    /// <summary>How big the picture of the clouds is, compared with the screen. Smaller is cheaper and softer.</summary>
    public enum CloudsResolution { Quarter = 4, Half = 2, Full = 1 }

    [Serializable]
    public sealed class CloudsResolutionParameter : VolumeParameter<CloudsResolution>
    {
        public CloudsResolutionParameter(CloudsResolution value, bool overrideState = false) : base(value, overrideState) { }
    }

    [Serializable]
    public sealed class CloudsWeatherParameter : VolumeParameter<CloudsWeatherType>
    {
        public CloudsWeatherParameter(CloudsWeatherType value, bool overrideState = false) : base(value, overrideState) { }
    }

    // The settings of the volumetric clouds, as a Volume override: put it in any Volume of the scene (a global one for the whole sky) and turn
    // "Enabled" on. The clouds are one flat layer of the sky between two altitudes, in metres, drawn only where the sky is seen, and lit by the
    // scene's main light and ambient light, so they follow the time of day by themselves. They need the VolumetricCloudsRendererFeature.
    [VolumeComponentMenu("nakatimat/Volumetric Clouds")]
    [VolumeRequiresRendererFeatures(typeof(VolumetricCloudsRendererFeature))]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    public sealed class VolumetricCloudsVolume : VolumeComponent, IPostProcessComponent
    {
        // A component that is in no Volume is at its default, so this is what tells "a Volume has the clouds" from "no Volume has them":
        // off by default, and the editor of the override turns it on when the override is added.
        [HideInInspector]
        public BoolParameter enabled = new BoolParameter(false, BoolParameter.DisplayType.EnumPopup, true);

        [Header("Weather")]
        [Tooltip("Any one but Custom uses its own set of numbers (CloudsWeatherTable) and ignores the Custom numbers below.")]
        public CloudsWeatherParameter weather = new CloudsWeatherParameter(CloudsWeatherType.Fair, true);

        [Header("Layer")]
        [Tooltip("The altitude of the bottom of the clouds, in metres above the world's zero.")]
        public MinFloatParameter bottomAltitude = new MinFloatParameter(900f, 0f);
        [Tooltip("How tall the layer is, in metres.")]
        public MinFloatParameter thickness = new MinFloatParameter(900f, 50f);
        [Tooltip("Farther than this the clouds fade away into the horizon, in metres.")]
        public MinFloatParameter fadeDistance = new MinFloatParameter(30000f, 1000f);

        [Header("Shape")]
        [Tooltip("Custom weather: how much of the sky is covered. 0 is clear, 1 is overcast.")]
        public ClampedFloatParameter coverage = new ClampedFloatParameter(0.5f, 0f, 1f);
        [Tooltip("Custom weather: how dense the clouds are. More makes thick clouds that block the light.")]
        public ClampedFloatParameter density = new ClampedFloatParameter(1f, 0f, 3f);
        [Tooltip("The size of the clouds, in metres: how far apart the big shapes are.")]
        public MinFloatParameter cloudSize = new MinFloatParameter(3000f, 100f);
        [Tooltip("How much the small shapes eat into the big ones. More looks more ragged.")]
        public ClampedFloatParameter detail = new ClampedFloatParameter(0.65f, 0f, 1f);
        [Tooltip("The size of the small shapes compared with the big ones. Higher is finer.")]
        public ClampedFloatParameter detailScale = new ClampedFloatParameter(10f, 1f, 16f);

        [Header("Wind")]
        [Tooltip("Where the wind blows the clouds to, in degrees: 0 is +Z, 90 is +X.")]
        public ClampedFloatParameter windDirection = new ClampedFloatParameter(90f, 0f, 360f);
        [Tooltip("Custom weather: how fast the clouds drift, in metres per second.")]
        public MinFloatParameter windSpeed = new MinFloatParameter(10f, 0f);

        [Header("Light")]
        [Tooltip("How bright the sun makes the clouds.")]
        public ClampedFloatParameter sunIntensity = new ClampedFloatParameter(1.15f, 0f, 6f);
        [Tooltip("The clouds never get brighter than this; darker tones are untouched. Above 1 they can burn to white without tone mapping.")]
        public ClampedFloatParameter maxBrightness = new ClampedFloatParameter(0.95f, 0.2f, 4f);
        [Tooltip("Custom weather: how bright the sky light is inside the clouds.")]
        public ClampedFloatParameter ambientIntensity = new ClampedFloatParameter(1.2f, 0f, 4f);
        [Tooltip("Custom weather: how fast light fades inside a cloud. More makes darker bellies.")]
        public ClampedFloatParameter absorption = new ClampedFloatParameter(1f, 0.1f, 4f);
        [Tooltip("How much the clouds glow when the sun is behind them (the silver lining).")]
        public ClampedFloatParameter silverLining = new ClampedFloatParameter(0.7f, 0f, 0.95f);
        [Tooltip("Custom weather: multiplied over the sun's light on the clouds.")]
        public ColorParameter lightTint = new ColorParameter(new Color(1f, 0.98f, 0.95f), true, false, true);
        [Tooltip("Custom weather: multiplied over the sky light in the clouds (the shadowed side).")]
        public ColorParameter shadowTint = new ColorParameter(new Color(0.9f, 0.93f, 1f), true, false, true);

        [Header("Shadows")]
        [Tooltip("How dark the shade of the clouds is on the ground and the fog. 0 turns it off.")]
        public ClampedFloatParameter shadowStrength = new ClampedFloatParameter(0.7f, 0f, 1f);

        [Tooltip("The size of the patches of shade, in metres. 0 makes them as big as the clouds, which is how the real sky does it; "
            + "a small map needs smaller patches, or it is all in the sun or all in the shade.")]
        public MinFloatParameter shadowSize = new MinFloatParameter(0f, 0f);

        [Header("Quality")]
        [Tooltip("Steps through the layer for each pixel. More is smoother and slower.")]
        public ClampedIntParameter steps = new ClampedIntParameter(64, 8, 128);
        [Tooltip("Steps toward the sun to find the shadow inside the cloud.")]
        public ClampedIntParameter lightSteps = new ClampedIntParameter(5, 1, 8);
        [Tooltip("The size of the picture of the clouds compared with the screen.")]
        public CloudsResolutionParameter resolution = new CloudsResolutionParameter(CloudsResolution.Half);

        /// <summary>The numbers the sky really has: the chosen weather's set, or the Volume's own numbers when it is Custom.</summary>
        public CloudsWeatherValues EffectiveWeather()
        {
            return weather.value == CloudsWeatherType.Custom ? CloudsWeatherValues.From(this) : CloudsWeatherTable.Get(weather.value);
        }

        public bool IsActive()
        {
            if (!enabled.value)
            {
                return false;
            }
            CloudsWeatherValues values = EffectiveWeather();
            return values.density > 0f && values.coverage > 0f;
        }
    }
}
