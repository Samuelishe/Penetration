using System;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Penetration.Vehicle
{
    internal static class VehicleSelection
    {
        internal static bool PlayerMarkI, OpponentMarkI;
        internal static int PlayerPaint, OpponentPaint;
        private static readonly string[] EarlyBritishPaints = { "Защитная", "Серая", "Трёхцветная" };
        private static readonly string[] RenaultPaints = { "Оливковая", "Двухцветная", "Трёхцветная" };

        internal static string[] PaintNames(bool second) => second ? EarlyBritishPaints : RenaultPaints;

        internal static CombatVehicle Spawn(CombatVehicle current, CombatVehicle alternative, bool useAlternative,
            int paint, bool stationary = false)
        {
            if (useAlternative && alternative != null)
            {
                var source = current.transform;
                var copy = UnityEngine.Object.Instantiate(alternative, source.position, source.rotation, source.parent);
                current.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(current.gameObject);
                current = copy;
            }

            if (stationary)
            {
                current.GetComponent<TrackedVehicle>().enabled = false;
                var body = current.GetComponent<Rigidbody>();
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.isKinematic = true;
            }
            Paint(current, paint);
            return current;
        }

        internal static void Paint(CombatVehicle actor, int index)
        {
            if (actor.TryGetComponent<TrackedVehicleVisuals>(out var visuals)) visuals.SelectPaint(index);
            if (actor.TryGetComponent<RenaultFTVisuals>(out var renault)) renault.SelectPaint(index);
        }

        internal static void ResetTracks(CombatVehicle actor)
        {
            if (actor.TryGetComponent<TrackedVehicleVisuals>(out var visuals)) visuals.ResetMotion();
            if (actor.TryGetComponent<RenaultFTVisuals>(out var renault)) renault.ResetMotion();
        }
    }

    public static class GameModes
    {
        internal const string Menu = "MainMenu";
        internal const string Armor = "ArmorViewer";

        internal static AsyncOperation Load(string scene)
        {
            Time.timeScale = 1f;
            return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
        }

        internal static string RequestedScene(string[] arguments)
        {
            foreach (var argument in arguments)
                switch (argument)
                {
                    case "-penetration-range":
                    case "-penetration-smoke":
                    case "-penetration-vehicle-smoke":
                    case "-penetration-combat-smoke":
                    case "-penetration-impact-review":
                        return DuelMatch.RangeScene;
                    case "-penetration-duel-smoke":
                        return DuelMatch.BattleScene;
                }
            return null;
        }

        public static void WhenLoaded(string scene, Action run)
        {
            if (SceneManager.GetActiveScene().name == scene)
            {
                run();
                return;
            }
            SceneManager.sceneLoaded += OnLoad;

            void OnLoad(Scene loaded, LoadSceneMode mode)
            {
                if (loaded.name != scene) return;
                SceneManager.sceneLoaded -= OnLoad;
                run();
            }
        }
    }

    public sealed class GameMenu : MonoBehaviour
    {
        [SerializeField] private TankCombatProfile renault, markI;
        [SerializeField] private TrackedVehicleProfile renaultPhysics, markIPhysics;

        private ProvingGroundGraphics graphics;
        private string nickname;
        private bool settings;
        private bool loading;

        public void ConfigureCatalog(TankCombatProfile first, TrackedVehicleProfile firstMobility,
            TankCombatProfile second, TrackedVehicleProfile secondMobility)
        {
            renault = first;
            renaultPhysics = firstMobility;
            markI = second;
            markIPhysics = secondMobility;
        }

        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            nickname = PlayerNickname.Load();
            var requested = GameModes.RequestedScene(Environment.GetCommandLineArgs());
            if (requested != null)
                Open(requested);
            else
                graphics = new ProvingGroundGraphics();
        }

        private void Update()
        {
            if (!loading && settings && Keyboard.current?.escapeKey.wasPressedThisFrame == true) settings = false;
        }

        internal void Open(string scene)
        {
            if (loading) return;
            loading = true;
            GameModes.Load(scene);
        }

        internal void ShowSettings() => settings = true;

        private void OnGUI()
        {
            var saved = ModeTheme.Begin(out var width, out var height);
            ModeTheme.Fill(new Rect(0f, 0f, width, height), ModeTheme.Background);
            if (loading)
                GUI.Label(new Rect(0f, height * .5f - 20f, width, 40f), "Загрузка…", ModeTheme.Center);
            else if (settings && graphics != null)
                graphics.Draw(width, height, () => settings = false);
            else
                DrawHome(width, height);
            GUI.matrix = saved;
        }

        private void DrawHome(float width, float height)
        {
            var x = (width - 460f) * .5f;
            var y = (height - 488f) * .5f;
            ModeTheme.Fill(new Rect(x, y, 460f, 488f), ModeTheme.Panel);
            ModeTheme.Fill(new Rect(x, y, 460f, 3f), ModeTheme.Accent);
            GUI.Label(new Rect(x + 31f, y + 24f, 398f, 57f), Application.productName, ModeTheme.Title);
            GUI.Label(new Rect(x + 34f, y + 80f, 46f, 25f), "Ник", ModeTheme.Secondary);
            GUI.SetNextControlName("PlayerNick");
            nickname = GUI.TextField(new Rect(x + 80f, y + 79f, 234f, 25f), nickname, PlayerNickname.MaxLength);
            var submit = Event.current.type == EventType.KeyDown &&
                Event.current.keyCode is KeyCode.Return or KeyCode.KeypadEnter &&
                GUI.GetNameOfFocusedControl() == "PlayerNick";
            if (GUI.Button(new Rect(x + 322f, y + 79f, 104f, 25f), "Сохранить", ModeTheme.Button) || submit)
            {
                nickname = PlayerNickname.Save(nickname);
                GUI.FocusControl(null);
                if (submit) Event.current.Use();
            }
            VehicleRow(new Rect(x + 34f, y + 120f, 392f, 28f), "Игрок", ref VehicleSelection.PlayerMarkI,
                ref VehicleSelection.PlayerPaint);
            VehicleRow(new Rect(x + 34f, y + 166f, 392f, 28f), "Бот в дуэли", ref VehicleSelection.OpponentMarkI,
                ref VehicleSelection.OpponentPaint);
            var row = new Rect(x + 34f, y + 225f, 392f, 43f);
            if (GUI.Button(row, "Полигон", ModeTheme.Button)) OpenBattle(DuelMatch.RangeScene);
            row.y += 52f;
            if (GUI.Button(row, "Дуэль", ModeTheme.Button)) OpenBattle(DuelMatch.BattleScene);
            row.y += 52f;
            if (GUI.Button(row, "Просмотр брони", ModeTheme.Button)) Open(GameModes.Armor);
            row.y += 65f;
            row.width = 190f;
            if (GUI.Button(row, "Настройки", ModeTheme.Button)) ShowSettings();
            row.x += 202f;
            if (GUI.Button(row, "Выход", ModeTheme.Button)) Application.Quit();
            GUI.Label(new Rect(x + 34f, y + 447f, 392f, 20f), Application.version, ModeTheme.Secondary);
        }

        private void VehicleRow(Rect row, string label, ref bool second, ref int paint)
        {
            GUI.Label(new Rect(row.x, row.y, 90f, 28f), label, ModeTheme.Secondary);
            var selection = new Rect(row.x + 91f, row.y, 153f, 28f);
            var combat = second ? markI : renault;
            var mobility = second ? markIPhysics : renaultPhysics;
            var massClass = combat.MassThresholds.Classify(mobility.Mass);
            var icon = MassClassIcon.Get(massClass);
            if (GUI.Button(selection, new GUIContent(combat.ModelName, icon), ModeTheme.Button))
            {
                second = !second;
                paint = 0;
            }
            var finish = VehicleSelection.PaintNames(second);
            if (GUI.Button(new Rect(row.x + 252f, row.y, 140f, 28f), finish[paint], ModeTheme.Button))
                paint = (paint + 1) % finish.Length;
            var role = combat.Role switch
            {
                VehicleRole.AntiTankSupport => "Противотанковая поддержка",
                VehicleRole.Maneuver => "Манёвренный боец",
                _ => "Боец первой линии"
            };
            GUI.Label(new Rect(selection.x, selection.yMax, 252f, 20f), role, ModeTheme.Secondary);
        }

        private void OpenBattle(string scene)
        {
            nickname = PlayerNickname.Save(nickname);
            Open(scene);
        }
    }

    internal static class MassClassIcon
    {
        private static readonly Texture2D[] Icons = new Texture2D[3];

        internal static Texture2D Get(VehicleMassClass massClass)
        {
            var index = (int)massClass;
            if (Icons[index] != null) return Icons[index];
            var icon = new Texture2D(20, 16, TextureFormat.RGBA32, false);
            icon.SetPixels(new Color[20 * 16]);
            var color = new Color(.88f, .83f, .67f);
            for (var y = 4; y < 12; y++)
            for (var x = 3; x < 17; x++)
            {
                var border = (y == 4 || y == 11) && x is > 3 and < 16 || x is 3 or 16 && y is > 4 and < 11;
                var bars = y is > 5 and < 10 && (x is 9 or 10 ||
                    index >= 1 && x is 6 or 7 || index >= 2 && x is 12 or 13);
                if (border || bars) icon.SetPixel(x, y, color);
            }
            icon.Apply(false, true);
            Icons[index] = icon;
            return icon;
        }
    }

    internal static class ModeTheme
    {
        internal static readonly Color Background = new(.055f, .079f, .073f);
        internal static readonly Color Panel = new(.105f, .147f, .128f);
        internal static readonly Color Accent = new(.81f, .64f, .39f);
        private static readonly Color Paper = new(.93f, .93f, .85f);
        private static readonly Color Muted = new(.73f, .77f, .68f);
        private static GUIStyle title, secondary, center, button;
        private static Texture2D normal, hover, active;

        internal static GUIStyle Title => title ??= Label(43, Paper, FontStyle.Bold);
        internal static GUIStyle Secondary => secondary ??= Label(13, Muted);
        internal static GUIStyle Center => center ??= new GUIStyle(Label(16, Paper)) { alignment = TextAnchor.MiddleCenter };
        internal static GUIStyle Button => button ??= CreateButton();

        internal static Matrix4x4 Begin(out float width, out float height)
        {
            var old = GUI.matrix;
            var scale = Mathf.Min(Screen.width / 900f, Screen.height / 540f, 1.6f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f)) * old;
            width = Screen.width / scale;
            height = Screen.height / scale;
            return old;
        }

        internal static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        internal static GUIStyle Label(int size, Color color, FontStyle weight = FontStyle.Normal) =>
            new(GUI.skin.label) { fontSize = size, fontStyle = weight, normal = { textColor = color } };

        private static GUIStyle CreateButton()
        {
            normal = Pixel(new Color(.16f, .23f, .19f));
            hover = Pixel(new Color(.24f, .33f, .26f));
            active = Pixel(new Color(.33f, .38f, .25f));
            return new GUIStyle(GUI.skin.button)
            {
                fontSize = 17,
                fontStyle = FontStyle.Bold,
                border = new RectOffset(),
                normal = { background = normal, textColor = Paper },
                hover = { background = hover, textColor = Color.white },
                active = { background = active, textColor = Color.white },
                onNormal = { background = active, textColor = Color.white },
                onHover = { background = active, textColor = Color.white },
                onActive = { background = active, textColor = Color.white },
                onFocused = { background = active, textColor = Color.white }
            };
        }

        private static Texture2D Pixel(Color color)
        {
            var texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
