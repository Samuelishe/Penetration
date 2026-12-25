using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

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
        private bool r2;
        private RenaultFTVisuals visuals;
        private Penetration.Combat.GunMount gunMount;
        private TrackedVehicle Vehicle => driver.Vehicle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartOnDemand()
        {
            var arguments = Environment.GetCommandLineArgs();
            var flag = Array.IndexOf(arguments, "-penetration-vehicle-smoke");
            if (flag < 0 || flag + 1 >= arguments.Length) return;
            GameModes.WhenLoaded(DuelMatch.RangeScene, () =>
            {
                var smoke = new GameObject("R1 Player smoke").AddComponent<R1PlayerSmoke>();
                smoke.directory = Path.GetFullPath(arguments[flag + 1]);
                smoke.r2 = Array.IndexOf(arguments, "-penetration-r2-smoke") >= 0;
                smoke.StartCoroutine(smoke.Run());
            });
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
            visuals = Vehicle.GetComponent<RenaultFTVisuals>();
            gunMount = driver.Combat?.Mount;
            if (r2)
                ProvingGroundGraphics.ApplyRuntime(new Vector2Int(2560, 1440), FullScreenMode.Windowed,
                    QualitySettings.names.Length - 1, 4, false, -1);
            else
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 45;
            }
            resultFile = Path.Combine(directory, "measurements.txt");
            yield return new WaitForSecondsRealtime(0.8f);
            Log($"Penetration! {Application.version} | {Application.unityVersion} | {Screen.width}x{Screen.height} | {SystemInfo.graphicsDeviceName}");
            if (r2)
                Configure1440p();
            yield return NativeControls();
            driver.enabled = false;
            frameTimes.Clear();
            recordFrames = true;
            yield return Traverse("Flat", "02-yard", 2.8f, 0f, 5f);
            yield return Traverse("Ramp", "03-ramp", 4.2f, 24f, 7f);
            yield return Traverse("Bank", "04-bank", 2.2f, -31f, 4f);
            yield return Traverse("Trench", "05-trench", r2 ? 8.2f : 3.3f, -23f, r2 ? 17f : 4f);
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
            if (r2)
            {
                yield return StepCourse("Low step 0.18 m", "11-low-step", .76f, 0f);
                yield return StepCourse("Tall step 0.38 m", "12-tall-step", 1f, -12f);
                yield return CapturePaint();
                yield return CaptureSideAndLabels();
                yield return CaptureMotion();
                yield return VerifyDisplay();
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
            var deadline = Time.realtimeSinceStartup + (r2 ? 55f : 20f);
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
            var seenCombos = 0;
            var seenPaint = 0;
            var pauseCaptured = false;
            var maxTurret = 0f;
            var maxElevation = -28f;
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
                    if (r2)
                        seenCombos |= ObserveCombinations(Keyboard.current);
                }
                if (!driver.WindowFocused)
                {
                    lossCommand = Mathf.Max(lossCommand, Mathf.Abs(Vehicle.LeftTrack.Command));
                }
                if (r2)
                {
                    maxTurret = Mathf.Max(maxTurret, Mathf.Abs((gunMount == null ? 0f : gunMount.Yaw)));
                    maxElevation = Mathf.Max(maxElevation, (gunMount == null ? 0f : gunMount.Elevation));
                    seenPaint |= 1 << visuals.PaintIndex;
                    if (!pauseCaptured && File.Exists(Path.Combine(directory, "native-pause")))
                    {
                        pauseCaptured = true;
                        yield return Capture("01b-pause-settings");
                    }
                }
                lostFocus |= driver.FocusLossCount > initialFocusLossCount;
                restored |= lostFocus && driver.HasControl;
                yield return null;
            }
            var resetDistance = Vector3.Distance(start, Vehicle.Body.position);
            Check(File.Exists(done) && distance >= 2f && turn >= 4f && yaw >= 2f && zoom >= .5f
                && diagnostic && driver.ResetCount > 0 && resetDistance < .3f && lostFocus && restored,
                FormattableString.Invariant($"NATIVE distance={distance:F2} m, steering={turn:F1}°, orbit={yaw:F1}°, zoom change={zoom:F2} m, raw F3/R={f3Seen}/{resetSeen}, overlay={diagnostic}, focus loss/recovery={lostFocus}/{restored}, peak command after loss event={lossCommand:F2}, resets={driver.ResetCount}, reset error={resetDistance:F3} m"));
            if (r2)
                Check(seenCombos == 15 && seenPaint == 7 && maxTurret > 12f && maxElevation > 1f && pauseCaptured,
                    FormattableString.Invariant($"MOUSE AND CHORDS: keys={seenCombos:X}, skins={seenPaint:X}, turret={maxTurret:F1}°, elevation={maxElevation:F1}°, pause={pauseCaptured}"));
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
            yield return new WaitForSeconds(r2 && !shouldBreak ? 4.6f : 3.3f);
            var heldSpeed = Vehicle.Body.linearVelocity.magnitude;
            var obstacleGap = obstacle.transform.position.z - Vehicle.Body.position.z;
            Vehicle.SetCommand(default);
            yield return new WaitForSeconds(.85f);
            var fragment = obstacle.GetFragment(0);
            // Для крепкого дерева контракт — остановка под тягой у ствола при сохранении цельного коллайдера.
            var outcome = r2 && !shouldBreak
                ? heldSpeed < .50f && obstacleGap > 1.05f && obstacleGap < 3.6f
                : obstacle.LastImpactEnergy > 0f;
            Check(obstacle.IsBroken == shouldBreak && obstacle.IntactCollider.enabled != shouldBreak &&
                (fragment.detectCollisions || obstacle.IsFragmentSettled(0)) == shouldBreak && outcome,
                FormattableString.Invariant($"IMPACT {marker}: energy={obstacle.LastImpactEnergy:F0} J, impulse={obstacle.LastImpulse:F0} N·s, broken={obstacle.IsBroken}, fragments={obstacle.FragmentCount}, dynamic collision={fragment.detectCollisions}, lean={Vector3.Angle(fragment.transform.up, Vector3.up):F1}°, held speed={heldSpeed:F2} m/s, gap={obstacleGap:F2} m"));
            yield return Capture(image);
            driver.ResetToStart();
            Check(!obstacle.IsBroken && obstacle.IntactCollider.enabled && !fragment.detectCollisions,
                $"RESTORE {marker}: intact collider={obstacle.IntactCollider.enabled}, detached collision={fragment.detectCollisions}");
        }

        private void Configure1440p()
        {
            var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null && Screen.width * 1440 == Screen.height * 2560)
                pipeline.renderScale = 1440f / Screen.height;
            var scale = pipeline == null ? 1f : pipeline.renderScale;
            var width = Mathf.RoundToInt(Screen.width * scale);
            var height = Mathf.RoundToInt(Screen.height * scale);
            Check(width == 2560 && height == 1440 && QualitySettings.vSyncCount == 0 &&
                Application.targetFrameRate == -1 && Msaa() == 4 && QualitySettings.names.Length > 1,
                FormattableString.Invariant($"BENCHMARK render={width}x{height}, output={Screen.width}x{Screen.height}, URP scale={scale:F4}, quality={QualitySettings.names[QualitySettings.GetQualityLevel()]}, MSAA={Msaa()}, VSync={QualitySettings.vSyncCount}, cap={Application.targetFrameRate}"));
        }

        private int ObserveCombinations(Keyboard keys)
        {
            var a = keys.aKey.isPressed;
            var d = keys.dKey.isPressed;
            var left = Vehicle.LeftTrack.Command;
            var right = Vehicle.RightTrack.Command;
            if (keys.wKey.isPressed)
                return a && left == 0f && right > .9f ? 1 : d && left > .9f && right == 0f ? 2 : 0;
            if (keys.sKey.isPressed)
                return a && left == 0f && right < -.9f ? 4 : d && left < -.9f && right == 0f ? 8 : 0;
            return 0;
        }

        private IEnumerator StepCourse(string obstacle, string image, float throttle, float yaw)
        {
            var box = GameObject.Find(obstacle).GetComponent<BoxCollider>().bounds;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            var forward = rotation * Vector3.forward;
            var start = new Vector3(box.center.x, .07f, box.center.z) - forward * 3.6f;
            Vehicle.ResetAt(start, rotation);
            Physics.SyncTransforms();
            driver.Orbit.Recenter(-79f, 10f, 5.6f);
            yield return new WaitForSeconds(.8f);
            Vehicle.SetCommand(new TrackCommand(throttle, throttle));
            yield return new WaitForSeconds(1.15f);
            yield return Capture(image);
            yield return new WaitForSeconds(5.0f);
            Vehicle.SetCommand(default);
            var advance = Vector3.Dot(Vehicle.Body.position - box.center, forward);
            Check(advance > 1.3f, FormattableString.Invariant($"STEP {obstacle} | {advance:F2} m past center"));
            yield return Capture(image + "-cleared");
        }

        private IEnumerator CapturePaint()
        {
            driver.ResetToStart();
            while (visuals.PaintIndex != 0)
                visuals.CyclePaint();
            for (var index = 0; index < 3; index++)
            {
                driver.Orbit.Recenter(115f + 58f * index, 12f + index * 5f, 4.7f);
                if (gunMount != null) gunMount.Aim(driver.Combat.Profile.MainWeapon,
                    gunMount.Muzzle.position + driver.Orbit.ViewDirection * 190f, 1f, .7f);
                yield return new WaitForSeconds(.35f);
                yield return Capture($"13-paint-{index + 1}");
                visuals.CyclePaint();
            }
        }

        private IEnumerator CaptureSideAndLabels()
        {
            var board = FindObjectsByType<TextMesh>().Single(label => label.text == "РАЗГОН");
            var mesh = board.GetComponent<MeshRenderer>();
            Check(mesh.sharedMaterial.shader.name == "Penetration/World Sign Text" &&
                mesh.sharedMaterial.mainTexture != null && mesh.sharedMaterial.shader.isSupported,
                $"WORLD LABEL: {mesh.sharedMaterial.shader.name}, atlas={mesh.sharedMaterial.mainTexture != null}");
            var labelPosition = board.transform.position;
            Vehicle.ResetAt(new Vector3(labelPosition.x + 4.2f, .07f, labelPosition.z - .54f), Quaternion.identity);
            Physics.SyncTransforms();
            driver.Orbit.Recenter(-90f, -5.5f, 4.85f);
            yield return new WaitForSeconds(.55f);
            yield return Capture("14-side-occlusion");
            driver.Orbit.Recenter(-89f, 3f, 4.3f);
            yield return Capture("15-running-gear");
        }

        private IEnumerator CaptureMotion()
        {
            recordFrames = false;
            var folder = Path.Combine(directory, "motion");
            Directory.CreateDirectory(folder);
            var frames = new RenderTexture(640, 360, 0);
            var pixels = new Texture2D(640, 360, TextureFormat.RGB24, false);
            foreach (var (marker, name) in new[] { ("Rough", "rough"), ("Hill run", "meadow"), ("Trench", "trench") })
            {
                Position(marker, name == "trench" ? -80f : -54f);
                yield return new WaitForSeconds(.6f);
                Vehicle.SetCommand(Forward);
                yield return new WaitForSeconds(.75f);
                for (var i = 0; i < 17; i++)
                {
                    driver.Orbit.Look(new Vector2(7f, 0f), i == 8 ? 1f : 0f);
                    yield return new WaitForEndOfFrame();
                    var full = ScreenCapture.CaptureScreenshotAsTexture();
                    if (full == null)
                        break;
                    var active = RenderTexture.active;
                    Graphics.Blit(full, frames);
                    RenderTexture.active = frames;
                    pixels.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
                    pixels.Apply();
                    RenderTexture.active = active;
                    File.WriteAllBytes(Path.Combine(folder, $"{name}-{i:D2}.png"), pixels.EncodeToPNG());
                    Destroy(full);
                    yield return new WaitForSecondsRealtime(.095f);
                }
                Vehicle.SetCommand(default);
            }
            frames.Release();
            Destroy(frames);
            Destroy(pixels);
        }

        private IEnumerator VerifyDisplay()
        {
            if (QualitySettings.renderPipeline is UniversalRenderPipelineAsset pipeline)
                pipeline.renderScale = 1f;
            foreach (var mode in new[] { FullScreenMode.Windowed, FullScreenMode.FullScreenWindow, FullScreenMode.ExclusiveFullScreen })
            {
                var size = new Vector2Int(1920, 1080);
                var window = mode == FullScreenMode.Windowed;
                var quality = window ? 0 : QualitySettings.names.Length - 1;
                var msaa = window ? 2 : mode == FullScreenMode.FullScreenWindow ? 4 : 8;
                var cap = window ? 60 : -1;
                ProvingGroundGraphics.ApplyRuntime(size, mode, quality, msaa, !window, cap);
                yield return new WaitForSecondsRealtime(.65f);
                Check(Screen.fullScreenMode == mode && Screen.width == size.x && Screen.height == size.y
                    && QualitySettings.GetQualityLevel() == quality && Msaa() == msaa
                    && QualitySettings.vSyncCount == (window ? 0 : 1) && Application.targetFrameRate == cap,
                    $"DISPLAY {mode} -> {Screen.fullScreenMode} {Screen.width}x{Screen.height}, quality={QualitySettings.names[QualitySettings.GetQualityLevel()]}, MSAA={Msaa()}, VSync={QualitySettings.vSyncCount}, cap={Application.targetFrameRate}");
            }
            ProvingGroundGraphics.ApplyRuntime(new Vector2Int(1280, 720), FullScreenMode.Windowed,
                QualitySettings.names.Length - 1, 1, false, -1);
            yield return new WaitForSecondsRealtime(.40f);
            Check(Screen.fullScreenMode == FullScreenMode.Windowed && Screen.width == 1280
                && Screen.height == 720 && Msaa() == 1, $"DISPLAY return to window {Screen.width}x{Screen.height}, MSAA={Msaa()}");
        }

        private static int Msaa() => (QualitySettings.renderPipeline as UniversalRenderPipelineAsset)?.msaaSampleCount ?? 1;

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
