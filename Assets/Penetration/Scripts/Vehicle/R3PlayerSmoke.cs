using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Penetration.Vehicle
{
    internal sealed class R3PlayerSmoke : MonoBehaviour
    {
        private ProvingGroundDriver driver;
        private CombatVehicle player, target;
        private OrbitCamera orbit;
        private string output, log;
        private int failures;
        private bool captureTimes, movingOnly, penetrationCaptured, combatOnly;
        private float SettledSpread => player.Profile.MainWeapon.MinimumSpread;
        private readonly List<float> times = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RunIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-penetration-combat-smoke");
            if (index < 0 || index + 1 >= args.Length) return;
            GameModes.WhenLoaded(DuelMatch.RangeScene, () =>
            {
                var smoke = new GameObject("R3 native verification").AddComponent<R3PlayerSmoke>();
                smoke.output = Path.GetFullPath(args[index + 1]);
                smoke.combatOnly = Array.IndexOf(args, "-penetration-combat-only") >= 0;
                smoke.StartCoroutine(smoke.Run());
            });
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(output);
            log = Path.Combine(output, "measurements.txt");
            driver = FindAnyObjectByType<ProvingGroundDriver>();
            player = driver.Combat;
            target = driver.Range.Targets[0];
            orbit = driver.Orbit;
            Application.runInBackground = true;
            ProvingGroundGraphics.ApplyRuntime(new Vector2Int(1920, 1080), FullScreenMode.Windowed,
                QualitySettings.names.Length - 1, 4, false, -1);
            yield return new WaitForSecondsRealtime(.9f);
            var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (!combatOnly && pipeline != null && Screen.width * 1440 == Screen.height * 2560)
                pipeline.renderScale = 1440f / Screen.height;
            var renderScale = pipeline == null ? 1f : pipeline.renderScale;
            var internalWidth = Mathf.RoundToInt(Screen.width * renderScale);
            var internalHeight = Mathf.RoundToInt(Screen.height * renderScale);
            Log($"Penetration! {Application.version} | {SystemInfo.processorType} | {SystemInfo.graphicsDeviceName}");
            var verifiedVersion = Application.version is "0.2.0.0002" or "0.2.0.0003";
            if (combatOnly) Check(verifiedVersion, "Combat-only verification.");
            else Check(verifiedVersion && internalWidth == 2560 && internalHeight == 1440 &&
                QualitySettings.vSyncCount == 0 && Application.targetFrameRate == -1 && pipeline?.msaaSampleCount == 4,
                $"SETUP render={internalWidth}x{internalHeight} output={Screen.width}x{Screen.height} MSAA={pipeline?.msaaSampleCount} cap={Application.targetFrameRate} VSync={QualitySettings.vSyncCount}");
            Signal("native-start");
            yield return Await(() => Reached("start-done") && driver.ObservedTarget == target, 10f);
            Check(driver.ObservedTarget == target && !player.Mount.AtLimit &&
                orbit.Lens.WorldToViewportPoint(player.Mount.Turret.position).y < .41f,
                $"START front={driver.ObservedTarget == target} turret screen y=" +
                $"{orbit.Lens.WorldToViewportPoint(player.Mount.Turret.position).y:F3} limit={player.Mount.AtLimit}");
            yield return Capture("01-combat-hud");
            if (!combatOnly)
            {
                BeginTiming();
                yield return new WaitForSecondsRealtime(2.4f);
                EndTiming("idle, four targets");

                var start = player.transform.position;
                var yaw = orbit.Yaw;
                var scoped = false;
                var scopeExit = false;
                var scopeCaptured = false;
                var scopedDrive = false;
                var divergent = false;
                var peakSpread = 0f;
                Signal("native-nav");
                BeginTiming(true);
                var until = Time.realtimeSinceStartup + 21f;
                while (!Reached("nav-done") && Time.realtimeSinceStartup < until)
                {
                    peakSpread = Mathf.Max(peakSpread, player.Weapon.Spread);
                    if (!divergent && Mathf.Abs(Mathf.DeltaAngle(yaw, orbit.Yaw)) > 9f &&
                        Vector3.Angle(orbit.ViewDirection, player.Mount.Direction) > 9f)
                    {
                        divergent = true;
                        yield return Capture("02-mount-catching-up");
                    }
                    scoped |= orbit.IsScoped;
                    scopedDrive |= orbit.IsScoped && driver.Vehicle.Body.linearVelocity.sqrMagnitude > .45f;
                    if (!scopeCaptured && orbit.OpticsSettled && orbit.ScopeStep == 2)
                    {
                        scopeCaptured = true;
                        yield return Capture("03-sniper");
                    }

                    scopeExit |= scoped && !orbit.IsScoped;
                    yield return null;
                }
                EndTiming("native drive above 0.6 m/s");
                Check(Reached("nav-done") && scoped && scopeCaptured && scopeExit && scopedDrive && divergent &&
                    Vector3.Distance(start, player.transform.position) > 2f && player.Shots == 0 && peakSpread > SettledSpread + .32f,
                    $"NAV travel={Vector3.Distance(start, player.transform.position):F2}m scope={scoped}/{scopeExit} drive while scoped={scopedDrive} independent={divergent} spread={peakSpread:F2}° shots={player.Shots}");

            }

            var resets = driver.ResetCount;
            Signal("native-fire");
            yield return Await(() => Reached("third-aim"), 10f);
            yield return Await(AimedAtTarget, 3f);
            var aimedYaw = orbit.Yaw;
            Check(driver.ResetCount > resets && Mathf.Abs(aimedYaw) > .1f && AimedAtTarget() && !orbit.IsScoped,
                $"NATIVE AIM yaw={aimedYaw:F2}° target={driver.ObservedTarget?.Label} spread={player.Weapon.Spread:F2}°");
            Signal("third-trigger");
            yield return Await(() => player.Shots > 0, 10f);
            Check(player.Shots == 1 && player.Weapon.Count(0) == 23 && player.Weapon.Reload > 0f,
                $"SHOT rounds={player.Weapon.Count(0)} shots={player.Shots} reload={player.Weapon.Reload:F2}s muzzle={player.LastShotPosition:F2}");
            StartCoroutine(Burst("fire"));
            yield return new WaitForSecondsRealtime(.105f);
            yield return Capture("04-muzzle");
            yield return Await(() => driver.Range.World.ResolvedShots >= 1, 2.8f);
            Check(driver.Range.World.ResolvedShots == 1 && HealthMatchesImpact(target.Damage.Maximum),
                $"FIRST IMPACT target HP={target.Damage.Health} outcome={player.LastImpact.Outcome} marks={driver.Range.World.ImpactCount(target)}");
            yield return CaptureFirstPenetration();
            Check(player.Shots == 1, $"RELOAD repeated trigger: fired={player.Shots}");

            var enteringDirection = orbit.ViewDirection;
            Signal("native-optics");
            for (var step = 0; step < 3; step++)
            {
                var expectedStep = step;
                var expectedFov = step == 0 ? 30f : step == 1 ? 18f : 10f;
                yield return Await(() => orbit.OpticsSettled && orbit.ScopeStep == expectedStep, 9f);
                Check(orbit.OpticsSettled && Mathf.Abs(orbit.Lens.fieldOfView - expectedFov) < .15f &&
                    Vector3.Distance(orbit.transform.position, player.transform.position) < 3f &&
                    Vector3.Angle(enteringDirection, orbit.ViewDirection) < 1.5f,
                    $"OPTICS {step + 1} fov={orbit.Lens.fieldOfView:F2}° mag={orbit.ScopeMagnification:F2}× " +
                    $"view delta={Vector3.Angle(enteringDirection, orbit.ViewDirection):F2}°");
                yield return Await(AimedAtTarget, 2f);
                yield return Capture($"scope-{step + 1}");
                var previousYaw = orbit.Yaw;
                Signal($"scope-{step + 1}-aim");
                var adjusted = $"scope-{step + 1}-adjusted";
                yield return Await(() => Reached(adjusted) && !Mathf.Approximately(previousYaw, orbit.Yaw) &&
                    AimedAtTarget() && player.Weapon.Loaded, 8f);
                Check(AimedAtTarget() && !Mathf.Approximately(previousYaw, orbit.Yaw),
                    $"NATIVE OPTICS AIM {step + 1} yaw={orbit.Yaw:F2}° target={driver.ObservedTarget?.Label}");
                yield return OpticsShot($"scope-{step + 1}-trigger");
                Signal($"scope-{step + 1}-done");
            }
            for (var extra = 1; extra <= 16 && !target.IsDestroyed; extra++)
            {
                yield return Await(() => player.Weapon.Loaded && AimedAtTarget(), 5f);
                Check(player.Weapon.Loaded && AimedAtTarget(), $"VOLLEY readiness {extra}");
                yield return OpticsShot($"extra-{extra}-trigger");
            }
            yield return new WaitForSecondsRealtime(.28f);
            yield return Capture("06-destroyed-target");
            Signal("volley-done");
            yield return Await(() => Reached("fire-done") && !orbit.IsScoped && orbit.ScopeMagnification < 1.02f, 9f);
            var volleyRounds = player.Shots;
            Check(Reached("fire-done") && !orbit.IsScoped && orbit.ScopeMagnification < 1.02f &&
                Vector3.Angle(enteringDirection, orbit.ViewDirection) < 1.5f && volleyRounds >= Mathf.CeilToInt((float)target.Damage.Maximum / player.Weapon.SelectedAmmo.Damage) && target.IsDestroyed &&
                player.LastImpact.Outcome == HitOutcome.Destroyed && player.Weapon.Count(0) == 24 - volleyRounds &&
                driver.Range.World.ImpactCount(target) > 0,
                $"TARGET destroyed={target.IsDestroyed} remaining={player.Weapon.Count(0)} fired={volleyRounds} " +
                $"resolved={driver.Range.World.ResolvedShots} marks={driver.Range.World.ImpactCount(target)} out of optics={!orbit.IsScoped}");
            Signal("native-ammo");
            yield return Await(() => Reached("ammo-two"), 8f);
            Check(player.Weapon.Selected == 1 && player.Weapon.Remaining == 12 && player.Shots == volleyRounds,
                $"SLOT TWO selected={player.Weapon.Selected} count={player.Weapon.Remaining} fired={player.Shots}");
            Signal("check-slot-three");
            yield return Await(() => Reached("ammo-three"), 8f);
            Check(player.Weapon.Selected == 1, $"ABSENT SLOT selected={player.Weapon.Selected}");
            if (combatOnly)
            {
                Log($"RESULT {(failures == 0 ? "PASS" : "FAIL")} failures={failures}");
                Application.Quit(failures == 0 ? 0 : 3);
                yield break;
            }
            Signal("native-training");
            yield return Await(() => driver.Range.ExerciseUsed, 9f);
            Check(driver.Range.ExerciseUsed && target.Damage.Health == target.Damage.Maximum && driver.Range.World.ImpactCount(target) == 0 &&
                player.Weapon.Count(0) == 24 &&
                player.Damage.Health == player.Damage.Maximum - 54 && player.Damage.Condition(ModuleId.LeftTrack) == ModuleCondition.Disabled &&
                player.Damage.Condition(ModuleId.Gun) == ModuleCondition.Damaged,
                $"TRAINING hp={player.Damage.Health} target={target.Damage.Health} track={player.Damage.Condition(ModuleId.LeftTrack)} gun={player.Damage.Condition(ModuleId.Gun)}");
            yield return new WaitForSecondsRealtime(.105f);
            yield return Capture("07-disabled-module");
            yield return Await(() => player.Damage.Condition(ModuleId.LeftTrack) == ModuleCondition.Damaged, 8f);
            Check(player.Damage.Condition(ModuleId.LeftTrack) == ModuleCondition.Damaged,
                $"AUTO REPAIR track={player.Damage.Condition(ModuleId.LeftTrack)}");
            Signal("native-repair");
            yield return Await(() => player.Damage.RepairRemaining > 0, 8f);
            Check(player.Damage.Condition(ModuleId.LeftTrack) == ModuleCondition.Sound
                && player.Damage.Condition(ModuleId.Gun) == ModuleCondition.Sound && player.Damage.RepairRemaining > 0,
                $"KIT cooldown={player.Damage.RepairRemaining:F2}s track={player.Damage.Condition(ModuleId.LeftTrack)} gun={player.Damage.Condition(ModuleId.Gun)}");
            yield return new WaitForSecondsRealtime(.105f);
            yield return Capture("08-kit-applied");
            Signal("native-pause");
            yield return Await(() => driver.Paused, 8f);
            var frozen = player.Damage.RepairRemaining;
            yield return Capture("09-pause");
            Signal("native-pause-click");
            yield return Await(() => Reached("pause-click-done"), 8f);
            yield return new WaitForSecondsRealtime(.55f);
            Check(driver.Paused && Mathf.Abs(frozen - player.Damage.RepairRemaining) < .02f && player.Shots == 0,
                $"PAUSE repair timer={frozen:F2}/{player.Damage.RepairRemaining:F2}s; shots={player.Shots}");
            Signal("native-resume");
            yield return Await(() => Reached("resume-done"), 14f);
            Check(Reached("resume-done") && driver.HasControl && !driver.Paused && player.Shots == 0 &&
                driver.FocusLossCount > 0, $"RESUME control={driver.HasControl} pauses={driver.Paused} shots={player.Shots} focus losses={driver.FocusLossCount}");

            Signal("benchmark-reset");
            yield return Await(() => Reached("benchmark-ready") && AimedAtTarget(), 12f);
            BeginTiming();
            Signal("benchmark-fire");
            yield return Await(() => Reached("benchmark-done") && driver.Range.World.ResolvedShots == 4, 18f);
            EndTiming("native fire series with four targets and effects");
            Check(player.Shots == 4 && driver.Range.World.ResolvedShots == 4,
                $"BENCHMARK four shots={player.Shots} destroyed={target.IsDestroyed}");

            driver.ResetToStart();
            if (pipeline != null) pipeline.renderScale = 1f;
            ProvingGroundGraphics.ApplyRuntime(new Vector2Int(900, 520), FullScreenMode.Windowed, 0, 2, false, 60);
            yield return new WaitForSecondsRealtime(.8f);
            Check(Screen.width == 900 && Screen.height == 520 && Application.targetFrameRate == 60 &&
                QualitySettings.GetQualityLevel() == 0, $"SMALL WINDOW {Screen.width}x{Screen.height} cap={Application.targetFrameRate}");
            yield return Capture("10-small-window");
            ProvingGroundGraphics.ApplyRuntime(new Vector2Int(840, 480), FullScreenMode.Windowed, 0, 2, false, 60);
            yield return new WaitForSecondsRealtime(.8f);
            Check(Screen.width == 840 && Screen.height == 480, $"COMPACT WINDOW {Screen.width}x{Screen.height}");
            yield return Capture("10b-compact-window");
            ProvingGroundGraphics.ApplyRuntime(new Vector2Int(1920, 1080), FullScreenMode.FullScreenWindow,
                QualitySettings.names.Length - 1, 4, false, -1);
            yield return new WaitForSecondsRealtime(.8f);
            Check(Screen.fullScreenMode == FullScreenMode.FullScreenWindow && Screen.width == 1920 &&
                Screen.height == 1080, $"FULL WINDOW {Screen.fullScreenMode} {Screen.width}x{Screen.height}");
            yield return Capture("11-fullscreen-hud");
            for (var wheel = 0; wheel < 6; wheel++) orbit.Look(Vector2.zero, 1f);
            yield return Await(() => orbit.OpticsSettled, 2f);
            Check(orbit.OpticsSettled, "Exit Player while optics are active.");
            Log($"RESULT {(failures == 0 ? "PASS" : "FAIL")} failures={failures}");
            Application.Quit(failures == 0 ? 0 : 3);
        }

        private bool AimedAtTarget() => driver.ObservedTarget == target && !player.Mount.AtLimit &&
            player.Weapon.Spread <= SettledSpread + .05f;

        private bool HealthMatchesImpact(int previous)
        {
            var impact = player.LastImpact;
            return target.Damage.Health == previous - (impact.Victim == target ? impact.Damage : 0);
        }

        private IEnumerator OpticsShot(string trigger)
        {
            var shots = player.Shots;
            var resolved = driver.Range.World.ResolvedShots;
            var before = target.Damage.Health;
            Signal(trigger);
            yield return Await(() => player.Shots > shots, 8f);
            if (before <= 70) StartCoroutine(Burst("wreck"));
            yield return Await(() => driver.Range.World.ResolvedShots > resolved, 2.8f);
            Check(player.Shots == shots + 1 && driver.Range.World.ResolvedShots == resolved + 1 && HealthMatchesImpact(before),
                $"OPTICS FIRE shots={player.Shots} outcome={player.LastImpact.Outcome} HP={target.Damage.Health}");
            yield return CaptureFirstPenetration();
        }

        private IEnumerator CaptureFirstPenetration()
        {
            if (penetrationCaptured || player.LastImpact.Victim != target || player.LastImpact.Damage <= 0) yield break;
            penetrationCaptured = true;
            yield return new WaitForSecondsRealtime(.08f);
            yield return Capture("05-penetration");
        }

        private IEnumerator Burst(string name)
        {
            for (var frame = 0; frame < 8; frame++)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(output, $"burst-{name}-{frame:00}.png"));
                yield return new WaitForSecondsRealtime(.05f);
            }
        }

        private IEnumerator Capture(string name)
        {
            var timing = captureTimes;
            captureTimes = false;
            yield return new WaitForEndOfFrame();
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            if (frame != null)
            {
                File.WriteAllBytes(Path.Combine(output, name + ".png"), frame.EncodeToPNG());
                Destroy(frame);
            }
            else Check(false, $"No rendered frame for {name}");
            yield return null;
            yield return null;
            captureTimes = timing;
        }

        private void Update()
        {
            if (captureTimes && (!movingOnly || driver.Vehicle.Body.linearVelocity.sqrMagnitude >= .36f))
                times.Add(Time.unscaledDeltaTime * 1000f);
        }

        private void BeginTiming(bool onlyMoving = false)
        {
            times.Clear();
            movingOnly = onlyMoving;
            captureTimes = true;
        }

        private void EndTiming(string label)
        {
            captureTimes = false;
            if (times.Count < 10) return;
            var total = 0d;
            foreach (var sample in times) total += sample;
            times.Sort();
            Log(FormattableString.Invariant($"FPS {label} n={times.Count} mean={1000d * times.Count / total:F1} FPS frame mean={total / times.Count:F3} ms median={times[times.Count / 2]:F3} ms p95={times[Mathf.Min(times.Count - 1, (int)(times.Count * .95f))]:F3} ms"));
        }

        private static IEnumerator Await(Func<bool> predicate, float seconds)
        {
            var until = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < until) yield return null;
        }

        private bool Reached(string phase) => File.Exists(Path.Combine(output, phase));
        private void Signal(string phase) => File.WriteAllText(Path.Combine(output, phase), "ready");
        private void Check(bool valid, string message)
        {
            if (!valid) failures++;
            Log($"{(valid ? "PASS" : "FAIL")} {message}");
        }
        private void Log(string message)
        {
            File.AppendAllText(log, message + Environment.NewLine);
            Debug.Log($"R3 Player | {message}");
        }
    }
}
