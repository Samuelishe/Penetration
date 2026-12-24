using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Penetration.Vehicle
{
    internal sealed class ProvingGroundGraphics
    {
        private const string Prefix = "graphics.";
        private static readonly FullScreenMode[] Modes =
            { FullScreenMode.Windowed, FullScreenMode.FullScreenWindow, FullScreenMode.ExclusiveFullScreen };
        private static readonly string[] ModeNames = { "Окно", "Без рамки", "Полный экран" };
        private static readonly int[] Samples = { 1, 2, 4, 8 };
        private static readonly string[] SampleNames = { "Выкл.", "2×", "4×", "8×" };
        private static readonly int[] Caps = { -1, 30, 60, 120, 144, 240 };
        private static readonly string[] CapNames = { "Без лимита", "30", "60", "120", "144", "240" };
        private readonly Vector2Int[] resolutions;
        private readonly string[] qualityNames;
        private int mode, resolution, quality, samples, cap;
        private bool sync;

        public ProvingGroundGraphics()
        {
            var fallback = new Vector2Int(Screen.width, Screen.height);
            resolutions = Screen.resolutions.Select(item => new Vector2Int(item.width, item.height))
                .Append(fallback).Distinct().OrderBy(item => item.x).ThenBy(item => item.y).ToArray();
            qualityNames = QualitySettings.names.Select(name => name switch
            {
                "Mobile" => "Экономное",
                "PC" => "Высокое",
                _ => name
            }).ToArray();

            mode = ReadIndex("mode", Modes.Length, 0);
            quality = ReadIndex("quality", qualityNames.Length, QualitySettings.GetQualityLevel());
            samples = ReadIndex("msaa", Samples.Length, 2);
            cap = ReadIndex("cap", Caps.Length, 0);
            sync = PlayerPrefs.GetInt(Prefix + "vsync", 1) != 0;
            var saved = new Vector2Int(PlayerPrefs.GetInt(Prefix + "width", fallback.x),
                PlayerPrefs.GetInt(Prefix + "height", fallback.y));
            resolution = Array.IndexOf(resolutions, saved);
            if (resolution < 0)
                resolution = Array.IndexOf(resolutions, fallback);

            // Явные параметры окна имеют приоритет в прогонах Player.
            if (!Application.isEditor && !Environment.GetCommandLineArgs().Any(arg =>
                    arg.StartsWith("-screen-", StringComparison.OrdinalIgnoreCase)
                    || arg.StartsWith("-penetration-", StringComparison.OrdinalIgnoreCase)))
                Apply(false);
        }

        public void Draw(float width, float height, Action resume)
        {
            var rect = new Rect((width - 472f) * 0.5f, (height - 365f) * 0.5f, 472f, 365f);
            var color = GUI.color;
            GUI.color = new Color(.10f, .12f, .10f, .96f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = color;
            GUILayout.BeginArea(new Rect(rect.x + 13f, rect.y + 10f, rect.width - 26f, rect.height - 20f));
            GUILayout.Label("Графические настройки");
            GUILayout.Space(5f);
            GUILayout.Label("Режим экрана");
            mode = GUILayout.SelectionGrid(mode, ModeNames, ModeNames.Length);
            GUILayout.Label("Разрешение");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("‹", GUILayout.Width(50f))) resolution = (resolution + resolutions.Length - 1) % resolutions.Length;
            var size = resolutions[resolution];
            GUILayout.Label($"{size.x} × {size.y}" + (mode == 1 ? "  ·  экран масштабирует изображение" : ""));
            if (GUILayout.Button("›", GUILayout.Width(50f))) resolution = (resolution + 1) % resolutions.Length;
            GUILayout.EndHorizontal();
            GUILayout.Label("Качество");
            quality = GUILayout.SelectionGrid(quality, qualityNames, qualityNames.Length);
            GUILayout.Label("Сглаживание MSAA");
            samples = GUILayout.SelectionGrid(samples, SampleNames, SampleNames.Length);
            sync = GUILayout.Toggle(sync, "Вертикальная синхронизация");
            GUILayout.Label(sync ? "Частота кадров синхронизирована с монитором" : "Ограничение FPS");
            var capRow = GUILayoutUtility.GetRect(1f, 24f, GUILayout.ExpandWidth(true));
            var capEnabled = GUI.enabled;
            GUI.enabled = capEnabled && !sync;
            cap = GUI.SelectionGrid(capRow, cap, CapNames, CapNames.Length);
            GUI.enabled = capEnabled;

            GUILayout.FlexibleSpace();
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Применить")) Apply(true);
                if (GUILayout.Button("Продолжить")) resume();
            }
            GUILayout.EndArea();
        }

        private void Apply(bool persist)
        {
            var size = resolutions[resolution];
            ApplyRuntime(size, Modes[mode], quality, Samples[samples], sync, Caps[cap]);

            if (!persist)
                return;
            PlayerPrefs.SetInt(Prefix + "mode", mode);
            PlayerPrefs.SetInt(Prefix + "width", size.x);
            PlayerPrefs.SetInt(Prefix + "height", size.y);
            PlayerPrefs.SetInt(Prefix + "quality", quality);
            PlayerPrefs.SetInt(Prefix + "msaa", samples);
            PlayerPrefs.SetInt(Prefix + "cap", cap);
            PlayerPrefs.SetInt(Prefix + "vsync", sync ? 1 : 0);
            PlayerPrefs.Save();
        }

        internal static void ApplyRuntime(Vector2Int size, FullScreenMode mode, int quality, int msaa, bool vsync, int cap)
        {
            QualitySettings.SetQualityLevel(quality, true);
            if (QualitySettings.renderPipeline is UniversalRenderPipelineAsset pipeline)
                pipeline.msaaSampleCount = msaa;
            QualitySettings.vSyncCount = vsync ? 1 : 0;
            Application.targetFrameRate = cap;
            if (!Application.isEditor)
                Screen.SetResolution(size.x, size.y, mode);
        }

        private static int ReadIndex(string key, int length, int fallback) =>
            Mathf.Clamp(PlayerPrefs.GetInt(Prefix + key, fallback), 0, length - 1);
    }
}
