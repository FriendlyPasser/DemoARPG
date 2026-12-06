using UnityEngine;

namespace DemoARPG
{
    /// <summary>An enchantment shown on the weapon while a skill plays; it fades out instead of popping off.</summary>
    public class WeaponEffect : MonoBehaviour
    {
        public float fadeTime = 0.45f;
        Light[] lights;
        float[] intensities;
        float fadeLeft = -1f;

        void Awake()
        {
            lights = GetComponentsInChildren<Light>();
            intensities = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++) intensities[i] = lights[i].intensity;
        }

        public void Stop()
        {
            if (fadeLeft >= 0f) return;
            fadeLeft = fadeTime;
            foreach (var ps in GetComponentsInChildren<ParticleSystem>()) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            foreach (var r in GetComponentsInChildren<MeshRenderer>()) r.enabled = false;
        }

        void Update()
        {
            if (fadeLeft < 0f) return;
            fadeLeft -= Time.deltaTime;
            float k = Mathf.Clamp01(fadeLeft / fadeTime);
            for (int i = 0; i < lights.Length; i++) lights[i].intensity = intensities[i] * k;
            if (fadeLeft <= 0f) Destroy(gameObject);
        }
    }
}
