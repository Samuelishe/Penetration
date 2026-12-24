using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Penetration.Vehicle
{
    internal sealed class R1PlayerSmoke : MonoBehaviour
    {
        private static readonly TrackCommand Forward = new(1f, 1f);
        private readonly List<string> results = new();
        private readonly List<float> frameTimes = new();
        private ProvingGroundDriver driver;
        private ProvingGroundEnvironment environment;
        private Transform marks;
        private string directory;
        private int failed;
        private bool recordFrames;
        private TrackedVehicle Vehicle => driver.Vehicle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartOnDemand()
        {
            var arguments = Environment.GetCommandLineArgs();
            var flag = Array.IndexOf(arguments, "-penetration-vehicle-smoke");
            if (flag < 0 || flag + 1 >= arguments.Length) return;
            var smoke = new GameObject("R1 Player smoke").AddComponent<R1PlayerSmoke>();
            smoke.directory = Path.GetFullPath(arguments[flag + 1]);
            smoke.StartCoroutine(smoke.Run());
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(directory);
            driver = FindAnyObjectByType<ProvingGroundDriver>();
            environment = FindAnyObjectByType<ProvingGroundEnvironment>();
            var markers = GameObject.Find("Course Marks");
            if (driver == null || environment == null || markers == null)
            {
                File.WriteAllText(Path.Combine(directory, "measurements.txt"), "FAIL: no ProvingGround bindings");
                Application.Quit(3);
                yield break;
            }
            marks = markers.transform;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 45;
            resultFile = Path.Combine(directory, "measurements.txt");
            Log($"Penetration! {Application.version} | {Application.unityVersion} | {Screen.width}x{Screen.height} | {SystemInfo.graphicsDeviceName}");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return NativeControls();
            driver.enabled = false;
            frameTimes.Clear();
            recordFrames = true;
            yield return Traverse("Flat", "02-yard", 2.8f, 0f, 5f);
            yield return Traverse("Ramp", "03-ramp", 4.2f, 24f, 7f);
            yield return Traverse("Bank", "04-bank", 2.2f, -31f, 4f);
            yield return Traverse("Trench", "05-trench", 3.3f, -23f, 4f);
            yield return Traverse("Hill run", "06-meadow", 5.7f, -32f, 9f);
            yield return Strike("Fence run", "RailFence", "07-fence", true);
            yield return Strike("Shed run", "FieldShed", "08-shed", true);
            yield return Strike("Birch run", "YoungBirch", "09-fallen-birch", true);
            yield return Strike("Oak run", "OldOak", "10-old-oak", false);
            recordFrames = false;
            frameTimes.Sort();
            if (frameTimes.Count > 10)
            {
                var p50 = frameTimes[frameTimes.Count / 2];
                var p95 = frameTimes[Mathf.Min(frameTimes.Count - 1, Mathf.FloorToInt(frameTimes.Count * .95f))];
                var total = 0f;
                foreach (var item in frameTimes) total += item;
                Log(FormattableString.Invariant($"COUNTRYSIDE FRAME TIMES n={frameTimes.Count}, observed={1000f * frameTimes.Count / total:F1} FPS (cap {Application.targetFrameRate}), median={p50:F2} ms, p95={p95:F2} ms"));
            }
            Log($"RESULT {(failed == 0 ? "PASS" : "FAIL")} ({failed} failed checks)");
            File.WriteAllLines(resultFile, results);
            Application.Quit(failed == 0 ? 0 : 3);
        }

        private string resultFile;

        private void Update()
        {
            if (recordFrames)
                frameTimes.Add(Time.unscaledDeltaTime * 1000f);
        }

        private IEnumerator NativeControls()
        {
            var done = Path.Combine(directory, "native-done");
            File.WriteAllText(Path.Combine(directory, "native-ready"), "Ready for native input");
            var start = Vehicle.Body.position;
            var baseYaw = driver.Orbit.Yaw;
            var baseZoom = driver.Orbit.RequestedDistance;
            var deadline = Time.realtimeSinceStartup + 20f;
            var distance = 0f;
            var turn = 0f;
            var yaw = 0f;
            var zoom = 0f;
            var diagnostic = false;
            var f3Seen = false;
            var resetSeen = false;
            var lostFocus = false;
            var restored = false;
            var lossCommand = 0f;
            var initialFocusLossCount = driver.FocusLossCount;
            while (!File.Exists(done) && Time.realtimeSinceStartup < deadline)
            {
                distance = Mathf.Max(distance, Vector3.Distance(start, Vehicle.Body.position));
                turn = Mathf.Max(turn, Mathf.Abs(Mathf.DeltaAngle(0f, Vehicle.Body.rotation.eulerAngles.y)));
                yaw = Mathf.Max(yaw, Mathf.Abs(Mathf.DeltaAngle(baseYaw, driver.Orbit.Yaw)));
                zoom = Mathf.Max(zoom, Mathf.Abs(baseZoom - driver.Orbit.RequestedDistance));
                diagnostic |= driver.DiagnosticsEnabled;
                if (Keyboard.current != null)
                {
                    f3Seen |= Keyboard.current.f3Key.isPressed;
                    resetSeen |= Keyboard.current.rKey.isPressed;
                }
                if (!driver.WindowFocused)
                {
                    lossCommand = Mathf.Max(lossCommand, Mathf.Abs(Vehicle.LeftTrack.Command));
                }
                lostFocus |= driver.FocusLossCount > initialFocusLossCount;
                restored |= lostFocus && driver.HasControl;
                yield return null;
            }
            var resetDistance = Vector3.Distance(start, Vehicle.Body.position);
            Check(File.Exists(done) && distance >= 2f && turn >= 4f && yaw >= 2f && zoom >= .5f
                && diagnostic && driver.ResetCount > 0 && resetDistance < .3f && lostFocus && restored,
                FormattableString.Invariant($"NATIVE distance={distance:F2} m, steering={turn:F1}°, orbit={yaw:F1}°, zoom change={zoom:F2} m, raw F3/R={f3Seen}/{resetSeen}, overlay={diagnostic}, focus loss/recovery={lostFocus}/{restored}, peak command after loss event={lossCommand:F2}, resets={driver.ResetCount}, reset error={resetDistance:F3} m"));
            yield return Capture("01-controls");
        }

        private IEnumerator Traverse(string marker, string image, float runSeconds, float viewYaw, float minDistance)
        {
            Position(marker, viewYaw);
            yield return new WaitForSeconds(.85f);
            var start = Vehicle.Body.position;
            Vehicle.SetCommand(Forward);
            yield return new WaitForSeconds(runSeconds);
            var position = Vehicle.Body.position;
            Check(position.z - start.z >= minDistance, FormattableString.Invariant(
                $"TRAVERSE {marker}: +{position.z - start.z:F2} m, Δy={position.y - start.y:F2} m, contacts={Vehicle.ContactCount}/{Vehicle.SupportCount}, solver={Vehicle.StepMilliseconds:F3} ms"));
            Vehicle.SetCommand(default);
            yield return Capture(image);
        }

        private IEnumerator Strike(string marker, string objectName, string image, bool shouldBreak)
        {
            environment.Restore();
            Position(marker, -26f);
            yield return new WaitForSeconds(.7f);
            var obstacle = environment.transform.Find("Farm enclosure and obstacle lane/" + objectName)
                .GetComponent<BreakableObstacle>();
            Vehicle.SetCommand(Forward);
            yield return new WaitForSeconds(3.3f);
            Vehicle.SetCommand(default);
            yield return new WaitForSeconds(.85f);
            var fragment = obstacle.GetFragment(0);
            Check(obstacle.IsBroken == shouldBreak && obstacle.IntactCollider.enabled != shouldBreak &&
                fragment.detectCollisions == shouldBreak && obstacle.LastImpactEnergy > 0f,
                FormattableString.Invariant($"IMPACT {marker}: energy={obstacle.LastImpactEnergy:F0} J, impulse={obstacle.LastImpulse:F0} N·s, broken={obstacle.IsBroken}, fragments={obstacle.FragmentCount}, dynamic collision={fragment.detectCollisions}, lean={Vector3.Angle(fragment.transform.up, Vector3.up):F1}°"));
            yield return Capture(image);
            driver.ResetToStart();
            Check(!obstacle.IsBroken && obstacle.IntactCollider.enabled && !fragment.detectCollisions,
                $"RESTORE {marker}: intact collider={obstacle.IntactCollider.enabled}, detached collision={fragment.detectCollisions}");
        }

        private void Position(string marker, float yaw)
        {
            var pose = marks.Find(marker);
            Vehicle.ResetAt(pose.position, pose.rotation);
            Physics.SyncTransforms();
            driver.Orbit.Recenter(yaw, 21f, 7.3f);
        }

        private IEnumerator Capture(string name)
        {
            recordFrames = false;
            yield return new WaitForEndOfFrame();
            var pixels = ScreenCapture.CaptureScreenshotAsTexture();
            if (pixels == null)
            {
                Check(false, $"SCREENSHOT {name}: no rendered frame");
            }
            else
            {
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), pixels.EncodeToPNG());
                Destroy(pixels);
            }
            yield return null;
            yield return null;
            recordFrames = true;
        }

        private void Check(bool passed, string message)
        {
            if (!passed) failed++;
            Log($"{(passed ? "PASS" : "FAIL")} {message}");
        }

        private void Log(string message)
        {
            results.Add(message);
            File.AppendAllText(resultFile, message + Environment.NewLine);
            Debug.Log($"R1 Player | {message}");
        }
    }
}
