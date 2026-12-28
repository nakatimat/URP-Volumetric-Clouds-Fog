using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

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
        [FormerlySerializedAs("startingWeather")]
        [SerializeField] private CloudsWeatherType _startingWeather = CloudsWeatherType.Fair;
        [Tooltip("The weathers the sky can change to by itself.")]
        [FormerlySerializedAs("availableWeathers")]
        [SerializeField] private CloudsWeatherType[] _availableWeathers =
            { CloudsWeatherType.Clear, CloudsWeatherType.Fair, CloudsWeatherType.Cloudy, CloudsWeatherType.Overcast, CloudsWeatherType.Storm };
        [Tooltip("How long a change of weather takes, in seconds, when no other time is asked for.")]
        [FormerlySerializedAs("defaultTransitionSeconds")]
        [SerializeField] private float _defaultTransitionSeconds = 25f;
        [Header("Changes by itself")]
        [Tooltip("Turned on, the weather changes to another one from time to time, with no one asking.")]
        [FormerlySerializedAs("changesByItself")]
        [SerializeField] private bool _changesByItself;
        [FormerlySerializedAs("minSecondsBetweenChanges")]
        [SerializeField] private float _minSecondsBetweenChanges = 180f;
        [FormerlySerializedAs("maxSecondsBetweenChanges")]
        [SerializeField] private float _maxSecondsBetweenChanges = 420f;

        private Volume _volume;
        private VolumetricCloudsVolume _clouds;
        private CloudsWeatherValues _from;
        private CloudsWeatherValues _to;
        private float _transitionSeconds;
        private float _transitionElapsed;
        private float _secondsToNextChange;
        private bool _isInitialised;

        /// <summary>The weather being moved to, or the one that has been reached.</summary>
        public CloudsWeatherType Current { get; private set; }

        /// <summary>True while the sky is still changing.</summary>
        public bool IsChanging => _transitionElapsed < _transitionSeconds;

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
            if (_isInitialised)
            {
                return;
            }
            _isInitialised = true;
            _volume = GetComponent<Volume>();
            // volume.profile is a copy that belongs to this Volume: changing it never touches the shared asset.
            VolumeProfile profile = _volume.profile;
            if (!profile.TryGet(out _clouds))
            {
                _clouds = profile.Add<VolumetricCloudsVolume>(true);
                _clouds.enabled.value = true;
            }
            _from = _to = _clouds.EffectiveWeather();
            _transitionSeconds = 0f;
            _transitionElapsed = 0f;
            Current = _startingWeather;
            if (_startingWeather != CloudsWeatherType.Custom)
            {
                SetWeatherNow(_startingWeather);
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
            float time = seconds < 0f ? _defaultTransitionSeconds : seconds;
            if (time <= 0.01f)
            {
                SetWeatherNow(weather);
                return;
            }
            _from = _clouds.EffectiveWeather();
            _to = CloudsWeatherTable.Get(weather);
            // While it moves, the sky is a mix of two weathers, so it is Custom; the target is named again when it is reached.
            _from.ApplyTo(_clouds);
            _clouds.weather.Override(CloudsWeatherType.Custom);
            _transitionSeconds = time;
            _transitionElapsed = 0f;
            Current = weather;
            ScheduleNextChange();
            WeatherChanging?.Invoke(weather);
        }

        /// <summary>Changes to a weather at once, with no transition.</summary>
        public void SetWeatherNow(CloudsWeatherType weather)
        {
            Initialise();
            Current = weather;
            _to = CloudsWeatherTable.Get(weather);
            _from = _to;
            _transitionSeconds = 0f;
            _transitionElapsed = 0f;
            // The numbers are written too, so a later change that starts from here (or a switch to Custom) begins at this weather.
            _to.ApplyTo(_clouds);
            _clouds.weather.Override(weather);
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
                _transitionElapsed += deltaTime;
                float t = Mathf.Clamp01(_transitionElapsed / _transitionSeconds);
                // Slow at the start and at the end, like weather.
                t = t * t * (3f - 2f * t);
                CloudsWeatherValues.Lerp(_from, _to, t).ApplyTo(_clouds);
                if (!IsChanging)
                {
                    _clouds.weather.Override(Current);
                    WeatherReached?.Invoke(Current);
                }
                return;
            }
            if (_changesByItself && _availableWeathers != null && _availableWeathers.Length > 1)
            {
                _secondsToNextChange -= deltaTime;
                if (_secondsToNextChange <= 0f)
                {
                    SetWeather(PickAnother());
                }
            }
        }

        private void ScheduleNextChange()
        {
            _secondsToNextChange = UnityEngine.Random.Range(_minSecondsBetweenChanges, Mathf.Max(_minSecondsBetweenChanges, _maxSecondsBetweenChanges));
        }

        // Any of the available weathers but the one the sky is in.
        private CloudsWeatherType PickAnother()
        {
            CloudsWeatherType picked = Current;
            for (int tries = 0; tries < 8 && picked == Current; tries++)
            {
                picked = _availableWeathers[UnityEngine.Random.Range(0, _availableWeathers.Length)];
            }
            return picked;
        }
    }
}
