using System.Collections;
using System.IO;
using UnityEngine;

namespace DemoARPG
{
    /// <summary>
    /// Scripted playtest: run the player with `-autopilot &lt;outputDir&gt;` to drive the character
    /// through a fixed input sequence at a fixed frame rate and save every frame as a PNG.
    /// </summary>
    public class DemoAutopilot : MonoBehaviour
    {
        const int Fps = 30;
        string outDir;
        PlayerController player;
        PlayerController.InputFrame frame;
        int frameIndex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-autopilot");
            if (i < 0 || i + 1 >= args.Length) return;
            Application.runInBackground = true;
            var go = new GameObject("DemoAutopilot");
            go.AddComponent<DemoAutopilot>().outDir = args[i + 1];
            if (IsoCamera.Instance != null)
            {
                IsoCamera.Instance.distance = FloatArg(args, "-zoom", IsoCamera.Instance.distance);
                IsoCamera.Instance.minDistance = Mathf.Min(IsoCamera.Instance.minDistance, IsoCamera.Instance.distance);
                IsoCamera.Instance.pitch = FloatArg(args, "-pitch", IsoCamera.Instance.pitch);
                IsoCamera.Instance.yaw = FloatArg(args, "-yaw", IsoCamera.Instance.yaw);
            }
        }

        static float FloatArg(string[] args, string name, float fallback)
        {
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length
                ? float.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture)
                : fallback;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(outDir);
            Time.captureFramerate = Fps;
            player = FindAnyObjectByType<PlayerController>();
            player.InputOverride = ReadFrame;
            frame.aimPoint = player.transform.position;
            StartCoroutine(Capture());
            yield return Script();
            yield return Wait(0.5f);
            Application.Quit();
        }

        PlayerController.InputFrame ReadFrame()
        {
            var f = frame;
            frame.dodgeDown = false;
            return f;
        }

        IEnumerator Capture()
        {
            var wait = new WaitForEndOfFrame();
            while (true)
            {
                yield return wait;
                ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "f" + frameIndex.ToString("0000") + ".png"));
                frameIndex++;
            }
        }

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        void Aim(float x, float z) { frame.aimPoint = new Vector3(x, 0f, z); }
        void Move(float x, float z) { frame.moveDir = new Vector3(x, 0f, z).normalized; }
        void Stop() { frame.moveDir = Vector3.zero; }
        void Hold(int slot, bool on) { if (on) frame.skills |= 1 << slot; else frame.skills &= ~(1 << slot); }

        IEnumerator Script()
        {
            yield return Wait(0.5f);

            // Run, reverse, strafe and back off while the body keeps facing the cursor.
            Aim(0f, 8f);
            Move(1f, 0f); yield return Wait(0.9f);
            Move(-1f, 0f); yield return Wait(1.4f);
            Move(0f, -1f); yield return Wait(0.6f);
            Stop(); yield return Wait(0.6f);

            // Sweep the cursor around while standing and while running.
            Aim(8f, -2f); yield return Wait(0.5f);
            Aim(-8f, -2f); yield return Wait(0.5f);
            Move(1f, 1f); Aim(0f, 6f); yield return Wait(1.0f);

            // Run up to the enemies and hold attack.
            Move(0f, 1f); yield return Wait(0.6f);
            Stop(); Hold(0, true); yield return Wait(3.0f);
            Hold(0, false); yield return Wait(0.4f);

            // Heavy strike, then cancel its recovery into movement.
            Aim(-2.2f, 7.2f); Hold(1, true); yield return Wait(0.1f); Hold(1, false);
            yield return Wait(0.5f);
            Move(1f, -1f); yield return Wait(0.8f); Stop(); yield return Wait(0.4f);

            // Roll towards the cursor, spin, then roll along the held keys.
            Aim(1f, 7f); frame.dodgeDown = true; yield return Wait(0.7f);
            Hold(2, true); yield return Wait(0.1f); Hold(2, false); yield return Wait(1.0f);
            Move(1f, 0f); yield return Wait(0.4f);
            frame.dodgeDown = true; yield return Wait(0.9f);

            // Skills that reuse base actions: a one-handed cast at the cursor, a two-handed nova, a flaming chop.
            Stop(); Aim(-1f, 7f);
            Hold(3, true); yield return Wait(0.1f); Hold(3, false); yield return Wait(1.3f);
            Hold(4, true); yield return Wait(0.1f); Hold(4, false); yield return Wait(1.5f);
            Hold(5, true); yield return Wait(0.1f); Hold(5, false); yield return Wait(1.5f);
            Move(1f, 0f);

            // Attack while the keys are held.
            Hold(0, true); yield return Wait(1.0f); Hold(0, false);
            Stop(); yield return Wait(0.8f);
        }
    }
}
