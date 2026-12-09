using UnityEngine;

namespace LastSignal.World
{
    [RequireComponent(typeof(WindZone))]
    public class IslandWindController : MonoBehaviour
    {
        public enum WindPreset
        {
            CalmBreeze,
            NaturalIslandBreeze,
            StrongCoastalWind,
            NightStorm
        }

        [Header("Wind Mood Preset")]
        public WindPreset preset = WindPreset.NaturalIslandBreeze;

        [Header("Natural Slow Tree & Canopy Sway")]
        [Range(0.1f, 1.2f)] public float baseWindStrength = 0.58f;
        [Range(0f, 0.6f)] public float gustAmplitude = 0.28f;
        [Range(0.02f, 0.3f)] public float gustWaveSpeed = 0.08f;
        [Range(0f, 1.2f)] public float crownSwayMeters = 0.36f;
        [Range(0f, 0.6f)] public float persistentLeanMeters = 0.14f;

        [Header("Branch & Individual Leaf Flutter")]
        [Range(0f, 0.4f)] public float branchSwayMeters = 0.12f;
        [Range(0f, 0.2f)] public float leafFlutterMeters = 0.062f;
        [Range(0.25f, 2.5f)] public float animationSpeed = 0.90f;

        [Header("Wind Compass Direction Drift")]
        public float baseWindYawDeg = 35f;
        [Range(0f, 45f)] public float directionDriftDegrees = 22f;
        [Range(0.01f, 0.15f)] public float directionDriftSpeed = 0.035f;

        [Header("Grass & Foliage Sync")]
        public bool syncTerrainGrass = true;

        [Header("Subtle Ambient Breeze Through Leaves")]
        public bool enableAmbientBreezeAudio = true;
        [Range(0f, 0.3f)] public float ambientBreezeVolume = 0.065f;

        private WindZone _windZone;
        private AudioSource _breezeAudio;
        private AudioClip _breezeClip;

        private float _crownPhase;
        private float _branchPhase;
        private float _leafPhase;

        private Vector4 _prevDirStrength;
        private Vector4 _prevWindParams;
        private Vector4 _prevLeafParams;
        private bool _hasHistory;

        // LastSignal_IslandTreeWind.hlsl exact GPU uniform IDs
        private static readonly int IdDirStrength = Shader.PropertyToID("_LastSignal_WindDirStrength");
        private static readonly int IdWindParams = Shader.PropertyToID("_LastSignal_WindParams");
        private static readonly int IdLeafParams = Shader.PropertyToID("_LastSignal_LeafWindParams");
        private static readonly int IdDirStrengthHist = Shader.PropertyToID("_LastSignal_WindDirStrengthHistory");
        private static readonly int IdWindParamsHist = Shader.PropertyToID("_LastSignal_WindParamsHistory");
        private static readonly int IdLeafParamsHist = Shader.PropertyToID("_LastSignal_LeafWindParamsHistory");

        // TerrainGrass.shadergraph / Wind.shadersubgraph uniform IDs
        private static readonly int PropGrassWindSpeed = Shader.PropertyToID("_Wind_Speed");
        private static readonly int PropGrassWindIntensity = Shader.PropertyToID("_Wind_Intensity");
        private static readonly int PropGrassWindRipples = Shader.PropertyToID("_Wind_Ripples");
        private static readonly int PropGrassWindBlast = Shader.PropertyToID("_Wind_Blast");
        private static readonly int PropGrassWindYaw = Shader.PropertyToID("_Wind_Yaw");

        private void Awake()
        {
            _windZone = GetComponent<WindZone>();
            if (_windZone != null) _windZone.mode = WindZoneMode.Directional;
        }

        private void Start()
        {
            if (enableAmbientBreezeAudio) SetupAmbientBreezeAudio();
            UpdateWindStep(0.016f, Time.time);
        }

        private void OnDisable()
        {
            if (_breezeAudio != null && _breezeAudio.isPlaying) _breezeAudio.Stop();
        }

        private void OnDestroy()
        {
            if (_breezeClip != null) Destroy(_breezeClip);
        }

        public void ApplyPresetValues(WindPreset targetPreset)
        {
            preset = targetPreset;
            switch (targetPreset)
            {
                case WindPreset.CalmBreeze:
                    baseWindStrength = 0.38f;
                    gustAmplitude = 0.16f;
                    gustWaveSpeed = 0.06f;
                    crownSwayMeters = 0.22f;
                    persistentLeanMeters = 0.08f;
                    branchSwayMeters = 0.075f;
                    leafFlutterMeters = 0.042f;
                    animationSpeed = 0.72f;
                    break;

                case WindPreset.StrongCoastalWind:
                    baseWindStrength = 0.80f;
                    gustAmplitude = 0.35f;
                    gustWaveSpeed = 0.11f;
                    crownSwayMeters = 0.56f;
                    persistentLeanMeters = 0.24f;
                    branchSwayMeters = 0.18f;
                    leafFlutterMeters = 0.090f;
                    animationSpeed = 1.20f;
                    break;

                case WindPreset.NightStorm:
                    baseWindStrength = 1.05f;
                    gustAmplitude = 0.45f;
                    gustWaveSpeed = 0.16f;
                    crownSwayMeters = 0.85f;
                    persistentLeanMeters = 0.36f;
                    branchSwayMeters = 0.28f;
                    leafFlutterMeters = 0.130f;
                    animationSpeed = 1.60f;
                    break;

                default:
                    baseWindStrength = 0.58f;
                    gustAmplitude = 0.28f;
                    gustWaveSpeed = 0.08f;
                    crownSwayMeters = 0.36f;
                    persistentLeanMeters = 0.14f;
                    branchSwayMeters = 0.12f;
                    leafFlutterMeters = 0.062f;
                    animationSpeed = 0.90f;
                    break;
            }
        }

        private void Update()
        {
            UpdateWindStep(Time.deltaTime, Time.time);
        }

        private void UpdateWindStep(float dt, float t)
        {
            if (_windZone == null) _windZone = GetComponent<WindZone>();

            float n1 = Mathf.PerlinNoise(t * gustWaveSpeed + 13.7f, 4.2f);
            float n2 = Mathf.PerlinNoise(t * gustWaveSpeed * 2.05f + 51.3f, 19.8f);
            float gust01 = Mathf.Clamp01(n1 * 0.72f + n2 * 0.28f);

            float currentStrength = Mathf.Clamp(baseWindStrength + (gust01 - 0.35f) * gustAmplitude, 0.12f, 1.4f);

            float driftNoise = Mathf.PerlinNoise(t * directionDriftSpeed + 7.1f, 33.5f) * 2f - 1f;
            float currentYaw = baseWindYawDeg + driftNoise * directionDriftDegrees;
            Quaternion windRot = Quaternion.Euler(0f, currentYaw, 0f);
            Vector3 windDir = windRot * Vector3.forward;

            transform.rotation = windRot;

            if (_windZone != null)
            {
                _windZone.mode = WindZoneMode.Directional;
                _windZone.windMain = currentStrength * 0.85f;
                _windZone.windTurbulence = currentStrength * 0.65f;
                _windZone.windPulseMagnitude = 0.65f;
                _windZone.windPulseFrequency = 0.34f;
            }

            float pace = animationSpeed * (0.78f + gust01 * 0.44f);
            _crownPhase  += dt * 0.88f * pace;
            _branchPhase += dt * 1.65f * pace;
            _leafPhase   += dt * 3.35f * pace;

            Vector4 dirStrength = new Vector4(windDir.x, 0f, windDir.z, currentStrength);
            Vector4 windParams  = new Vector4(_crownPhase, crownSwayMeters, _branchPhase, branchSwayMeters);
            Vector4 leafParams  = new Vector4(_leafPhase, leafFlutterMeters, 1.0f, persistentLeanMeters);

            if (!_hasHistory)
            {
                _prevDirStrength = dirStrength;
                _prevWindParams = windParams;
                _prevLeafParams = leafParams;
                _hasHistory = true;
            }

            Shader.SetGlobalVector(IdDirStrengthHist, _prevDirStrength);
            Shader.SetGlobalVector(IdWindParamsHist, _prevWindParams);
            Shader.SetGlobalVector(IdLeafParamsHist, _prevLeafParams);

            Shader.SetGlobalVector(IdDirStrength, dirStrength);
            Shader.SetGlobalVector(IdWindParams, windParams);
            Shader.SetGlobalVector(IdLeafParams, leafParams);

            _prevDirStrength = dirStrength;
            _prevWindParams = windParams;
            _prevLeafParams = leafParams;

            if (syncTerrainGrass)
            {
                Shader.SetGlobalFloat(PropGrassWindSpeed, 0.70f + currentStrength * 0.75f);
                Shader.SetGlobalFloat(PropGrassWindIntensity, 0.42f + currentStrength * 0.65f);
                Shader.SetGlobalFloat(PropGrassWindRipples, 0.45f + currentStrength * 0.55f);
                Shader.SetGlobalFloat(PropGrassWindBlast, gust01 * 0.50f);
                Shader.SetGlobalFloat(PropGrassWindYaw, currentYaw * Mathf.Deg2Rad);
            }

            if (enableAmbientBreezeAudio && _breezeAudio != null)
            {
                float targetVol = ambientBreezeVolume * (0.65f + gust01 * 0.75f);
                _breezeAudio.volume = Mathf.Lerp(_breezeAudio.volume, targetVol, dt * 1.5f);
                _breezeAudio.pitch = Mathf.Lerp(0.88f, 1.12f, gust01);
            }
        }

        private void SetupAmbientBreezeAudio()
        {
            _breezeAudio = GetComponent<AudioSource>();
            if (_breezeAudio == null) _breezeAudio = gameObject.AddComponent<AudioSource>();

            _breezeAudio.spatialBlend = 0f;
            _breezeAudio.loop = true;
            _breezeAudio.playOnAwake = false;
            _breezeAudio.volume = ambientBreezeVolume * 0.7f;

            if (_breezeClip == null) _breezeClip = BuildSeamlessLeafBreezeClip();
            _breezeAudio.clip = _breezeClip;
            if (!_breezeAudio.isPlaying) _breezeAudio.Play();
        }

        private static AudioClip BuildSeamlessLeafBreezeClip()
        {
            const int sr = 22050;
            const float secs = 6f;
            int len = (int)(sr * secs);
            float[] data = new float[len];
            var rng = new System.Random(707);

            float lp1 = 0f, lp2 = 0f, hp = 0f, prev = 0f;
            for (int i = 0; i < len; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 = lp1 * 0.90f + white * 0.10f;
                lp2 = lp2 * 0.84f + lp1 * 0.16f;
                hp = 0.985f * (hp + lp2 - prev);
                prev = lp2;

                float phase = (i / (float)len) * Mathf.PI * 2f;
                float mod = 0.80f + 0.20f * Mathf.Sin(phase);
                data[i] = Mathf.Clamp(hp * 2.2f * mod, -0.6f, 0.6f);
            }

            int fadeSamples = sr / 4;
            for (int i = 0; i < fadeSamples; i++)
            {
                float u = i / (float)fadeSamples;
                data[i] = Mathf.Lerp(data[len - fadeSamples + i], data[i], u);
            }

            AudioClip clip = AudioClip.Create("IslandLeafBreeze_Loop", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
