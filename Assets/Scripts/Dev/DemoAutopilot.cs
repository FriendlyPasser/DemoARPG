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
        bool pressQueued;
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
            f.hover = PlayerController.NearestEnemy(f.aimPoint, 0.9f);
            f.moveDown = pressQueued;
            pressQueued = false;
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
        void Press() { frame.moveHeld = true; pressQueued = true; }
        void Release() { frame.moveHeld = false; }

        IEnumerator Script()
        {
            yield return Wait(0.5f);

            // Run, sharp turns and stop.
            Aim(5f, 0f); Press(); yield return Wait(0.9f);
            Aim(-5f, 1f); yield return Wait(1.2f);
            Aim(-5f, -4f); yield return Wait(0.5f);
            Release(); yield return Wait(0.8f);

            // Click an enemy: walk into range and keep attacking while held.
            Aim(0f, 6f); Press(); yield return Wait(3.2f);
            Release(); yield return Wait(0.4f);

            // Heavy strike, then cancel its recovery into movement.
            Aim(-2.2f, 7.2f); frame.heavy = true; yield return Wait(0.1f); frame.heavy = false;
            yield return Wait(0.25f);
            Aim(3f, 2f); Press(); yield return Wait(0.2f); Release(); yield return Wait(1.2f);

            // Dodge through and spin.
            Aim(1f, 7f); frame.dodgeDown = true; yield return Wait(0.6f);
            frame.spin = true; yield return Wait(0.1f); frame.spin = false; yield return Wait(1.0f);

            // Attack in place (shift) at empty air, then run away with a dodge in the middle.
            Aim(8f, 3f); frame.standStill = true; Press(); yield return Wait(1.3f);
            frame.standStill = false; Release();
            Aim(8f, -6f); Press(); yield return Wait(0.5f);
            frame.dodgeDown = true; yield return Wait(1.2f);
            Release(); yield return Wait(0.6f);

            // Keyboard: run, reverse, diagonal, roll along the keys, attack while moving.
            // The cursor stays put, so the body keeps facing it while running, strafing and backing off.
            Aim(0f, 0f);
            frame.moveDir = Vector3.right; yield return Wait(0.8f);
            frame.moveDir = Vector3.left; yield return Wait(1.6f);
            frame.moveDir = Vector3.forward; yield return Wait(1.0f);
            Aim(8f, 8f); yield return Wait(0.6f);
            frame.moveDir = new Vector3(1f, 0f, 1f).normalized; yield return Wait(0.5f);
            frame.dodgeDown = true; yield return Wait(0.9f);
            Aim(0f, 6f); Press(); yield return Wait(0.6f); Release();
            frame.moveDir = Vector3.zero; yield return Wait(0.8f);
        }
    }
}
