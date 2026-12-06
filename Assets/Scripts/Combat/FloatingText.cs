using UnityEngine;

namespace DemoARPG
{
    /// <summary>World-space damage number that rises and fades.</summary>
    public class FloatingText : MonoBehaviour
    {
        const float Life = 0.8f;
        TextMesh text;
        float age;
        Vector3 drift;

        public static void Spawn(Vector3 position, string content)
        {
            var go = new GameObject("FloatingText");
            go.transform.position = position + new Vector3(Random.Range(-0.3f, 0.3f), 0f, 0f);
            var tm = go.AddComponent<TextMesh>();
            tm.text = content;
            tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
            tm.fontSize = 64;
            tm.characterSize = 0.09f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = new Color(1f, 0.9f, 0.4f);
            var ft = go.AddComponent<FloatingText>();
            ft.text = tm;
            ft.drift = new Vector3(Random.Range(-0.5f, 0.5f), 2.2f, 0f);
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            transform.position += drift * Time.deltaTime;
            drift.y = Mathf.Max(0.3f, drift.y - 4f * Time.deltaTime);
            if (Camera.main != null) transform.rotation = Camera.main.transform.rotation;
            var c = text.color;
            c.a = Mathf.Clamp01((Life - age) / 0.3f);
            text.color = c;
            if (age >= Life) Destroy(gameObject);
        }
    }
}
