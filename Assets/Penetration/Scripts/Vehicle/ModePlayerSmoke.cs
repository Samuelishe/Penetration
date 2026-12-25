using System;
using System.Collections;
using System.IO;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Penetration.Vehicle
{
    internal sealed class ModePlayerSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RunIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            var flag = Array.IndexOf(args, "-penetration-mode-smoke");
            if (flag < 0 || flag + 1 >= args.Length) return;
            var smoke = new GameObject("Menu and armor smoke").AddComponent<ModePlayerSmoke>();
            DontDestroyOnLoad(smoke.gameObject);
            smoke.StartCoroutine(smoke.Run(Path.GetFullPath(args[flag + 1])));
        }

        private IEnumerator Run(string destination)
        {
            Application.runInBackground = true;
            Application.targetFrameRate = 30;
            Directory.CreateDirectory(destination);
            yield return new WaitUntil(() => SplashScreen.isFinished);
            var menu = FindAnyObjectByType<GameMenu>();
            if (menu == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Application.Quit(2);
                yield break;
            }
            yield return Frame("MainMenu");
            menu.ShowSettings();
            yield return Frame("Settings");
            menu.Open(GameModes.Armor);
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == GameModes.Armor);
            yield return null;
            var viewer = FindAnyObjectByType<ArmorViewer>();
            if (viewer == null || viewer.Target == null || FindAnyObjectByType<Terrain>() != null)
            {
                Application.Quit(3);
                yield break;
            }
            yield return Frame("Armor-AP");
            viewer.Rotate(64f, 2f);
            viewer.SelectRound(1);
            yield return new WaitForSecondsRealtime(.16f);
            yield return Frame("Armor-HE");
            viewer.Rotate(-25f, 11f);
            viewer.SelectView(ArmorViewMode.Modules);
            yield return new WaitForSecondsRealtime(.16f);
            yield return Frame("InternalModules");
            viewer.SelectView(ArmorViewMode.Crew);
            yield return Frame("Crew");
            viewer.OpenMenu();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == GameModes.Menu);
            FindAnyObjectByType<GameMenu>().Open(DuelMatch.RangeScene);
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == DuelMatch.RangeScene);
            yield return null;
            var player = FindAnyObjectByType<ProvingGroundRange>().Player;
            player.Damage.DamageModule(ModuleId.FuelTank, player.Damage.Integrity(ModuleId.FuelTank));
            player.Damage.DamageCrew(1, player.Weapon.SelectedAmmo.CrewDamage);
            yield return new WaitForSecondsRealtime(.65f);
            yield return Frame("DamageAndFire");
            if (player.Damage.Health >= player.Damage.Maximum || !player.Extinguish() || !player.Repair())
            {
                Application.Quit(4);
                yield break;
            }
            var shellDamage = player.Weapon.SelectedAmmo.ModuleDamage;
            var orbit = FindAnyObjectByType<OrbitCamera>();
            var cameraDistance = orbit.ActualDistance;
            for (var strike = 0; strike < 4; strike++) player.Damage.DamageModule(ModuleId.AmmoRack, shellDamage);
            if (player.Damage.Cause != DestructionCause.Ammunition ||
                player.Mount.Turret.parent.GetComponent<Rigidbody>() == null)
            {
                Application.Quit(5);
                yield break;
            }
            yield return new WaitForSecondsRealtime(.2f);
            if (orbit.ActualDistance < cameraDistance - .5f)
            {
                Application.Quit(6);
                yield break;
            }
            yield return Frame("Detonation");
            Debug.Log($"Mode smoke passed: {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceType}");
            Application.Quit(0);

            IEnumerator Frame(string name)
            {
                yield return null;
                yield return new WaitForEndOfFrame();
                var image = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(destination, name + ".png"), image.EncodeToPNG());
                Destroy(image);
            }
        }
    }
}
