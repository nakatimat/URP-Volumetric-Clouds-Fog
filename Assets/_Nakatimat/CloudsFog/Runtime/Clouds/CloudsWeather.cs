using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Clouds
{
    // The weather of the sky. It sits on the Volume that holds the clouds and moves the clouds' numbers from one weather to another,
    // smoothly, over a few seconds. Call SetWeather from anything (a day cycle, an event, a story moment), or let it change by itself.
    // It works on a copy of the Volume's profile, so the asset is never changed. Other systems (fog, rain, the sun's strength) can
    // listen to WeatherChanging to follow. The numbers of each weather come from CloudsWeatherTable (and its preset assets, if any).
    [RequireComponent(typeof(Volume))]
    [AddComponentMenu("nakatimat/Clouds/Clouds Weather")]
    public class CloudsWeather : MonoBehaviour
    {
        [Tooltip("The weather the sky starts with when the game begins. Custom leaves the sky as the Volume has it.")]
        [SerializeField] private CloudsWeatherType startingWeather = CloudsWeatherType.Fair;
        [Tooltip("The weathers the sky can change to by itself.")]
        [SerializeField] private CloudsWeatherType[] availableWeathers =
            { CloudsWeatherType.Clear, CloudsWeatherType.Fair, CloudsWeatherType.Cloudy, CloudsWeatherType.Overcast, CloudsWeatherType.Storm };
        [Tooltip("How long a change of weather takes, in seconds, when no other time is asked for.")]
        [SerializeField] private float defaultTransitionSeconds = 25f;
        [Header("Changes by itself")]
        [Tooltip("Turned on, the weather changes to another one from time to time, with no one asking.")]
        [SerializeField] private bool changesByItself;
        [SerializeField] private float minSecondsBetweenChanges = 180f;
        [SerializeField] private float maxSecondsBetweenChanges = 420f;

        private Volume volume;
        private VolumetricCloudsVolume clouds;
        private CloudsWeatherValues from;
        private CloudsWeatherValues to;
        private float transitionSeconds;
        private float transitionElapsed;
        private float secondsToNextChange;
        private bool isInitialised;

        /// <summary>The weather being moved to, or the one that has been reached.</summary>
        public CloudsWeatherType Current { get; private set; }

        /// <summary>True while the sky is still changing.</summary>
        public bool IsChanging => transitionElapsed < transitionSeconds;

        /// <summary>Raised the moment a change of weather starts, with the weather it is changing to.</summary>
        public event Action<CloudsWeatherType> WeatherChanging;

        /// <summary>Raised when the sky has finished changing, with the weather it has reached.</summary>
        public event Action<CloudsWeatherType> WeatherReached;

        /// <summary>The weather of the scene, if there is one.</summary>
        public static CloudsWeather Instance { get; private set; }

        // Statics survive a Play session when the Editor skips the domain reload; start clean every time.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            Initialise();
        }

        private void OnEnable()
        {
            Instance = this;
        }

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>Gets the clouds' settings ready (a copy of the Volume's profile, with the clouds in it) and puts the starting weather on them.</summary>
        public void Initialise()
        {
            if (isInitialised)
            {
                return;
            }
            isInitialised = true;
            volume = GetComponent<Volume>();
            // volume.profile is a copy that belongs to this Volume: changing it never touches the shared asset.
            VolumeProfile profile = volume.profile;
            if (!profile.TryGet(out clouds))
            {
                clouds = profile.Add<VolumetricCloudsVolume>(true);
                clouds.enabled.value = true;
            }
            from = to = clouds.EffectiveWeather();
            transitionSeconds = 0f;
            transitionElapsed = 0f;
            Current = startingWeather;
            if (startingWeather != CloudsWeatherType.Custom)
            {
                SetWeatherNow(startingWeather);
            }
            ScheduleNextChange();
        }

        /// <summary>Changes to a weather, taking the given time (or the default one if it is negative). Zero or less than a frame is at once.</summary>
        public void SetWeather(CloudsWeatherType weather, float seconds = -1f)
        {
            Initialise();
            if (weather == CloudsWeatherType.Custom)
            {
                return;
            }
            float time = seconds < 0f ? defaultTransitionSeconds : seconds;
            if (time <= 0.01f)
            {
                SetWeatherNow(weather);
                return;
            }
            from = clouds.EffectiveWeather();
            to = CloudsWeatherTable.Get(weather);
            // While it moves, the sky is a mix of two weathers, so it is Custom; the target is named again when it is reached.
            from.ApplyTo(clouds);
            clouds.weather.Override(CloudsWeatherType.Custom);
            transitionSeconds = time;
            transitionElapsed = 0f;
            Current = weather;
            ScheduleNextChange();
            WeatherChanging?.Invoke(weather);
        }

        /// <summary>Changes to a weather at once, with no transition.</summary>
        public void SetWeatherNow(CloudsWeatherType weather)
        {
            Initialise();
            Current = weather;
            to = CloudsWeatherTable.Get(weather);
            from = to;
            transitionSeconds = 0f;
            transitionElapsed = 0f;
            // The numbers are written too, so a later change that starts from here (or a switch to Custom) begins at this weather.
            to.ApplyTo(clouds);
            clouds.weather.Override(weather);
            WeatherChanging?.Invoke(weather);
            WeatherReached?.Invoke(weather);
            ScheduleNextChange();
        }

        /// <summary>Moves time forward. Update calls it every frame; it is public so a change of weather can be tested without playing.</summary>
        public void Tick(float deltaTime)
        {
            Initialise();
            if (IsChanging)
            {
                transitionElapsed += deltaTime;
                float t = Mathf.Clamp01(transitionElapsed / transitionSeconds);
                // Slow at the start and at the end, like weather.
                t = t * t * (3f - 2f * t);
                CloudsWeatherValues.Lerp(from, to, t).ApplyTo(clouds);
                if (!IsChanging)
                {
                    clouds.weather.Override(Current);
                    WeatherReached?.Invoke(Current);
                }
                return;
            }
            if (changesByItself && availableWeathers != null && availableWeathers.Length > 1)
            {
                secondsToNextChange -= deltaTime;
                if (secondsToNextChange <= 0f)
                {
                    SetWeather(PickAnother());
                }
            }
        }

        private void ScheduleNextChange()
        {
            secondsToNextChange = UnityEngine.Random.Range(minSecondsBetweenChanges, Mathf.Max(minSecondsBetweenChanges, maxSecondsBetweenChanges));
        }

        // Any of the available weathers but the one the sky is in.
        private CloudsWeatherType PickAnother()
        {
            CloudsWeatherType picked = Current;
            for (int tries = 0; tries < 8 && picked == Current; tries++)
            {
                picked = availableWeathers[UnityEngine.Random.Range(0, availableWeathers.Length)];
            }
            return picked;
        }
    }
}
