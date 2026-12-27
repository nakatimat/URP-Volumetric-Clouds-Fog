using System;
using System.Collections.Generic;
using UnityEngine;

namespace Clouds
{
    /// <summary>
    /// The kinds of weather of the sky. Custom means "the numbers of the Volume as they are"; every other one is a set of numbers kept in
    /// CloudsWeatherTable, so the same weather looks the same in every scene and can always be compared with another.
    /// </summary>
    public enum CloudsWeatherType { Custom, Clear, Fair, Cloudy, Overcast, Storm }

    /// <summary>The numbers of a weather, as they are while the sky changes from one weather to another.</summary>
    [Serializable]
    public struct CloudsWeatherValues
    {
        public float coverage;
        public float density;
        public float windSpeed;
        public float absorption;
        public float ambientIntensity;
        public Color lightTint;
        public Color shadowTint;

        public static CloudsWeatherValues Lerp(CloudsWeatherValues a, CloudsWeatherValues b, float t)
        {
            return new CloudsWeatherValues
            {
                coverage = Mathf.Lerp(a.coverage, b.coverage, t),
                density = Mathf.Lerp(a.density, b.density, t),
                windSpeed = Mathf.Lerp(a.windSpeed, b.windSpeed, t),
                absorption = Mathf.Lerp(a.absorption, b.absorption, t),
                ambientIntensity = Mathf.Lerp(a.ambientIntensity, b.ambientIntensity, t),
                lightTint = Color.Lerp(a.lightTint, b.lightTint, t),
                shadowTint = Color.Lerp(a.shadowTint, b.shadowTint, t),
            };
        }

        /// <summary>The numbers the Volume has now (what the weather would be if it were Custom).</summary>
        public static CloudsWeatherValues From(VolumetricCloudsVolume clouds)
        {
            return new CloudsWeatherValues
            {
                coverage = clouds.coverage.value,
                density = clouds.density.value,
                windSpeed = clouds.windSpeed.value,
                absorption = clouds.absorption.value,
                ambientIntensity = clouds.ambientIntensity.value,
                lightTint = clouds.lightTint.value,
                shadowTint = clouds.shadowTint.value,
            };
        }

        /// <summary>Writes these numbers into the clouds' settings (and marks them as overridden, so they win over the defaults).</summary>
        public void ApplyTo(VolumetricCloudsVolume clouds)
        {
            clouds.coverage.Override(coverage);
            clouds.density.Override(density);
            clouds.windSpeed.Override(windSpeed);
            clouds.absorption.Override(absorption);
            clouds.ambientIntensity.Override(ambientIntensity);
            clouds.lightTint.Override(lightTint);
            clouds.shadowTint.Override(shadowTint);
        }
    }

    // The numbers of each weather. They are kept here, in one place, and not in the scenes: a weather is a mood the whole game shares.
    public static class CloudsWeatherTable
    {
        private static readonly Color SunTint = new Color(1f, 0.98f, 0.95f);
        private static readonly Color SkyTint = new Color(0.9f, 0.93f, 1f);

        private static Dictionary<CloudsWeatherType, CloudsWeatherPreset> presets;

        /// <summary>
        /// The numbers of a weather. They come from the CloudsWeatherPreset asset of that weather (in a Resources/Weather folder), so they can
        /// be seen and edited in the Inspector; with no asset, the numbers written below are used. Custom gives the numbers of Fair.
        /// </summary>
        public static CloudsWeatherValues Get(CloudsWeatherType type)
        {
            if (presets == null || presets.Count == 0)
            {
                presets = new Dictionary<CloudsWeatherType, CloudsWeatherPreset>();
                foreach (CloudsWeatherPreset preset in Resources.LoadAll<CloudsWeatherPreset>("Weather"))
                {
                    presets[preset.type] = preset;
                }
            }
            if (presets.TryGetValue(type, out CloudsWeatherPreset found) && found != null)
            {
                return found.Values;
            }
            return Defaults(type);
        }

        /// <summary>The numbers each weather starts with, used to make the assets and when an asset is missing.</summary>
        public static CloudsWeatherValues Defaults(CloudsWeatherType type)
        {
            switch (type)
            {
                case CloudsWeatherType.Clear:
                    return Make(0.34f, 0.8f, 6f, 1.0f, 1.5f, SunTint, SkyTint);
                case CloudsWeatherType.Cloudy:
                    return Make(0.7f, 1.1f, 14f, 1.1f, 1.4f, new Color(0.95f, 0.95f, 0.96f), new Color(0.82f, 0.85f, 0.92f));
                case CloudsWeatherType.Overcast:
                    return Make(0.88f, 1.2f, 9f, 1.2f, 1.3f, new Color(0.8f, 0.82f, 0.86f), new Color(0.7f, 0.73f, 0.8f));
                case CloudsWeatherType.Storm:
                    return Make(0.97f, 1.6f, 30f, 1.5f, 1.0f, new Color(0.55f, 0.57f, 0.62f), new Color(0.45f, 0.47f, 0.55f));
                default:
                    return Make(0.52f, 1.0f, 10f, 1.0f, 1.4f, SunTint, SkyTint);
            }
        }

        private static CloudsWeatherValues Make(float coverage, float density, float windSpeed, float absorption, float ambient, Color light, Color shadow)
        {
            return new CloudsWeatherValues
            {
                coverage = coverage,
                density = density,
                windSpeed = windSpeed,
                absorption = absorption,
                ambientIntensity = ambient,
                lightTint = light,
                shadowTint = shadow,
            };
        }
    }
}
