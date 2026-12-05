using UnityEngine;

namespace DemoARPG
{
    /// <summary>Shrinking ring shown where the player clicked to move.</summary>
    public class ClickMarker : MonoBehaviour
    {
        public float life = 0.35f;
        public float size = 1.1f;
        Renderer rend;
        float age = 10f;
        Color baseColor;

        void Awake()
        {
            rend = GetComponentInChildren<Renderer>();
            baseColor = rend.material.color;
            rend.enabled = false;
        }

        public void Show(Vector3 point)
        {
            transform.position = point + Vector3.up * 0.03f;
            age = 0f;
            rend.enabled = true;
        }

        void Update()
        {
            if (age >= life) { rend.enabled = false; return; }
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / life);
            float s = Mathf.Lerp(size, size * 0.35f, t);
            transform.localScale = new Vector3(s, 1f, s);
            var c = baseColor;
            c.a = baseColor.a * (1f - t);
            rend.material.color = c;
        }
    }
}
