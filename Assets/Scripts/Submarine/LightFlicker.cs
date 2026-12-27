using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>Unreliable lamp: mostly steady, with occasional stutters and short blackouts.</summary>
    [RequireComponent(typeof(Light))]
    public class LightFlicker : MonoBehaviour
    {
        public float minFactor = 0.05f;
        public float stutterChancePerSecond = 0.35f;

        Light lamp;
        float baseIntensity, stutterUntil, nextToggle;
        bool dark;

        void Awake()
        {
            lamp = GetComponent<Light>();
            baseIntensity = lamp.intensity;
        }

        void Update()
        {
            float t = Time.time;
            if (t > stutterUntil && Random.value < stutterChancePerSecond * Time.deltaTime)
                stutterUntil = t + Random.Range(0.2f, 1.4f);

            if (t < stutterUntil)
            {
                if (t >= nextToggle)
                {
                    dark = !dark;
                    nextToggle = t + Random.Range(0.03f, 0.16f);
                }
                lamp.intensity = baseIntensity * (dark ? minFactor : Random.Range(0.6f, 1f));
            }
            else
            {
                float hum = 0.93f + 0.07f * Mathf.PerlinNoise(t * 6f, 0.3f);
                lamp.intensity = baseIntensity * hum;
            }
        }
    }
}
