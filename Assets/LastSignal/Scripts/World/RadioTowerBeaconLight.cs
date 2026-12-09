using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LastSignal.World
{
    public class RadioTowerBeaconLight : MonoBehaviour
    {
        [Header("HDRP Red Aviation Beacon")]
        public Light beaconLight;
        public Renderer beaconBulbRenderer;

        public float peakCandela = 28000f;
        public float minCandela = 1800f;
        public float cycleSeconds = 2.2f;

        private Material _bulbMatInstance;
        private static readonly int EmissiveColorId = Shader.PropertyToID("_EmissiveColor");

        private void Awake()
        {
            if (beaconLight == null) beaconLight = GetComponent<Light>();
            if (beaconLight != null)
            {
                if (beaconLight.GetComponent<HDAdditionalLightData>() == null)
                {
                    beaconLight.gameObject.AddComponent<HDAdditionalLightData>();
                }
                beaconLight.lightUnit = LightUnit.Candela;
            }

            if (beaconBulbRenderer != null)
            {
                _bulbMatInstance = beaconBulbRenderer.material;
            }
        }

        private void OnDestroy()
        {
            if (_bulbMatInstance != null) Destroy(_bulbMatInstance);
        }

        private void Update()
        {
            float period = Mathf.Max(0.4f, cycleSeconds);
            float phase = (Time.time % period) / period;

            float pulse;
            if (phase < 0.14f)
            {
                pulse = Mathf.SmoothStep(0f, 1f, phase / 0.14f);
            }
            else if (phase < 0.34f)
            {
                pulse = 1f;
            }
            else if (phase < 0.62f)
            {
                pulse = Mathf.SmoothStep(1f, 0f, (phase - 0.34f) / 0.28f);
            }
            else
            {
                pulse = 0f;
            }

            if (beaconLight != null)
            {
                beaconLight.intensity = Mathf.Lerp(minCandela, peakCandela, pulse);
            }

            if (_bulbMatInstance != null && _bulbMatInstance.HasProperty(EmissiveColorId))
            {
                float emis = Mathf.Lerp(12f, 240f, pulse);
                _bulbMatInstance.SetColor(EmissiveColorId, new Color(1.0f, 0.08f, 0.04f, 1f) * emis);
            }
        }
    }
}

