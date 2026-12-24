using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Penetration.Vehicle
{
    internal sealed class DuelPlayerSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RunIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            var flag = Array.IndexOf(args, "-penetration-duel-smoke");
            if (flag < 0 || flag + 1 >= args.Length) return;
            var verifier = new GameObject("R4 Player verification").AddComponent<DuelPlayerSmoke>();
            DontDestroyOnLoad(verifier.gameObject);
            verifier.StartCoroutine(verifier.Run(Path.GetFullPath(args[flag + 1])));
        }

        private IEnumerator Run(string output)
        {
            Directory.CreateDirectory(output);
            DuelMatch duel = null;
            Application.runInBackground = true;
            var expires = Time.realtimeSinceStartup + 12f;
            while (duel == null && Time.realtimeSinceStartup < expires)
            {
                duel = FindAnyObjectByType<DuelMatch>();
                yield return null;
            }
            if (duel == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Debug.LogError("R4 Player: battle scene or graphics device did not initialize.");
                Application.Quit(2);
                yield break;
            }
            yield return new WaitUntil(() => SplashScreen.isFinished);
            var driver = FindAnyObjectByType<ProvingGroundDriver>();
            duel.Restart(19733, 2);
            driver.Orbit.Recenter(duel.PlayerOpeningYaw);
            var initial = duel.Opponent.transform.position;
            var boot = $"R4 {Application.version} {duel.gameObject.scene.name} " +
                $"{duel.Ground.terrainData.size.x:F0}x{duel.Ground.terrainData.size.z:F0} " +
                $"{Screen.width}x{Screen.height} {SystemInfo.graphicsDeviceType}";
            var initialHealth = duel.Player.Damage.Health == 500 && duel.Opponent.Damage.Health == 500;
            var hiddenInitially = !duel.Opponent.BattleVisible;
            var started = Time.time;
            yield return Capture("01-deployment");

            var contact = -1f;
            var shot = -1f;
            var seenShots = 0;
            var movingShots = 0;
            var firstPosition = Vector3.zero;
            var relocation = 0f;
            var body = duel.Opponent.GetComponent<Rigidbody>();
            while (Time.time - started < 62f && duel.Outcome == DuelMatch.Result.Active)
            {
                if (contact < 0f && duel.PlayerSight.Visible)
                {
                    contact = Time.time - started;
                    yield return Capture("02-contact");
                }

                if (duel.Opponent.Shots > seenShots)
                {
                    seenShots = duel.Opponent.Shots;
                    if (body.linearVelocity.magnitude > .45f) movingShots++;
                    if (seenShots == 1)
                    {
                        shot = Time.time - started;
                        firstPosition = duel.Opponent.LastShotPosition;
                        yield return Capture("03-first-shot");
                    }
                    relocation = Mathf.Max(relocation,
                        Vector3.Distance(firstPosition, duel.Opponent.LastShotPosition));
                    if (seenShots == 4) yield return Capture("04-sustained-battle");
                }
                if (seenShots >= 4 && relocation > 2.5f && movingShots > 0) break;
                yield return null;
            }

            var moved = Vector3.Distance(initial, duel.Opponent.transform.position);
            var pass = Application.version == "0.2.0.0003" && driver != null && driver.Duel == duel && initialHealth &&
                contact >= 0f && shot >= 0f && moved > 5f && seenShots >= 4 && relocation > 2.5f && movingShots > 0;
            var summary = FormattableString.Invariant(
                $"opening={duel.OpeningName} contact={contact:F2}s firstShot={shot:F2}s duration={Time.time - started:F2}s shots={seenShots} movingShots={movingShots} relocation={relocation:F2}m distance={moved:F2}m ammo={duel.Opponent.Weapon.Remaining} HP={duel.Player.Damage.Health}/{duel.Opponent.Damage.Health} initialHidden={hiddenInitially} action={duel.Bot.Plan.Action} recoveries={duel.Bot.Recoveries} RESULT {(pass ? "PASS" : "FAIL")}");
            File.WriteAllLines(Path.Combine(output, "duel.txt"), new[] { boot, summary });
            Debug.Log(boot);
            Debug.Log(summary);
            Application.Quit(pass ? 0 : 3);

            IEnumerator Capture(string name)
            {
                yield return new WaitForEndOfFrame();
                var image = ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG());
                }
                finally
                {
                    Destroy(image);
                }
            }
        }
    }
}
