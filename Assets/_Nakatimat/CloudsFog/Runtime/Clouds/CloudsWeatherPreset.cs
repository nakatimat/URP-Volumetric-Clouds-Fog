using UnityEngine;

namespace Clouds
{
    // The numbers of one weather of the sky, as a small asset, so they can be seen and changed in the Inspector. The dropdown "Weather" of
    // the Volumetric Clouds override reads the asset whose Type matches (put the assets in any Resources/Weather folder). Edit one and every Volume
    // with that weather changes. To add a weather, add a value to CloudsWeatherType and give it numbers in CloudsWeatherTable.
    [CreateAssetMenu(menuName = "nakatimat/Clouds/Weather Preset", fileName = "Weather_New")]
    public class CloudsWeatherPreset : ScriptableObject
    {
        [Tooltip("Which weather of the dropdown these numbers are.")]
        public CloudsWeatherType type = CloudsWeatherType.Fair;
        [Range(0f, 1f)] public float coverage = 0.5f;
        [Range(0f, 3f)] public float density = 1f;
        [Min(0f)] public float windSpeed = 10f;
        [Range(0.1f, 4f)] public float absorption = 1f;
        [Range(0f, 4f)] public float ambientIntensity = 1.4f;
        public Color lightTint = new Color(1f, 0.98f, 0.95f);
        public Color shadowTint = new Color(0.9f, 0.93f, 1f);

        public CloudsWeatherValues Values => new CloudsWeatherValues
        {
            coverage = coverage,
            density = density,
            windSpeed = windSpeed,
            absorption = absorption,
            ambientIntensity = ambientIntensity,
            lightTint = lightTint,
            shadowTint = shadowTint,
        };
    }
}
