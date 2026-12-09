using UnityEngine;

namespace LastSignal.World
{
    [RequireComponent(typeof(Light))]
    public class CrashFireFlicker : MonoBehaviour
    {
        public float baseIntensity = 8000f;
        public float flickerAmplitude = 3200f;
        public float flickerSpeed = 6.5f;
        public float positionJitter = 0.09f;

        private Light _light;
        private Vector3 _baseLocalPos;
        private float _seed;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _baseLocalPos = transform.localPosition;
            _seed = Random.Range(0f, 100f);
            if (_light != null && _light.intensity > 0f)
            {
                baseIntensity = _light.intensity;
            }
        }

        private void Update()
        {
            if (_light == null) return;

            float t = Time.time * flickerSpeed + _seed;
            float n1 = Mathf.PerlinNoise(t, _seed * 0.37f);
            float n2 = Mathf.PerlinNoise(t * 2.4f + 17f, _seed * 0.71f);
            float combined = (n1 * 0.65f + n2 * 0.35f) * 2f - 1f;

            _light.intensity = Mathf.Max(500f, baseIntensity + combined * flickerAmplitude);

            if (positionJitter > 0.001f)
            {
                float jx = (Mathf.PerlinNoise(t * 1.3f, 3.1f) - 0.5f) * 2f * positionJitter;
                float jy = (Mathf.PerlinNoise(t * 1.7f, 9.4f) - 0.5f) * 2f * positionJitter;
                float jz = (Mathf.PerlinNoise(t * 1.1f, 15.2f) - 0.5f) * 2f * positionJitter;
                transform.localPosition = _baseLocalPos + new Vector3(jx, jy, jz);
            }
        }
    }
}

