using UnityEngine;
using UnityEngine.InputSystem;

namespace DemoARPG
{
    /// <summary>Fixed-angle follow camera with smoothing and impact shake.</summary>
    public class IsoCamera : MonoBehaviour
    {
        public static IsoCamera Instance { get; private set; }

        public Transform target;
        public float pitch = 52f;
        public float yaw = 0f;
        public float distance = 19f;
        public float followTime = 0.1f;
        public float minDistance = 9f;
        public float maxDistance = 30f;
        public float shakeDecay = 6f;

        Vector3 focus, focusVel;
        float shake;

        void Awake() { Instance = this; }

        void Start()
        {
            if (target != null) focus = target.position;
        }

        public void Shake(float amount) { shake = Mathf.Max(shake, amount); }

        void LateUpdate()
        {
            if (target == null) return;
            if (Mouse.current != null)
            {
                float scroll = Mathf.Clamp(Mouse.current.scroll.ReadValue().y, -1f, 1f);
                distance = Mathf.Clamp(distance - scroll * 1.5f, minDistance, maxDistance);
            }
            focus = Vector3.SmoothDamp(focus, target.position, ref focusVel, followTime);

            var rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 pos = focus + Vector3.up * 1f - rot * Vector3.forward * distance;
            if (shake > 0.001f)
            {
                float t = Time.unscaledTime * 40f;
                pos += rot * new Vector3(Mathf.PerlinNoise(t, 0f) - 0.5f, Mathf.PerlinNoise(0f, t) - 0.5f, 0f) * (shake * 2f);
                shake = Mathf.Lerp(shake, 0f, 1f - Mathf.Exp(-shakeDecay * Time.unscaledDeltaTime));
            }
            transform.SetPositionAndRotation(pos, rot);
        }
    }
}
