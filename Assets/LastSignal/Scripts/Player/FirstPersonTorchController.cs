using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LastSignal.Player
{
    public class FirstPersonTorchController : MonoBehaviour
    {
        [Header("References (Auto-Detected if Empty)")]
        public Camera playerCamera;

        [Header("State")]
        public bool hasTorch = false;
        public bool hasLighter = false;
        public bool isTorchOn = false;

        [Header("High-Power HDRP Flashlight Beam (Light Only - No Held Model)")]
        public float beamIntensityCandela = 185000f;
        public float beamThrowRange = 72f;
        public float outerSpotAngle = 60f;
        public float innerSpotAngle = 28f;
        public Color beamColor = new Color(1.0f, 0.96f, 0.88f, 1f);
        public bool castSoftShadows = true;

        [Header("Wide Peripheral Spill & Close Bounce")]
        public float wideSpillCandela = 36000f;
        public float wideSpillRange = 30f;
        public float wideSpillAngle = 94f;
        public float closeFillCandela = 2200f;
        public float closeFillRange = 11f;

        public Vector3 beamLocalOffset = new Vector3(0.08f, -0.06f, 0.16f);
        public float beamFollowSpeed = 22f;

        public bool HasTorch => hasTorch;
        public bool HasLighter => hasLighter;
        public bool IsTorchOn => hasTorch && isTorchOn;

        private Transform _rigRoot;
        private Light _spotLight;
        private Light _wideSpotLight;
        private Light _spillLight;
        private AudioSource _audio;
        private AudioClip _clickOnClip;
        private AudioClip _clickOffClip;

        private void Awake()
        {
            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>();
                if (playerCamera == null) playerCamera = Camera.main;
            }

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0f;
                _audio.playOnAwake = false;
            }

            _clickOnClip = BuildSwitchClickClip(highPitch: true);
            _clickOffClip = BuildSwitchClickClip(highPitch: false);

            EnsureLightRig();
            ApplyTorchState();
        }

        private void OnDestroy()
        {
            if (_rigRoot != null)
            {
                Destroy(_rigRoot.gameObject);
            }
        }

        private void Update()
        {
            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>() ?? Camera.main;
            }

            if (hasTorch && Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame)
            {
                ToggleTorch();
            }
        }

        private void LateUpdate()
        {
            if (_rigRoot == null || playerCamera == null) return;

            Vector3 targetPos = playerCamera.transform.TransformPoint(beamLocalOffset);
            Quaternion targetRot = playerCamera.transform.rotation;

            _rigRoot.position = targetPos;
            float t = 1f - Mathf.Exp(-Mathf.Max(1f, beamFollowSpeed) * Time.deltaTime);
            _rigRoot.rotation = Quaternion.Slerp(_rigRoot.rotation, targetRot, t);
        }

        public void CollectTorch()
        {
            hasTorch = true;
            EnsureLightRig();
            ApplyTorchState();
        }

        public void CollectLighter()
        {
            hasLighter = true;
        }

        public void ToggleTorch()
        {
            if (!hasTorch) return;
            SetTorchOn(!isTorchOn, playSound: true);
        }

        public void SetTorchOn(bool on, bool playSound = true)
        {
            if (!hasTorch) on = false;
            isTorchOn = on;

            EnsureLightRig();
            if (isTorchOn && _rigRoot != null && playerCamera != null)
            {
                _rigRoot.position = playerCamera.transform.TransformPoint(beamLocalOffset);
                _rigRoot.rotation = playerCamera.transform.rotation;
            }

            ApplyTorchState();

            if (playSound && _audio != null)
            {
                AudioClip clip = isTorchOn ? _clickOnClip : _clickOffClip;
                if (clip != null) _audio.PlayOneShot(clip, 0.72f);
            }
        }

        private void EnsureLightRig()
        {
            if (_rigRoot != null) return;

            GameObject rigObj = new GameObject("FP_TorchLightRig");
            _rigRoot = rigObj.transform;
            if (playerCamera != null)
            {
                _rigRoot.position = playerCamera.transform.TransformPoint(beamLocalOffset);
                _rigRoot.rotation = playerCamera.transform.rotation;
            }

            GameObject spotObj = new GameObject("FP_TorchSpotLight");
            spotObj.transform.SetParent(_rigRoot, false);
            spotObj.transform.localPosition = Vector3.zero;
            spotObj.transform.localRotation = Quaternion.identity;

            _spotLight = spotObj.AddComponent<Light>();
            _spotLight.type = LightType.Spot;
            _spotLight.color = beamColor;
            _spotLight.range = beamThrowRange;
            _spotLight.spotAngle = outerSpotAngle;
            _spotLight.innerSpotAngle = innerSpotAngle;
            _spotLight.shadows = castSoftShadows ? LightShadows.Soft : LightShadows.None;
            _spotLight.shadowNearPlane = 0.25f;
            spotObj.AddComponent<HDAdditionalLightData>();
            _spotLight.lightUnit = LightUnit.Candela;
            _spotLight.intensity = beamIntensityCandela;

            GameObject wideObj = new GameObject("FP_TorchWideSpillSpot");
            wideObj.transform.SetParent(_rigRoot, false);
            wideObj.transform.localPosition = Vector3.zero;
            wideObj.transform.localRotation = Quaternion.identity;

            _wideSpotLight = wideObj.AddComponent<Light>();
            _wideSpotLight.type = LightType.Spot;
            _wideSpotLight.color = beamColor;
            _wideSpotLight.range = wideSpillRange;
            _wideSpotLight.spotAngle = wideSpillAngle;
            _wideSpotLight.innerSpotAngle = 42f;
            _wideSpotLight.shadows = LightShadows.None;
            wideObj.AddComponent<HDAdditionalLightData>();
            _wideSpotLight.lightUnit = LightUnit.Candela;
            _wideSpotLight.intensity = wideSpillCandela;

            GameObject spillObj = new GameObject("FP_TorchCloseFill");
            spillObj.transform.SetParent(_rigRoot, false);
            spillObj.transform.localPosition = new Vector3(0f, -0.04f, 0.35f);

            _spillLight = spillObj.AddComponent<Light>();
            _spillLight.type = LightType.Point;
            _spillLight.color = beamColor;
            _spillLight.range = closeFillRange;
            _spillLight.shadows = LightShadows.None;
            spillObj.AddComponent<HDAdditionalLightData>();
            _spillLight.lightUnit = LightUnit.Candela;
            _spillLight.intensity = closeFillCandela;
        }

        private void ApplyTorchState()
        {
            bool active = hasTorch && isTorchOn;
            if (_spotLight != null) _spotLight.enabled = active;
            if (_wideSpotLight != null) _wideSpotLight.enabled = active;
            if (_spillLight != null) _spillLight.enabled = active;
        }

        private static AudioClip BuildSwitchClickClip(bool highPitch)
        {
            const int sampleRate = 22050;
            const float duration = 0.055f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[samples];

            float f1 = highPitch ? 1950f : 1420f;
            float f2 = highPitch ? 3200f : 2350f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float env = Mathf.Exp(-t * 95f);
                float snap = Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.55f
                           + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.35f;
                float noise = (Mathf.PerlinNoise(t * 900f, highPitch ? 2.1f : 6.7f) - 0.5f) * 0.6f * Mathf.Exp(-t * 140f);
                data[i] = Mathf.Clamp((snap * env + noise) * 0.7f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(highPitch ? "TorchClickOn" : "TorchClickOff", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
