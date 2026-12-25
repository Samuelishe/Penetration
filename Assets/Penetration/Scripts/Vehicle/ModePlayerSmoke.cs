using System;
using System.Collections;
using System.IO;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Penetration.Vehicle
{
    internal sealed class ModePlayerSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RunIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            var flag = Array.IndexOf(args, "-penetration-indicators-smoke");
            var indicators = flag >= 0;
            if (!indicators) flag = Array.IndexOf(args, "-penetration-mode-smoke");
            if (flag < 0 || flag + 1 >= args.Length) return;
            var smoke = new GameObject("Player smoke").AddComponent<ModePlayerSmoke>();
            DontDestroyOnLoad(smoke.gameObject);
            var destination = Path.GetFullPath(args[flag + 1]);
            smoke.StartCoroutine(indicators ? smoke.RunIndicators(destination) : smoke.Run(destination));
        }

        private IEnumerator RunIndicators(string destination)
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
            yield return Frame(destination, "PlayerNickname");
            menu.Open(DuelMatch.BattleScene);
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == DuelMatch.BattleScene);
            yield return null;
            var duel = FindAnyObjectByType<DuelMatch>();
            duel.enabled = false;
            duel.Restart(17, 1);
            var hud = FindAnyObjectByType<CombatHud>();
            hud.VisibleForSmoke = true;
            var orbit = FindAnyObjectByType<OrbitCamera>();
            orbit.Recenter(duel.PlayerOpeningYaw, 2f);
            duel.Opponent.SetBattleVisible(true);
            yield return Frame(destination, "Duel-Visible");
            var root = hud.GetComponent<UIDocument>().rootVisualElement;
            var enemy = root.Q<VisualElement>("battle-marker-2");
            if (enemy == null || enemy.style.display.value != DisplayStyle.Flex ||
                enemy.Q<Label>(className: "battle-ai").style.display.value != DisplayStyle.Flex)
            {
                Application.Quit(7);
                yield break;
            }
            duel.Opponent.SetBattleVisible(false);
            yield return Frame(destination, "Duel-Hidden");
            if (enemy.style.display.value != DisplayStyle.None)
            {
                Application.Quit(8);
                yield break;
            }

            GameModes.Load(DuelMatch.RangeScene);
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == DuelMatch.RangeScene);
            yield return null;
            var range = FindAnyObjectByType<ProvingGroundRange>();
            hud = FindAnyObjectByType<CombatHud>();
            hud.VisibleForSmoke = true;
            orbit = FindAnyObjectByType<OrbitCamera>();
            orbit.Recenter();
            var target = range.Targets[0];
            var shell = range.Player.Weapon.SelectedAmmo;
            shell.Drop = 0f;
            range.World.Launch(range.Player, shell, target.transform.TransformPoint(new Vector3(0f, .70f, 3f)),
                -target.transform.forward);
            range.World.Step(.04f);
            yield return new WaitForSecondsRealtime(.16f);
            yield return Frame(destination, "Range-Hit");
            root = hud.GetComponent<UIDocument>().rootVisualElement;
            var id = 0;
            foreach (var participant in range.World.Roster.Participants)
                if (participant.Vehicle == target) id = participant.Id;
            var card = root.Q<VisualElement>($"battle-marker-{id}");
            if (card == null || card.style.display.value != DisplayStyle.Flex ||
                card.Q<Label>(className: "battle-hp").text != "430 / 500")
            {
                Application.Quit(9);
                yield break;
            }
            for (var zoom = 0; zoom < 7; zoom++) orbit.Look(Vector2.zero, 1f);
            target.Damage.DamageModule(ModuleId.FuelTank, 84f);
            yield return new WaitForSecondsRealtime(.65f);
            yield return Frame(destination, "Optics-Fire");
            if (!orbit.OpticsSettled || card.style.display.value != DisplayStyle.Flex ||
                target.Damage.Health >= 430 || !target.Extinguish())
            {
                Application.Quit(10);
                yield break;
            }
            range.Restore();
            yield return Frame(destination, "Optics-Reset");
            if (card.Q<Label>(className: "battle-hp").text != "500 / 500")
            {
                Application.Quit(11);
                yield break;
            }
            Debug.Log($"Battle indicators smoke passed: {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceType}");
            Application.Quit(0);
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
            yield return Frame(destination, "MainMenu");
            menu.ShowSettings();
            yield return Frame(destination, "Settings");
            menu.Open(GameModes.Armor);
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == GameModes.Armor);
            yield return null;
            var viewer = FindAnyObjectByType<ArmorViewer>();
            if (viewer == null || viewer.Target == null || FindAnyObjectByType<Terrain>() != null)
            {
                Application.Quit(3);
                yield break;
            }
            yield return Frame(destination, "Armor-AP");
            viewer.Rotate(64f, 2f);
            viewer.SelectRound(1);
            yield return new WaitForSecondsRealtime(.16f);
            yield return Frame(destination, "Armor-HE");
            viewer.Rotate(-25f, 11f);
            viewer.SelectView(ArmorViewMode.Modules);
            yield return new WaitForSecondsRealtime(.16f);
            yield return Frame(destination, "InternalModules");
            viewer.SelectView(ArmorViewMode.Crew);
            yield return Frame(destination, "Crew");
            viewer.OpenMenu();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == GameModes.Menu);
            FindAnyObjectByType<GameMenu>().Open(DuelMatch.RangeScene);
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == DuelMatch.RangeScene);
            yield return null;
            var player = FindAnyObjectByType<ProvingGroundRange>().Player;
            player.Damage.DamageModule(ModuleId.FuelTank, player.Damage.Integrity(ModuleId.FuelTank));
            player.Damage.DamageCrew(1, player.Weapon.SelectedAmmo.CrewDamage);
            yield return new WaitForSecondsRealtime(.65f);
            yield return Frame(destination, "DamageAndFire");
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
            yield return Frame(destination, "Detonation");
            Debug.Log($"Mode smoke passed: {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceType}");
            Application.Quit(0);
        }

        private static IEnumerator Frame(string destination, string name)
        {
            yield return null;
            yield return new WaitForEndOfFrame();
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(destination, name + ".png"), image.EncodeToPNG());
            Destroy(image);
        }
    }
}
