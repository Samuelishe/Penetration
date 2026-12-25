using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Penetration.Vehicle;

namespace Penetration
{
    public sealed class ProvingGroundSmoke : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartIfRequested()
        {
            var arguments = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(arguments, "-penetration-smoke");
            if (index < 0)
                return;

            if (index + 1 >= arguments.Length || !Path.IsPathFullyQualified(arguments[index + 1]))
            {
                Debug.LogError("R0 smoke: укажите абсолютный путь к PNG.");
                Application.Quit(2);
                return;
            }

            GameModes.WhenLoaded(DuelMatch.RangeScene, () =>
                new GameObject("ProvingGround Smoke").AddComponent<ProvingGroundSmoke>()
                    .StartCoroutine(Capture(arguments[index + 1])));
        }

        private static IEnumerator Capture(string destination)
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            yield return new WaitUntil(() => SplashScreen.isFinished);
            yield return new WaitForSecondsRealtime(1f);
            yield return new WaitForEndOfFrame();

            var scene = SceneManager.GetActiveScene();
            if (scene.path != "Assets/Penetration/Scenes/ProvingGround.unity" || Camera.main == null ||
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Debug.LogError($"R0 smoke: сцена или графическое устройство не готовы. Сцена: {scene.path}");
                Application.Quit(1);
                yield break;
            }

            Texture2D frame = null;
            try
            {
                frame = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(destination, frame.EncodeToPNG());
                Debug.Log($"R0 smoke: {scene.name}, {frame.width}x{frame.height}, {SystemInfo.graphicsDeviceType}");
                Application.Quit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
            finally
            {
                Destroy(frame);
            }
        }
    }
}
