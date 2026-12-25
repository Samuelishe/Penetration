using System;
using System.Collections;
using System.IO;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Penetration.Vehicle
{
    internal sealed class R3ImpactReview : MonoBehaviour
    {
        private ProvingGroundDriver driver;
        private CombatVehicle actor, target;
        private CombatWorld world;
        private Camera lens;
        private string output;
        private int failures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RunIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-penetration-impact-review");
            if (index < 0 || index + 1 >= args.Length) return;
            GameModes.WhenLoaded(DuelMatch.RangeScene, () =>
            {
                var review = new GameObject("R3 impact review").AddComponent<R3ImpactReview>();
                review.output = Path.GetFullPath(args[index + 1]);
                review.StartCoroutine(review.Run());
            });
        }

        private IEnumerator Run()
        {
            Directory.CreateDirectory(output);
            driver = FindAnyObjectByType<ProvingGroundDriver>();
            actor = driver.Combat;
            target = driver.Range.Targets[0];
            world = driver.Range.World;
            lens = driver.Orbit.Lens;
            Application.runInBackground = true;
            ProvingGroundGraphics.ApplyRuntime(new Vector2Int(1920, 1080), FullScreenMode.Windowed,
                QualitySettings.names.Length - 1, 4, false, -1);
            yield return new WaitForSecondsRealtime(.8f);
            driver.enabled = false;
            driver.Orbit.enabled = false;
            lens.fieldOfView = 39f;

            var solid = actor.Weapon.SelectedAmmo;
            solid.Damage = 20;
            yield return Closeup(target, solid, new Vector3(-.20f, .79f, 2.7f), Vector3.back,
                HitOutcome.Penetration, "01-penetration");
            yield return Closeup(target, solid, new Vector3(.075f, 1.03f, 2.7f), Vector3.back,
                HitOutcome.Blocked, "02-no-penetration");
            yield return Closeup(target, solid, new Vector3(-.84f, 1.17f, 1.80f),
                new Vector3(.985f, 0f, -.174f).normalized, HitOutcome.Ricochet, "03-ricochet");
            var explosive = actor.Profile.MainWeapon.Slot(1);
            yield return Closeup(target, explosive, new Vector3(.06f, .91f, 2.7f), Vector3.back,
                HitOutcome.Blocked, "04-HE-soot");
            yield return Closeup(target, solid, new Vector3(2.7f, 1.72f, .29f), Vector3.left,
                HitOutcome.Penetration, "05-turret");

            var marks = world.ImpactCount(target);
            var original = world.RecentImpactPosition(target);
            target.Control(new WeaponCommand(target.transform.position + 26f * target.transform.right + Vector3.up * 1.7f), 1.25f);
            yield return null;
            Check(world.ImpactCount(target) == marks && Vector3.Distance(original, world.RecentImpactPosition(target)) > .08f,
                "The turret moves the decal with its visible mesh.");
            var point = target.transform.TransformPoint(new Vector3(0f, 1.27f, .6f));
            Frame(target, point, 3.1f);
            yield return Still("06-series-after-turret-turn");

            var oldHealth = actor.Damage.Health;
            StartShot(actor, solid, new Vector3(-2.7f, 1.72f, .29f), Vector3.right);
            yield return new WaitForSecondsRealtime(1.2f);
            var beforeDrive = world.RecentImpactPosition(actor);
            var repaired = actor.Repair();
            driver.Vehicle.SetCommand(new TrackCommand(.62f, .62f));
            yield return new WaitForSecondsRealtime(1.3f);
            driver.Vehicle.SetCommand(default);
            Check(actor.Damage.Health < oldHealth && repaired && world.ImpactCount(actor) == 1 &&
                Vector3.Distance(beforeDrive, world.RecentImpactPosition(actor)) > .35f,
                "A real hit, repair and driving preserve the decal on the player.");
            Frame(actor, world.RecentImpactPosition(actor), .95f);
            yield return Still("07-repaired-after-driving");

            var finishing = actor.Weapon.SelectedAmmo;
            for (var shot = 0; shot < 5 && !target.IsDestroyed; shot++)
            {
                StartShot(target, finishing, new Vector3(-.24f, .79f, 2.7f), Vector3.back);
                yield return new WaitForSecondsRealtime(.19f);
                if (actor.LastImpact.Outcome != HitOutcome.Penetration) break;
            }
            Check(target.IsDestroyed && world.ImpactCount(target) > marks, "The wreck retains its accumulated impact marks.");
            Frame(target, point, 2.9f);
            yield return new WaitForSecondsRealtime(.62f);
            yield return Still("08-wreck");
            ProvingGroundGraphics.ApplyRuntime(new Vector2Int(1920, 1080), FullScreenMode.Windowed, 0, 2, false, -1);
            yield return new WaitForSecondsRealtime(.45f);
            Check(QualitySettings.GetQualityLevel() == 0 &&
                QualitySettings.renderPipeline is UniversalRenderPipelineAsset pipeline && pipeline.msaaSampleCount == 2,
                "Economy URP profile and 2x MSAA.");
            yield return Still("09-wreck-economy");
            driver.ResetToStart();
            driver.Orbit.enabled = false;
            Frame(target, point, 2.9f);
            Check(world.ImpactCount(target) == 0 && world.ImpactCount(actor) == 0 && !target.IsDestroyed,
                "Range reset removes all tank decals and restores the target.");
            yield return Still("10-reset-clean");
            Log(failures == 0 ? "RESULT PASS" : $"RESULT FAIL {failures}");
            Application.Quit(failures == 0 ? 0 : 4);
        }

        private IEnumerator Closeup(CombatVehicle receiver, Ammunition ammo, Vector3 localOrigin, Vector3 localDirection,
            HitOutcome expected, string name)
        {
            var before = world.ImpactCount(receiver);
            StartShot(receiver, ammo, localOrigin, localDirection);
            yield return new WaitForSecondsRealtime(1.3f);
            Check(actor.LastImpact.Outcome == expected && world.ImpactCount(receiver) == before + 1,
                $"{name}: outcome={actor.LastImpact.Outcome}; marks={world.ImpactCount(receiver)}");
            Frame(receiver, world.RecentImpactPosition(receiver), .74f);
            yield return Still(name);
        }

        private void StartShot(CombatVehicle receiver, Ammunition ammo, Vector3 localOrigin, Vector3 localDirection)
        {
            world.Launch(receiver == actor ? target : actor, ammo,
                receiver.transform.TransformPoint(localOrigin), receiver.transform.TransformDirection(localDirection));
        }

        private void Frame(CombatVehicle receiver, Vector3 point, float distance)
        {
            var direction = (receiver.transform.forward + receiver.transform.right * .28f + Vector3.up * .15f).normalized;
            lens.transform.position = point + direction * distance;
            lens.transform.LookAt(point, Vector3.up);
        }

        private IEnumerator Still(string name)
        {
            yield return new WaitForEndOfFrame();
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(output, name + ".png"), frame.EncodeToPNG());
            Destroy(frame);
            yield return null;
        }

        private void Check(bool value, string message)
        {
            if (!value) failures++;
            Log($"{(value ? "PASS" : "FAIL")} {message}");
        }

        private void Log(string message)
        {
            Debug.Log($"R3 impacts | {message}");
            File.AppendAllText(Path.Combine(output, "impacts.txt"), message + Environment.NewLine);
        }
    }
}
