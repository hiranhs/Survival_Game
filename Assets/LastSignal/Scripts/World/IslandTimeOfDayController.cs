using LastSignal.Objectives;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LastSignal.World
{
    public class IslandTimeOfDayController : MonoBehaviour
    {
        public static IslandTimeOfDayController Instance { get; private set; }

        public enum TimePhase
        {
            Day,
            Evening,
            Night
        }

        [Header("Scene Lighting References (Auto-Detected if Empty)")]
        public Light sunLight;

        [Header("Story Trigger - Shift to Evening After 3 Rabbits")]
        public string eveningTriggerObjectiveId = "hunt_rabbits_food";
        public int eveningTriggerRabbitMeatCount = 3;
        public float eveningTransitionDuration = 30f;

        [Header("Warm Orange Evening Target (Golden Sunset - NOT Dark!)")]
        public Vector3 eveningSunEuler = new Vector3(20.5f, -22f, 0f);
        public float eveningSunIntensityLux = 64000f;
        public float eveningSunTemperatureK = 3150f;
        public Color eveningSunColorTint = new Color(1.0f, 0.78f, 0.52f, 1f);
        public float eveningExposureCompensation = -0.28f;
        public float eveningPostExposure = -0.05f;
        public Color eveningFogTint = new Color(1.0f, 0.68f, 0.38f, 1f);
        public float eveningFogMeanFreePath = 320f;
        public float eveningFogAnisotropy = 0.72f;
        public Color eveningHorizonTint = new Color(1.0f, 0.60f, 0.28f, 1f);
        public Color eveningZenithTint = new Color(0.68f, 0.72f, 0.94f, 1f);
        public Color eveningColorFilter = new Color(1.0f, 0.90f, 0.78f, 1f);

        [Header("Automatic Moonlit Night - After Eating Campfire Food")]
        public string nightTriggerObjectiveId = "cook_rabbit_meat";
        public float nightTransitionDuration = 10f;
        public Vector3 nightSunEuler = new Vector3(36f, 145f, 0f);
        public float nightSunIntensityLux = 28000f;
        public float nightSunTemperatureK = 9200f;
        public Color nightSunColorTint = new Color(0.68f, 0.80f, 1.0f, 1f);

        [Header("Moonlit Night Sky & Exposure (Crisp Deep Blue Moonlit Sky)")]
        public float nightExposureCompensation = -0.60f;
        public float nightPostExposure = -0.08f;
        public float nightSkyExposure = -0.95f;
        public Color nightAirTint = new Color(0.52f, 0.64f, 0.88f, 1f);
        public Color nightHorizonTint = new Color(0.46f, 0.56f, 0.78f, 1f);
        public Color nightZenithTint = new Color(0.28f, 0.38f, 0.66f, 1f);
        public Color nightFogTint = new Color(0.42f, 0.52f, 0.72f, 1f);
        public float nightFogMeanFreePath = 290f;

        public TimePhase CurrentPhase => _targetPhase;
        public float EveningBlend => _eveningBlend;
        public bool IsEveningOrLater => _targetPhase != TimePhase.Day;

        private TimePhase _targetPhase = TimePhase.Day;
        private bool _subscribedToObjectives;
        private float _checkTimer;

        // Captured daytime baseline from the live scene Sun at Start
        private Quaternion _daySunRot;
        private float _daySunIntensity = 130000f;
        private float _daySunTemp = 6500f;
        private Color _daySunColor = Color.white;
        private bool _dayUseTemp = true;
        private LightShadows _daySunShadows = LightShadows.Soft;
        private bool _hasBaseline;

        private float _eveningBlend;
        private float _eveningTarget;
        private float _nightBlend;
        private float _nightTarget;
        private float _transitionDuration = 30f;

        private Volume _eveningVolume;
        private VolumeProfile _eveningProfile;
        private Volume _nightVolume;
        private VolumeProfile _nightProfile;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            if (eveningSunIntensityLux <= 36000f && eveningExposureCompensation <= -0.50f)
            {
                eveningSunEuler = new Vector3(20.5f, -22f, 0f);
                eveningSunIntensityLux = 64000f;
                eveningSunTemperatureK = 3150f;
                eveningSunColorTint = new Color(1.0f, 0.78f, 0.52f, 1f);
                eveningExposureCompensation = -0.28f;
                eveningPostExposure = -0.05f;
                eveningFogTint = new Color(1.0f, 0.68f, 0.38f, 1f);
                eveningFogMeanFreePath = 320f;
                eveningHorizonTint = new Color(1.0f, 0.60f, 0.28f, 1f);
                eveningZenithTint = new Color(0.68f, 0.72f, 0.94f, 1f);
                eveningColorFilter = new Color(1.0f, 0.90f, 0.78f, 1f);
            }
            if (eveningTransitionDuration < 20f)
            {
                eveningTransitionDuration = 30f;
            }
            if (nightSunEuler.x < 10f || nightSunIntensityLux < 20000f || nightSkyExposure < -1.5f)
            {
                nightSunEuler = new Vector3(36f, 145f, 0f);
                nightSunIntensityLux = 28000f;
                nightSunTemperatureK = 9200f;
                nightSunColorTint = new Color(0.68f, 0.80f, 1.0f, 1f);
                nightExposureCompensation = -0.60f;
                nightPostExposure = -0.08f;
                nightSkyExposure = -0.95f;
                nightAirTint = new Color(0.52f, 0.64f, 0.88f, 1f);
                nightHorizonTint = new Color(0.46f, 0.56f, 0.78f, 1f);
                nightZenithTint = new Color(0.28f, 0.38f, 0.66f, 1f);
                nightFogTint = new Color(0.42f, 0.52f, 0.72f, 1f);
                nightFogMeanFreePath = 290f;
            }

            ResolveSunLight();
            CaptureDaytimeBaseline();
            BuildRuntimeEveningVolume();
            TrySubscribeObjectiveEvents();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;

            if (_subscribedToObjectives && ObjectiveManager.Instance != null)
            {
                ObjectiveManager.Instance.OnObjectiveCompleted -= HandleObjectiveCompleted;
            }

            if (_eveningProfile != null)
            {
                Destroy(_eveningProfile);
                _eveningProfile = null;
            }
            if (_nightProfile != null)
            {
                Destroy(_nightProfile);
                _nightProfile = null;
            }
        }

        private void Update()
        {
            if (!_subscribedToObjectives)
            {
                TrySubscribeObjectiveEvents();
            }

            if (_targetPhase == TimePhase.Day)
            {
                _checkTimer -= Time.deltaTime;
                if (_checkTimer <= 0f)
                {
                    _checkTimer = 0.25f;
                    CheckRabbitMeatFallbackTrigger();
                }
            }

            bool changed = false;
            float speed = 1f / Mathf.Max(0.2f, _transitionDuration);

            if (!Mathf.Approximately(_eveningBlend, _eveningTarget))
            {
                _eveningBlend = Mathf.MoveTowards(_eveningBlend, _eveningTarget, Time.deltaTime * speed);
                changed = true;
            }

            if (!Mathf.Approximately(_nightBlend, _nightTarget))
            {
                _nightBlend = Mathf.MoveTowards(_nightBlend, _nightTarget, Time.deltaTime * speed);
                changed = true;
            }

            if (changed)
            {
                ApplyCurrentLighting();
            }
        }

        public void TransitionToEvening()
        {
            TransitionToEvening(eveningTransitionDuration);
        }

        public void TransitionToEvening(float duration, bool showToast = false)
        {
            if (_targetPhase == TimePhase.Evening || _targetPhase == TimePhase.Night) return;

            ResolveSunLight();
            if (!_hasBaseline) CaptureDaytimeBaseline();
            if (_eveningVolume == null) BuildRuntimeEveningVolume();

            _targetPhase = TimePhase.Evening;
            _transitionDuration = Mathf.Max(0.25f, duration);
            _eveningTarget = 1f;
            _nightTarget = 0f;

        }

        public void TransitionToNight(float duration = -1f)
        {
            if (_targetPhase == TimePhase.Night) return;

            ResolveSunLight();
            if (!_hasBaseline) CaptureDaytimeBaseline();
            if (_eveningVolume == null) BuildRuntimeEveningVolume();
            if (_nightVolume == null) BuildRuntimeNightVolume();

            _targetPhase = TimePhase.Night;
            _transitionDuration = Mathf.Max(0.25f, duration > 0f ? duration : nightTransitionDuration);
            _eveningTarget = 1f;
            _nightTarget = 1f;

        }

        public void TransitionToNightContextMenu()
        {
            TransitionToNight(nightTransitionDuration);
        }

        public void ResetToDay(float duration = 1.5f)
        {
            _targetPhase = TimePhase.Day;
            _transitionDuration = Mathf.Max(0.2f, duration);
            _eveningTarget = 0f;
            _nightTarget = 0f;
        }

        public void SetMorningSunriseImmediate()
        {
            SetMorningSunriseImmediate(52f);
        }

        public void SetMorningSunriseImmediate(float sunSkyYawDeg)
        {
            ResolveSunLight();
            if (!_hasBaseline) CaptureDaytimeBaseline();
            if (_eveningVolume == null) BuildRuntimeEveningVolume();

            _targetPhase = TimePhase.Day;
            _nightBlend = 0f;
            _nightTarget = 0f;
            _eveningBlend = 0.28f;
            _eveningTarget = 0.28f;
            ApplyCurrentLighting();

            if (sunLight != null)
            {
                Vector3 towardSunInSky = Quaternion.Euler(-16.5f, sunSkyYawDeg, 0f) * Vector3.forward;
                sunLight.transform.rotation = Quaternion.LookRotation(-towardSunInSky, Vector3.up);
                sunLight.intensity = 115000f;
                sunLight.useColorTemperature = true;
                sunLight.colorTemperature = 4400f;
                sunLight.color = new Color(1.0f, 0.92f, 0.78f, 1f);
            }
        }

        private void TrySubscribeObjectiveEvents()
        {
            if (_subscribedToObjectives || ObjectiveManager.Instance == null) return;
            ObjectiveManager.Instance.OnObjectiveCompleted += HandleObjectiveCompleted;
            _subscribedToObjectives = true;
        }

        private void HandleObjectiveCompleted(StoryObjective completed)
        {
            if (completed == null) return;
            if (!string.IsNullOrEmpty(eveningTriggerObjectiveId) &&
                string.Equals(completed.id, eveningTriggerObjectiveId, System.StringComparison.OrdinalIgnoreCase))
            {
                TransitionToEvening(eveningTransitionDuration);
            }
            else if (!string.IsNullOrEmpty(nightTriggerObjectiveId) &&
                string.Equals(completed.id, nightTriggerObjectiveId, System.StringComparison.OrdinalIgnoreCase))
            {
                TransitionToNight(nightTransitionDuration);
            }
        }

        private void CheckRabbitMeatFallbackTrigger()
        {
            if (eveningTriggerRabbitMeatCount <= 0) return;

            FirstPersonAxeController axe = FindFirstObjectByType<FirstPersonAxeController>();
            if (axe != null && axe.rabbitMeatCount >= eveningTriggerRabbitMeatCount)
            {
                TransitionToEvening(eveningTransitionDuration);
            }
        }

        private void ResolveSunLight()
        {
            if (sunLight != null) return;

            GameObject sunGo = GameObject.Find("Sun");
            if (sunGo != null)
            {
                sunLight = sunGo.GetComponent<Light>();
            }

            if (sunLight == null)
            {
                Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null && lights[i].type == LightType.Directional && lights[i].isActiveAndEnabled)
                    {
                        sunLight = lights[i];
                        break;
                    }
                }
            }
        }

        private void CaptureDaytimeBaseline()
        {
            if (sunLight == null) return;
            _daySunRot = sunLight.transform.rotation;
            _daySunIntensity = sunLight.intensity;
            _daySunTemp = sunLight.colorTemperature;
            _daySunColor = sunLight.color;
            _dayUseTemp = sunLight.useColorTemperature;
            _daySunShadows = sunLight.shadows;
            _hasBaseline = true;
        }

        private void BuildRuntimeEveningVolume()
        {
            if (_eveningVolume != null) return;

            GameObject volObj = new GameObject("Runtime_EveningAtmosphereVolume");
            volObj.transform.SetParent(transform, false);

            _eveningVolume = volObj.AddComponent<Volume>();
            _eveningVolume.isGlobal = true;
            _eveningVolume.priority = 12f;
            _eveningVolume.weight = 0f;

            _eveningProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _eveningProfile.name = "LastSignal_RuntimeEveningProfile";

            Exposure exp = _eveningProfile.Add<Exposure>(false);
            exp.compensation.Override(eveningExposureCompensation);

            Fog fog = _eveningProfile.Add<Fog>(false);
            fog.tint.Override(eveningFogTint);
            fog.meanFreePath.Override(eveningFogMeanFreePath);
            fog.anisotropy.Override(eveningFogAnisotropy);

            PhysicallyBasedSky sky = _eveningProfile.Add<PhysicallyBasedSky>(false);
            sky.horizonTint.Override(eveningHorizonTint);
            sky.zenithTint.Override(eveningZenithTint);

            ColorAdjustments grade = _eveningProfile.Add<ColorAdjustments>(false);
            grade.postExposure.Override(eveningPostExposure);
            grade.colorFilter.Override(eveningColorFilter);
            grade.saturation.Override(8f);
            grade.contrast.Override(4f);

            _eveningVolume.sharedProfile = _eveningProfile;
        }

        private void BuildRuntimeNightVolume()
        {
            if (_nightVolume != null) return;

            GameObject volObj = new GameObject("Runtime_NightAtmosphereVolume");
            volObj.transform.SetParent(transform, false);

            _nightVolume = volObj.AddComponent<Volume>();
            _nightVolume.isGlobal = true;
            _nightVolume.priority = 15f;
            _nightVolume.weight = 0f;

            _nightProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _nightProfile.name = "LastSignal_RuntimeNightProfile";

            Exposure exp = _nightProfile.Add<Exposure>(false);
            exp.compensation.Override(nightExposureCompensation);

            Fog fog = _nightProfile.Add<Fog>(false);
            fog.tint.Override(nightFogTint);
            fog.meanFreePath.Override(nightFogMeanFreePath);

            PhysicallyBasedSky sky = _nightProfile.Add<PhysicallyBasedSky>(false);
            sky.exposure.Override(nightSkyExposure);
            sky.airTint.Override(nightAirTint);
            sky.horizonTint.Override(nightHorizonTint);
            sky.zenithTint.Override(nightZenithTint);

            ColorAdjustments grade = _nightProfile.Add<ColorAdjustments>(false);
            grade.postExposure.Override(nightPostExposure);
            grade.colorFilter.Override(new Color(0.78f, 0.87f, 1.0f, 1f));
            grade.saturation.Override(-8f);
            grade.contrast.Override(5f);

            _nightVolume.sharedProfile = _nightProfile;
        }

        private void ApplyCurrentLighting()
        {
            float e = SmoothStep01(_eveningBlend);
            float n = SmoothStep01(_nightBlend);

            if (_eveningVolume != null)
            {
                _eveningVolume.weight = e * (1f - n);
            }
            if (_nightVolume != null)
            {
                _nightVolume.weight = n;
            }

            if (sunLight == null || !_hasBaseline) return;

            Quaternion eveningRot = Quaternion.Euler(eveningSunEuler);
            Quaternion nightRot = Quaternion.Euler(nightSunEuler);

            Quaternion rot = Quaternion.Slerp(_daySunRot, eveningRot, e);
            float intensity = Mathf.Lerp(_daySunIntensity, eveningSunIntensityLux, e);
            float temp = Mathf.Lerp(_daySunTemp, eveningSunTemperatureK, e);
            Color col = Color.Lerp(_daySunColor, eveningSunColorTint, e);

            if (n > 0.0001f)
            {
                rot = Quaternion.Slerp(rot, nightRot, n);
                float startLux = Mathf.Max(1f, intensity);
                float endLux = Mathf.Max(1f, nightSunIntensityLux);
                intensity = Mathf.Pow(10f, Mathf.Lerp(Mathf.Log10(startLux), Mathf.Log10(endLux), n));
                temp = Mathf.Lerp(temp, nightSunTemperatureK, n);
                col = Color.Lerp(col, nightSunColorTint, n);
            }

            sunLight.transform.rotation = rot;
            sunLight.useColorTemperature = _dayUseTemp || e > 0.01f || n > 0.01f;
            sunLight.colorTemperature = temp;
            sunLight.color = col;
            sunLight.intensity = intensity;
            sunLight.shadows = _daySunShadows;
        }

        private static float SmoothStep01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
