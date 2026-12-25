using System;
using System.Collections;
using System.IO;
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
            viewer.OpenMenu();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == GameModes.Menu);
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
