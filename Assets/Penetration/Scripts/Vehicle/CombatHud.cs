using Penetration.Combat;
using UnityEngine;
using UnityEngine.UIElements;

namespace Penetration.Vehicle
{
    [DefaultExecutionOrder(70), DisallowMultipleComponent]
    public sealed class CombatHud : MonoBehaviour
    {
        private ProvingGroundDriver driver;
        private PanelSettings panel;
        private VisualElement root, canvas, reloadBar, healthBar;
        private Label health, speed, moduleSummary, repair, weapon, feedback, hint, scope, dead;
        private Label crewSummary, fire, hitLog;
        private Label[] modules, ammo;
        private Label[] gunRows;
        private VisualElement[] gunReloads;
        private float lastTextUpdate;
        private BattleIndicators indicators;
        internal bool VisibleForSmoke { private get; set; }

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
            root.style.unityFontDefinition =
                FontDefinition.FromFont(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
            var style = Resources.Load<StyleSheet>("R3Hud");
            if (style != null) root.styleSheets.Add(style);
            root.AddToClassList("combat-deck");
            root.style.left = root.style.top = root.style.right = root.style.bottom = 0;

            canvas = new VisualElement { pickingMode = PickingMode.Ignore };
            canvas.style.position = Position.Absolute;
            canvas.style.left = canvas.style.top = canvas.style.right = canvas.style.bottom = 0;
            canvas.generateVisualContent += Reticle;
            var world = driver.Duel != null ? driver.Duel.World : driver.Range.World;
            indicators = new BattleIndicators(root, world, driver.Combat);
            root.Add(canvas);

            var left = Pod(root, 14, 16, 204, false);
            health = Add(left, "", "combat-value");
            healthBar = Bar(left, new Color(.60f, .72f, .51f), 4);
            speed = Add(left, "", "combat-speed");
            moduleSummary = Add(left, "", "combat-caption");
            modules = new Label[driver.Combat.Profile.Modules.Length];
            for (var index = 0; index < modules.Length; index++)
                modules[index] = Add(left, "", "combat-module");
            crewSummary = Add(left, "", "combat-module");
            crewSummary.style.whiteSpace = WhiteSpace.Normal;
            fire = Add(left, "", "combat-alert");

            var right = Pod(root, 14, 16, 216, true);
            if (driver.Combat.Installations.Count > 1)
            {
                gunRows = new Label[driver.Combat.Installations.Count];
                gunReloads = new VisualElement[gunRows.Length];
                Add(right, driver.Combat.Mount.Definition.Label, "combat-caption");
                for (var i = 0; i < gunRows.Length; i++)
                {
                    gunRows[i] = Add(right, "", "combat-ammo");
                    gunRows[i].style.whiteSpace = WhiteSpace.Normal;
                    gunReloads[i] = Bar(right, GunColor(i), 3);
                }
            }
            else
            {
                var definition = driver.Combat.Mount.Definition;
                Add(right, definition.Label, "combat-caption");
                weapon = Add(right, "", "combat-value");
                reloadBar = Bar(right, new Color(.91f, .72f, .37f), 4);
                ammo = new Label[definition.SlotCount];
                for (var index = 0; index < ammo.Length; index++)
                    ammo[index] = Add(right, "", "combat-ammo");
            }
            repair = Add(right, "", "combat-caption");

            scope = CenterLabel(21, true, gunRows == null ? 176 : 250);
            feedback = CenterLabel(100, true, 270);
            hint = CenterLabel(22, false, 280);
            dead = CenterLabel(155, true, 250);
            hitLog = CenterLabel(117, false, 440);
            hitLog.style.whiteSpace = WhiteSpace.Normal;
        }

        private void LateUpdate()
        {
            if (root == null) return;
            root.style.visibility = !VisibleForSmoke && (driver.Paused || !driver.HasControl)
                ? Visibility.Hidden : Visibility.Visible;
            if (driver.HasControl || VisibleForSmoke) canvas.MarkDirtyRepaint();
            var scale = Mathf.Clamp(Screen.height / 860f, 1f, 1.65f);
            if (!Mathf.Approximately(scale, panel.scale)) panel.scale = scale;
            indicators.Update(driver.Orbit.Lens, Screen.width / panel.scale, Screen.height / panel.scale, Time.deltaTime);
            if (Time.unscaledTime < lastTextUpdate) return;
            lastTextUpdate = Time.unscaledTime + .065f;

            var actor = driver.Combat;
            health.text = $"{actor.Damage.Health} / {actor.Damage.Maximum} HP";
            healthBar.style.width = Length.Percent(100f * actor.Damage.Health / actor.Damage.Maximum);
            speed.text = $"{driver.Vehicle.Body.linearVelocity.magnitude * 3.6f:F1} км/ч";
            var hasDamage = false;
            for (var index = 0; index < modules.Length; index++)
            {
                var spec = actor.Profile.Modules[index];
                var id = spec.Id;
                var condition = actor.Damage.Condition(id);
                if (condition == ModuleCondition.Sound)
                {
                    modules[index].style.display = DisplayStyle.None;
                    continue;
                }

                hasDamage = true;
                var text = condition == ModuleCondition.Critical
                    ? $"критически · {actor.Damage.Recovery(id):F1} с"
                    : "повреждён";
                modules[index].text = $"{spec.Label}: {text}";
                modules[index].style.display = DisplayStyle.Flex;
                modules[index].EnableInClassList("combat-alert", condition == ModuleCondition.Critical);
                modules[index].EnableInClassList("combat-caution", condition == ModuleCondition.Damaged);
            }

            moduleSummary.text = hasDamage ? "Повреждения" : "Модули исправны";
            crewSummary.text = "";
            for (var index = 0; index < actor.Profile.Crew.Length; index++)
            {
                var member = actor.Profile.Crew[index];
                var integrity = actor.Damage.CrewIntegrity(index);
                if (integrity < member.Integrity)
                    crewSummary.text += (crewSummary.text.Length > 0 ? "\n" : "") +
                        $"{member.Label} · {integrity:F0}/{member.Integrity:F0}";
            }
            if (crewSummary.text.Length == 0) crewSummary.text = "Экипаж в строю";
            else if (actor.Damage.HasCrew)
            {
                var effects = "";
                if (actor.Damage.CrewEfficiency(CrewRole.Driver) < 1f) effects = "управлению";
                if (actor.Damage.CrewEfficiency(CrewRole.Gunner) < 1f)
                    effects += effects.Length == 0 ? "наведению" : ", наведению";
                if (actor.Damage.CrewEfficiency(CrewRole.Loader) < 1f)
                    effects += effects.Length == 0 ? "заряжанию" : ", заряжанию";
                if (effects.Length > 0) crewSummary.text += "\nШтраф к " + effects;
            }
            fire.text = actor.Damage.FireRemaining > 0f
                ? $"Пожар · {actor.Damage.FireRemaining:F1} с" : "";

            if (gunRows != null) UpdateGuns(actor);
            else UpdateSingleGun(actor);

            repair.text = Time.time < actor.RepairedUntil ? "Модули отремонтированы" :
                actor.Damage.RepairRemaining > 0f ? $"4 · ремкомплект  {actor.Damage.RepairRemaining:F1} с" :
                "4 · ремкомплект готов";
            repair.text += "\n" + ExtinguisherText(actor);

            var selected = gunRows == null ? "" : $" · {actor.Mount.Label} (V)";
            scope.text = driver.Orbit.IsScoped ? $"ОПТИКА  {driver.Orbit.ScopeMagnification:F1}×{selected}" : "";
            feedback.text = Time.time < actor.FeedbackUntil
                ? actor.LastImpact.Victim == null ? Result(actor.LastImpact, actor.LastZone) :
                    actor.LastImpact.Victim.BattleVisible ? "" : "Попадание вслепую"
                : gunRows != null ? "" :
                    driver.CoverBetweenGunAndTarget ? "Препятствие перед стволом" :
                    actor.Mount.AtLimit ? "Цель за пределом наведения" : "";
            if (driver.Duel != null)
            {
                hint.text = "R · новый бой   H · попадания   Esc · пауза";
                dead.text = driver.Duel.Outcome switch
                {
                    DuelMatch.Result.Victory => "Победа  ·  R — новый бой",
                    DuelMatch.Result.Defeat => "Поражение  ·  R — новый бой",
                    DuelMatch.Result.Draw => "Ничья  ·  R — новый бой",
                    _ => ""
                };
            }
            else
            {
                hint.text = driver.Range.AtServicePad && !driver.Range.ExerciseUsed
                    ? "T · учебное повреждение"
                    : "R · сброс   H · попадания   Esc · пауза";
                dead.text = actor.IsDestroyed ? $"{Loss(actor)} · R — сброс" : "";
            }
            if (actor.IsDestroyed && driver.Duel != null) dead.text += "\n" + Loss(actor);
            CompleteTextUpdate(actor);
        }

        private void UpdateSingleGun(CombatVehicle actor)
        {
            var state = actor.Weapon;
            weapon.text = actor.IsDestroyed ? "Уничтожен" :
                !actor.Damage.HasCrew ? "Экипаж выбыл" :
                !actor.CanFire ? "Орудие отказало" :
                state.Reload > 0f ? $"Зарядка  {state.Reload:F1} с" :
                state.Remaining == 0 ? "Слот пуст" : "Готово";
            weapon.EnableInClassList("combat-ready", actor.CanFire && state.Loaded);
            reloadBar.style.width = Length.Percent(state.Reload <= 0f
                ? (state.Remaining > 0 ? 100 : 0)
                : 100f * (1f - state.Reload / state.ReloadDuration));
            for (var index = 0; index < ammo.Length; index++)
            {
                ammo[index].text =
                    $"{index + 1}   {actor.Mount.Definition.Slot(index).Label}     {state.Count(index)} шт.";
                ammo[index].EnableInClassList("combat-ammo-selected", index == state.Selected);
            }

        }

        private static Color GunColor(int index) => index == 0 ?
            new Color(1f, .64f, .23f) : new Color(.44f, .86f, .91f);

        private void UpdateGuns(CombatVehicle actor)
        {
            for (var i = 0; i < gunRows.Length; i++)
            {
                var gun = actor.Installations[i];
                var state = gun.State;
                var status = actor.IsDestroyed ? "отказ" : gun.Readiness switch
                {
                    GunReadiness.Ready => "готово",
                    GunReadiness.Aiming => "наводится",
                    GunReadiness.OutsideSector => "вне сектора",
                    GunReadiness.Reloading => $"зарядка {state.Reload:F1} с",
                    GunReadiness.Empty => "слот пуст",
                    GunReadiness.Obstructed => "ствол перекрыт",
                    _ => "отказ"
                };
                if (state.Reload > 0f && gun.Readiness != GunReadiness.Reloading)
                    status += $" · {state.Reload:F1} с";
                if (actor.Damage.Condition(gun.GunModule) == ModuleCondition.Damaged ||
                    actor.Damage.Condition(gun.TraverseModule) == ModuleCondition.Damaged)
                    status += " · повреждено";
                var list = "";
                for (var slot = 0; slot < gun.Definition.SlotCount; slot++)
                {
                    var selected = slot == state.Selected;
                    var entry = $"{slot + 1} {gun.Definition.Slot(slot).Label} {state.Count(slot)}";
                    list += (slot == 0 ? "" : "   ") + (selected ? $"[{entry}]" : entry);
                }
                gunRows[i].text = $"{gun.Label} · {status}\n{list}";
                gunRows[i].style.color = GunColor(i);
                gunReloads[i].style.width = Length.Percent(100f * (1f - state.Reload / state.ReloadDuration));
            }
        }

        private void CompleteTextUpdate(CombatVehicle actor)
        {
            hitLog.text = driver.HitLogEnabled
                ? HitLine("Получено", actor.LastReceivedImpact) + "\n" + HitLine("Выстрел", actor.LastImpact)
                : "";

            SetLabelVisibility(scope);
            SetLabelVisibility(feedback);
            SetLabelVisibility(dead);
            SetLabelVisibility(hitLog);
            SetLabelVisibility(fire);
        }

        private static string ExtinguisherText(CombatVehicle actor) =>
            actor.Damage.ExtinguisherRemaining > 0f ? $"5 · огнетушитель {actor.Damage.ExtinguisherRemaining:F1} с"
                : "5 · огнетушитель готов";

        private static string Loss(CombatVehicle actor) => actor.Damage.Cause switch
        {
            DestructionCause.Ammunition => "Детонация боеукладки",
            DestructionCause.Fire => "Танк сгорел",
            _ => "Танк уничтожен"
        };

        private static string HitLine(string label, Impact impact)
        {
            if (impact.Victim is { BattleVisible: false }) return label + " · попадание вслепую";
            if (string.IsNullOrWhiteSpace(impact.Ammunition)) return label + " · —";
            var detail = string.IsNullOrWhiteSpace(impact.Components) ? "" : $" · {impact.Components}";
            return $"{label} · {impact.Ammunition} · {Result(impact, impact.Armor)} · {impact.Damage} HP{detail}";
        }

        private static void SetLabelVisibility(Label label) =>
            label.style.display = string.IsNullOrEmpty(label.text) ? DisplayStyle.None : DisplayStyle.Flex;

        private void Reticle(MeshGenerationContext context)
        {
            if (driver.Combat.IsDestroyed || driver.BattleEnded) return;
            var size = canvas.layout.size;
            if (size.x < 20f || size.y < 20f) return;
            var camera = driver.Orbit.Lens;
            var center = size * .5f;
            var paint = context.painter2D;
            var shade = new Color(.07f, .09f, .08f, .94f);
            var light = new Color(1f, .98f, .89f);
            var gold = new Color(1f, .76f, .29f);
            paint.strokeColor = shade;
            paint.lineWidth = 5f;
            Cross(paint, center);
            paint.strokeColor = light;
            paint.lineWidth = 2f;
            Cross(paint, center);

            if (gunRows == null) DrawGun(paint, camera, size, driver.AimSpread, shade, gold);
            else
            {
                for (var i = 0; i < driver.Combat.Installations.Count; i++)
                {
                    var gun = driver.Combat.Installations[i];
                    if (gun.Group != ArmamentGroup.Main) continue;
                    var color = GunColor(i);
                    if (gun.Readiness != GunReadiness.Ready)
                        color = Color.Lerp(new Color(.73f, .73f, .71f), color, .32f);
                    DrawGun(paint, camera, size, gun.AimSpread, shade, color);
                }
            }
        }

        private static void DrawGun(Painter2D paint, Camera camera, Vector2 size, ShotSpread spread, Color shade,
            Color color)
        {
            if (spread.Direction.sqrMagnitude == 0f) return;
            var center = size * .5f;
            var view = camera.WorldToViewportPoint(spread.Center);
            var point = new Vector2(view.x * size.x, (1f - view.y) * size.y);
            if (view.z <= 0f) point = center + (center - point).normalized * size.y;
            var onScreen = view.z > .08f && point.x >= 0 && point.x <= size.x &&
                           point.y >= 0 && point.y <= size.y;
            point.x = Mathf.Clamp(point.x, 11f, size.x - 11f);
            point.y = Mathf.Clamp(point.y, 11f, size.y - 11f);

            paint.strokeColor = shade;
            paint.lineWidth = 4f;
            Diamond(paint, point);
            paint.strokeColor = color;
            paint.lineWidth = 1.8f;
            Diamond(paint, point);
            if (!onScreen || spread.Radius <= 0f) return;
            var depth = Vector3.Dot(camera.transform.forward, spread.Center - camera.transform.position);
            if (depth <= spread.Radius + camera.nearClipPlane) return;
            paint.strokeColor = shade;
            paint.lineWidth = 3.2f;
            SpreadOutline(paint, camera, size, spread);
            paint.strokeColor = color;
            paint.lineWidth = 1.4f;
            SpreadOutline(paint, camera, size, spread);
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

        private static void SpreadOutline(Painter2D paint, Camera camera, Vector2 size, ShotSpread spread)
        {
            const int segments = 64;
            // Стороны полигона описаны вокруг диска, поэтому граница HUD включает весь разброс.
            var scale = 1f / Mathf.Cos(Mathf.PI / segments);
            paint.BeginPath();
            for (var index = 0; index < segments; index++)
            {
                var angle = index * (2f * Mathf.PI / segments);
                var offset = scale * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var edge = camera.WorldToViewportPoint(spread.Point(offset));
                var point = new Vector2(size.x * edge.x, size.y * (1f - edge.y));
                if (index == 0) paint.MoveTo(point);
                else paint.LineTo(point);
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
                                      (hit.Module == ModuleId.None ? "" :
                                          hit.ModuleState == ModuleCondition.Critical ? " · отказ модуля" :
                                          " · модуль повреждён"),
            HitOutcome.Destroyed => "Цель уничтожена",
            HitOutcome.Ricochet => $"Рикошет · {zone}",
            HitOutcome.Blocked => $"Непробитие · {zone}",
            HitOutcome.ExternalModule => $"Внешний модуль · {zone}",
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
            indicators?.Dispose();
            if (panel != null) Destroy(panel);
        }
    }
}
