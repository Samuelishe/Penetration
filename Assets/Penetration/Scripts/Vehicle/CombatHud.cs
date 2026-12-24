using Penetration.Combat;
using UnityEngine;
using UnityEngine.UIElements;

namespace Penetration.Vehicle
{
    [DefaultExecutionOrder(70), DisallowMultipleComponent]
    public sealed class CombatHud : MonoBehaviour
    {
        private static readonly string[] ModuleNames = { "Двигатель", "Левая гусеница", "Правая гусеница", "Орудие", "Поворот башни" };
        private ProvingGroundDriver driver;
        private PanelSettings panel;
        private VisualElement root, canvas, reloadBar, healthBar;
        private Label health, speed, moduleSummary, repair, weapon, feedback, target, hint, scope, dead;
        private Label[] modules, ammo;
        private float lastTextUpdate;

        private void Start()
        {
            driver = GetComponent<ProvingGroundDriver>();
            if (driver.Combat == null)
            {
                enabled = false;
                return;
            }
            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.sortingOrder = -10;
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("CombatHudTheme");
            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panel;
            root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.unityFontDefinition = FontDefinition.FromFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            var style = Resources.Load<StyleSheet>("R3Hud");
            if (style != null) root.styleSheets.Add(style);
            root.AddToClassList("combat-deck");
            root.style.left = root.style.top = root.style.right = root.style.bottom = 0;

            canvas = new VisualElement { pickingMode = PickingMode.Ignore };
            canvas.style.position = Position.Absolute;
            canvas.style.left = canvas.style.top = canvas.style.right = canvas.style.bottom = 0;
            canvas.generateVisualContent += Reticle;
            root.Add(canvas);

            var left = Pod(root, 14, 16, 204, false);
            health = Add(left, "", "combat-value");
            healthBar = Bar(left, new Color(.60f, .72f, .51f), 4);
            speed = Add(left, "", "combat-speed");
            moduleSummary = Add(left, "", "combat-caption");
            modules = new Label[ModuleNames.Length];
            for (var index = 0; index < modules.Length; index++)
                modules[index] = Add(left, "", "combat-module");

            var right = Pod(root, 14, 16, 216, true);
            Add(right, driver.Combat.Profile.MainWeapon.Label, "combat-caption");
            weapon = Add(right, "", "combat-value");
            reloadBar = Bar(right, new Color(.91f, .72f, .37f), 4);
            ammo = new Label[driver.Combat.Profile.MainWeapon.SlotCount];
            for (var index = 0; index < ammo.Length; index++)
                ammo[index] = Add(right, "", "combat-ammo");
            repair = Add(right, "", "combat-caption");

            target = CenterLabel(21, true, 270);
            scope = CenterLabel(61, true, 176);
            feedback = CenterLabel(100, true, 270);
            hint = CenterLabel(22, false, 280);
            dead = CenterLabel(155, true, 250);
        }

        private void LateUpdate()
        {
            if (root == null) return;
            root.style.visibility = driver.Paused || !driver.HasControl ? Visibility.Hidden : Visibility.Visible;
            if (driver.HasControl) canvas.MarkDirtyRepaint();
            var scale = Mathf.Clamp(Screen.height / 860f, 1f, 1.65f);
            if (!Mathf.Approximately(scale, panel.scale)) panel.scale = scale;
            if (Time.unscaledTime < lastTextUpdate) return;
            lastTextUpdate = Time.unscaledTime + .065f;

            var actor = driver.Combat;
            health.text = $"{actor.Damage.Health} / {actor.Damage.Maximum} HP";
            healthBar.style.width = Length.Percent(100f * actor.Damage.Health / actor.Damage.Maximum);
            speed.text = $"{driver.Vehicle.Body.linearVelocity.magnitude * 3.6f:F1} км/ч";
            var hasDamage = false;
            for (var index = 0; index < modules.Length; index++)
            {
                var id = (ModuleId)(index + 1);
                var condition = actor.Damage.Condition(id);
                if (condition == ModuleCondition.Sound)
                {
                    modules[index].style.display = DisplayStyle.None;
                    continue;
                }
                hasDamage = true;
                var text = condition == ModuleCondition.Disabled
                    ? $"отказ · {actor.Damage.Recovery(id):F1} с"
                    : "повреждён";
                modules[index].text = $"{ModuleNames[index]}: {text}";
                modules[index].style.display = DisplayStyle.Flex;
                modules[index].EnableInClassList("combat-alert", condition == ModuleCondition.Disabled);
                modules[index].EnableInClassList("combat-caution", condition == ModuleCondition.Damaged);
            }
            moduleSummary.text = hasDamage ? "Повреждения" : "Модули исправны";

            var state = actor.Weapon;
            weapon.text = actor.IsDestroyed ? "Уничтожен" : !actor.CanFire ? "Орудие отказало" :
                state.Reload > 0f ? $"Зарядка  {state.Reload:F1} с" : state.Remaining == 0 ? "Слот пуст" : "Готово";
            weapon.EnableInClassList("combat-ready", actor.CanFire && state.Loaded);
            reloadBar.style.width = Length.Percent(state.Reload <= 0f ? (state.Remaining > 0 ? 100 : 0) :
                100f * (1f - state.Reload / state.ReloadDuration));
            for (var index = 0; index < ammo.Length; index++)
            {
                ammo[index].text = $"{index + 1}   {actor.Profile.MainWeapon.Slot(index).Label}     {state.Count(index)} шт.";
                ammo[index].EnableInClassList("combat-ammo-selected", index == state.Selected);
            }
            repair.text = Time.time < actor.RepairedUntil ? "Модули отремонтированы" :
                actor.Damage.RepairRemaining > 0f ? $"4 · ремкомплект  {actor.Damage.RepairRemaining:F1} с" :
                "4 · ремкомплект готов";

            var observed = driver.ObservedTarget;
            target.text = observed == null ? "" : $"{observed.Label}   {observed.Damage.Health} / {observed.Damage.Maximum} HP";
            scope.text = driver.Orbit.IsScoped ? $"ОПТИКА  {driver.Orbit.ScopeMagnification:F1}×" : "";
            feedback.text = Time.time < actor.FeedbackUntil ? Result(actor.LastImpact, actor.LastZone)
                : driver.CoverBetweenGunAndTarget ? "Препятствие перед стволом" :
                actor.Mount.AtLimit ? "Цель за пределом наведения" : "";
            hint.text = driver.Range.AtServicePad && !driver.Range.ExerciseUsed ? "T · учебное повреждение" :
                "Колесо · оптика    R · сброс";
            dead.text = actor.IsDestroyed ? "Танк уничтожен  ·  R — сброс" : "";
            SetLabelVisibility(target);
            SetLabelVisibility(scope);
            SetLabelVisibility(feedback);
            SetLabelVisibility(dead);
        }

        private static void SetLabelVisibility(Label label) =>
            label.style.display = string.IsNullOrEmpty(label.text) ? DisplayStyle.None : DisplayStyle.Flex;

        private void Reticle(MeshGenerationContext context)
        {
            if (driver.Combat.IsDestroyed) return;
            var size = canvas.layout.size;
            if (size.x < 20f || size.y < 20f) return;
            var camera = driver.Orbit.Lens;
            var center = size * .5f;
            var paint = context.painter2D;
            var shade = new Color(.07f, .09f, .08f, .94f);
            var light = new Color(1f, .98f, .89f);
            var gold = new Color(1f, .76f, .29f);
            if (driver.Orbit.IsScoped)
            {
                var span = Mathf.Min(size.x, size.y) * .32f;
                paint.strokeColor = shade;
                paint.lineWidth = 3f;
                Circle(paint, center, span);
                paint.strokeColor = new Color(.78f, .75f, .63f, .85f);
                paint.lineWidth = 1f;
                Circle(paint, center, span);
                for (var index = 1; index <= 6; index++)
                {
                    var offset = span * index / 7;
                    var tick = index % 2 == 0 ? 8 : 4;
                    Stroke(paint, center + new Vector2(-offset, -tick), center + new Vector2(-offset, tick));
                    Stroke(paint, center + new Vector2(offset, -tick), center + new Vector2(offset, tick));
                }
            }

            paint.strokeColor = shade;
            paint.lineWidth = 5f;
            Cross(paint, center);
            paint.strokeColor = light;
            paint.lineWidth = 2f;
            Cross(paint, center);

            var view = camera.WorldToViewportPoint(driver.ActualMarker);
            var point = new Vector2(view.x * size.x, (1f - view.y) * size.y);
            if (view.z <= 0f) point = center + (center - point).normalized * size.y;
            var onScreen = view.z > .08f && point.x > 10 && point.x < size.x - 10 &&
                point.y > 10 && point.y < size.y - 10;
            point.x = Mathf.Clamp(point.x, 11f, size.x - 11f);
            point.y = Mathf.Clamp(point.y, 11f, size.y - 11f);

            paint.strokeColor = shade;
            paint.lineWidth = 4f;
            Diamond(paint, point);
            paint.strokeColor = gold;
            paint.lineWidth = 1.8f;
            Diamond(paint, point);
            if (!onScreen || driver.MarkerTravel <= 0f) return;
            var radius = driver.MarkerTravel * Mathf.Tan(driver.Combat.Weapon.Spread * Mathf.Deg2Rad);
            var basis = Quaternion.LookRotation(driver.Combat.Mount.Direction);
            var across = basis * Vector3.right * radius;
            var up = basis * Vector3.up * radius;
            var depth = Vector3.Dot(camera.transform.forward, driver.ActualMarker - camera.transform.position);
            if (depth <= radius + camera.nearClipPlane) return;
            paint.strokeColor = shade;
            paint.lineWidth = 3.2f;
            SpreadOutline(paint, camera, size, driver.ActualMarker, across, up);
            paint.strokeColor = gold;
            paint.lineWidth = 1.4f;
            SpreadOutline(paint, camera, size, driver.ActualMarker, across, up);
        }

        private static void Cross(Painter2D paint, Vector2 center)
        {
            Stroke(paint, center + Vector2.left * 21, center + Vector2.left * 6);
            Stroke(paint, center + Vector2.right * 21, center + Vector2.right * 6);
            Stroke(paint, center + Vector2.up * 21, center + Vector2.up * 6);
            Stroke(paint, center + Vector2.down * 21, center + Vector2.down * 6);
        }

        private static void Diamond(Painter2D paint, Vector2 center)
        {
            paint.BeginPath();
            paint.MoveTo(center + new Vector2(0f, -5f));
            paint.LineTo(center + new Vector2(5f, 0f));
            paint.LineTo(center + new Vector2(0f, 5f));
            paint.LineTo(center + new Vector2(-5f, 0f));
            paint.ClosePath();
            paint.Stroke();
        }

        private static void SpreadOutline(Painter2D paint, Camera camera, Vector2 size, Vector3 center,
            Vector3 across, Vector3 up)
        {
            paint.BeginPath();
            for (var index = 0; index < 32; index++)
            {
                var angle = index * (2f * Mathf.PI / 32);
                var edge = camera.WorldToViewportPoint(center + across * Mathf.Cos(angle) + up * Mathf.Sin(angle));
                var point = new Vector2(size.x * edge.x, size.y * (1f - edge.y));
                if (index == 0) paint.MoveTo(point);
                else paint.LineTo(point);
            }
            paint.ClosePath();
            paint.Stroke();
        }

        private static void Circle(Painter2D paint, Vector2 center, float radius)
        {
            paint.BeginPath();
            for (var index = 0; index < 40; index++)
            {
                var angle = index * Mathf.PI * 2f / 40f;
                var position = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                if (index == 0) paint.MoveTo(position);
                else paint.LineTo(position);
            }
            paint.ClosePath();
            paint.Stroke();
        }

        private static void Stroke(Painter2D paint, Vector2 first, Vector2 last)
        {
            paint.BeginPath();
            paint.MoveTo(first);
            paint.LineTo(last);
            paint.Stroke();
        }

        private static string Result(Impact hit, string zone) => hit.Outcome switch
        {
            HitOutcome.Penetration => $"+{hit.Damage} урона · {zone}" +
                (hit.Module == ModuleId.None ? "" : hit.ModuleState == ModuleCondition.Disabled ? " · отказ модуля" : " · модуль повреждён"),
            HitOutcome.Destroyed => "Цель уничтожена",
            HitOutcome.Ricochet => $"Рикошет · {zone}",
            HitOutcome.Blocked => $"Непробитие · {zone}",
            HitOutcome.OwnObstruction => "Ствол перекрыт корпусом",
            HitOutcome.MuzzleInCover => "Ствол в препятствии",
            HitOutcome.Terrain => "Попадание в препятствие",
            _ => "Промах"
        };

        private static VisualElement Pod(VisualElement parent, float shift, float bottom, float width, bool right)
        {
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList("combat-pod");
            element.style.position = Position.Absolute;
            if (right) element.style.right = shift;
            else element.style.left = shift;
            element.style.bottom = bottom;
            element.style.width = width;
            parent.Add(element);
            return element;
        }

        private static Label Add(VisualElement parent, string content, string css)
        {
            var label = new Label(content) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(css);
            parent.Add(label);
            return label;
        }

        private Label CenterLabel(float shift, bool top, float width)
        {
            var label = Add(root, "", "combat-hint");
            label.style.position = Position.Absolute;
            label.style.left = Length.Percent(50);
            label.style.marginLeft = -width / 2;
            label.style.width = width;
            if (top) label.style.top = shift;
            else label.style.bottom = shift;
            return label;
        }

        private static VisualElement Bar(VisualElement parent, Color fill, float height)
        {
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.height = height;
            track.style.marginBottom = 4;
            track.style.backgroundColor = new Color(.27f, .29f, .25f);
            var value = new VisualElement { pickingMode = PickingMode.Ignore };
            value.style.height = height;
            value.style.backgroundColor = fill;
            track.Add(value);
            parent.Add(track);
            return value;
        }

        private void OnDestroy()
        {
            if (panel != null) Destroy(panel);
        }
    }
}
