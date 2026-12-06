using UnityEngine;

namespace DemoARPG
{
    [RequireComponent(typeof(Light))]
    public class TorchFlicker : MonoBehaviour
    {
        public float amount = 0.25f;
        public float speed = 7f;
        Light lamp;
        float baseIntensity, seed;

        void Awake()
        {
            lamp = GetComponent<Light>();
            baseIntensity = lamp.intensity;
            seed = Random.value * 100f;
        }

        void Update()
        {
            float n = Mathf.PerlinNoise(seed, Time.time * speed) - 0.5f;
            lamp.intensity = baseIntensity * (1f + n * 2f * amount);
        }
    }
}
