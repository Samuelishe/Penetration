using System;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Penetration.Vehicle
{
    public sealed class ArmorViewer : MonoBehaviour
    {
        private static readonly string[] Views = { "Пробитие", "Модули", "Экипаж" };
        [Serializable]
        private struct VehicleEntry
        {
            public string Name;
            public GameObject Prefab;
            public TankCombatProfile Profile;
            public WeaponDefinition[] Weapons;

            public int WeaponCount => Weapons != null && Weapons.Length > 0 ? Weapons.Length : 1;
            public WeaponDefinition WeaponAt(int index) => Weapons != null && Weapons.Length > 0
                ? Weapons[index] : Profile.MainWeapon;
        }

        [SerializeField] private VehicleEntry[] vehicles;
        private ArmorRaster raster;
        private CombatVehicle target;
        private int shooterIndex, targetIndex, weaponIndex, roundIndex;
        private float yaw = 207f, pitch = 17f, nextRefresh;
        private bool projectionDirty = true, colorsDirty = true, dragging, leaving;
        private Vector2 pointer = new(-1f, -1f);
        private Vector2 sampledPointer = new(-2f, -2f);
        private Vector2 componentPointer = new(-2f, -2f);
        private Vector2 pinnedPointer, scroll;
        private bool pinned;
        private ArmorViewMode mode;
        private DamageContact? component;
        private ArmorRaster.Inspection inspection;
        private GUIStyle heading, body;

        internal CombatVehicle Target => target;
        internal Ammunition Round => vehicles[shooterIndex].WeaponAt(weaponIndex).Slot(roundIndex);
        internal Texture2D CollisionImage => raster.Image;
        internal ArmorRaster.Inspection Inspect(Vector2 viewport) =>
            raster.Inspect(viewport, Round.Penetration, target.Layout, Round);
        internal System.Collections.Generic.IReadOnlyList<DamageContact> ShotComponents => raster.Components;

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) dragging = false;
        }

        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            raster = new ArmorRaster();
            SetTarget(0);
            Refresh();
        }

        private void Update()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) OpenMenu();
            if (!leaving && raster != null) Refresh();
        }

        private void Refresh()
        {
            if (projectionDirty && Time.unscaledTime >= nextRefresh)
            {
                raster.Project(target.Armor, Quaternion.Euler(pitch, yaw, 0f));
                projectionDirty = false;
                colorsDirty = true;
                nextRefresh = Time.unscaledTime + .085f;
            }
            if (colorsDirty)
            {
                raster.Shade(Round.Penetration, mode, target.Layout);
                colorsDirty = false;
                sampledPointer = new Vector2(-2f, -2f);
                componentPointer = sampledPointer;
            }
            var cursor = pinned ? pinnedPointer : pointer;
            if ((sampledPointer - cursor).sqrMagnitude > .000003f)
            {
                sampledPointer = cursor;
                inspection = cursor.x < 0f ? default : Inspect(cursor);
            }
            if ((componentPointer - pointer).sqrMagnitude <= .000003f) return;
            componentPointer = pointer;
            component = mode != ArmorViewMode.Armor && pointer.x >= 0f
                ? raster.InspectComponent(pointer, target.Layout, mode == ArmorViewMode.Crew) : null;
        }

        private void SetTarget(int index)
        {
            if (target != null)
            {
                target.gameObject.SetActive(false);
                Destroy(target.gameObject);
            }
            targetIndex = index;
            pinned = false;
            var entry = vehicles[index];
            var staging = new GameObject("Armor target setup");
            staging.SetActive(false);
            var copy = Instantiate(entry.Prefab, staging.transform, false);
            copy.name = entry.Name;
            if (copy.TryGetComponent<TrackedVehicle>(out var tracks)) tracks.enabled = false;
            if (copy.TryGetComponent<RenaultFTVisuals>(out var visuals)) visuals.enabled = false;
            if (copy.TryGetComponent<Rigidbody>(out var rigidbody))
            {
                rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rigidbody.isKinematic = true;
            }
            foreach (var collider in copy.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            if (!copy.TryGetComponent(out target))
            {
                var mount = copy.AddComponent<GunMount>();
                var parts = copy.GetComponentsInChildren<Transform>(true);
                mount.Configure(Array.Find(parts, item => item.name == "Turret_Yaw"),
                    Array.Find(parts, item => item.name == "Gun_Pitch_SA18"),
                    Array.Find(parts, item => item.name == "Muzzle"));
                target = copy.AddComponent<CombatVehicle>();
                target.Configure(entry.Profile, mount, entry.Name);
            }
            copy.transform.SetParent(transform, false);
            Destroy(staging);
            projectionDirty = true;
            nextRefresh = 0f;
        }

        internal void Rotate(float degreesYaw, float degreesPitch)
        {
            yaw = Mathf.Repeat(yaw + degreesYaw, 360f);
            pitch = Mathf.Clamp(pitch + degreesPitch, -78f, 78f);
            projectionDirty = true;
        }

        internal void SelectRound(int index)
        {
            roundIndex = index;
            colorsDirty = true;
        }

        internal void SelectView(ArmorViewMode view)
        {
            mode = view;
            colorsDirty = true;
            scroll = default;
        }

        internal void OpenMenu()
        {
            if (leaving) return;
            leaving = true;
            GameModes.Load(GameModes.Menu);
        }

        private void OnDestroy() => raster?.Dispose();

        private void OnGUI()
        {
            var saved = ModeTheme.Begin(out var width, out var height);
            ModeTheme.Fill(new Rect(0f, 0f, width, height), ModeTheme.Background);
            heading ??= ModeTheme.Label(24, new Color(.95f, .94f, .84f), FontStyle.Bold);
            body ??= new GUIStyle(ModeTheme.Label(15, new Color(.93f, .93f, .85f))) { wordWrap = true };
            GUI.Label(new Rect(24f, 16f, width - 213f, 36f), "Просмотр брони", heading);
            if (GUI.Button(new Rect(width - 176f, 16f, 152f, 34f), "В меню", ModeTheme.Button)) OpenMenu();
            if (raster != null && !leaving)
            {
                var model = new Rect(24f, 62f, width - 326f, height - 86f);
                DrawModel(model);
                DrawControls(new Rect(model.xMax + 12f, 62f, 266f, model.height));
            }
            GUI.matrix = saved;
        }

        private void DrawModel(Rect panel)
        {
            ModeTheme.Fill(panel, ModeTheme.Panel);
            var tabs = new Rect(panel.x + 16f, panel.y + 11f, panel.width - 32f, 28f);
            var index = GUI.SelectionGrid(tabs, (int)mode, Views, Views.Length, ModeTheme.Button);
            if (index != (int)mode) SelectView((ArmorViewMode)index);
            var image = new Rect(panel.x + 10f, panel.y + 47f, panel.width - 20f, panel.height - 108f);
            var ratio = ArmorRaster.Width / (float)ArmorRaster.Height;
            var size = Mathf.Min(image.width, image.height * ratio);
            var picture = new Rect(image.center.x - size * .5f, image.center.y - size / ratio * .5f, size, size / ratio);
            GUI.DrawTexture(picture, raster.Image);
            HandleOrbit(picture);
            if (pinned)
            {
                var point = new Vector2(picture.x + picture.width * pinnedPointer.x,
                    picture.y + picture.height * (1f - pinnedPointer.y));
                ModeTheme.Fill(new Rect(point.x - 6f, point.y - 1f, 12f, 2f), ModeTheme.Accent);
                ModeTheme.Fill(new Rect(point.x - 1f, point.y - 6f, 2f, 12f), ModeTheme.Accent);
            }

            if (mode != ArmorViewMode.Armor)
            {
                GUI.Label(new Rect(panel.x + 15f, panel.yMax - 38f, panel.width - 30f, 22f),
                    mode == ArmorViewMode.Modules ? "Игровые объёмы внутренних модулей" : "Игровые позиции экипажа",
                    ModeTheme.Secondary);
                return;
            }
            var legend = new Rect(panel.x + 14f, panel.yMax - 47f, panel.width * .29f, 18f);
            Legend(ref legend, ArmorRaster.Penetration, "Пробитие");
            Legend(ref legend, ArmorRaster.Marginal, "Запас ±5 мм");
            Legend(ref legend, ArmorRaster.Blocked, "Непробитие");
            legend.x = panel.x + 14f;
            legend.y += 21f;
            Legend(ref legend, ArmorRaster.Ricochet, "Рикошет");
            Legend(ref legend, ArmorRaster.External, "Внешний слой");
        }

        private void HandleOrbit(Rect picture)
        {
            var input = Event.current;
            var position = input.mousePosition;
            var over = picture.Contains(position);
            pointer = over
                ? new Vector2((position.x - picture.x) / picture.width, 1f - (position.y - picture.y) / picture.height)
                : new Vector2(-1f, -1f);
            if (input.type == EventType.MouseDown && input.button == 1 && over)
            {
                pinned = !pinned;
                pinnedPointer = pointer;
                scroll = default;
                sampledPointer = new Vector2(-2f, -2f);
                input.Use();
                return;
            }
            if (input.type == EventType.MouseDown && input.button == 0 && over)
            {
                dragging = true;
                input.Use();
            }
            else if (input.type == EventType.MouseDrag && dragging)
            {
                Rotate(input.delta.x * .45f, input.delta.y * .45f);
                input.Use();
            }
            else if (input.rawType == EventType.MouseUp && dragging)
            {
                dragging = false;
                if (input.type == EventType.MouseUp) input.Use();
            }
        }

        private void DrawControls(Rect panel)
        {
            ModeTheme.Fill(panel, ModeTheme.Panel);
            GUILayout.BeginArea(new Rect(panel.x + 13f, panel.y + 9f, panel.width - 26f, panel.height - 18f));
            var shooter = Cycle("Стрелок", vehicles[shooterIndex].Name, shooterIndex, vehicles.Length);
            if (shooter != shooterIndex)
            {
                shooterIndex = shooter;
                weaponIndex = 0;
                SelectRound(0);
            }
            var destination = Cycle("Цель", vehicles[targetIndex].Name, targetIndex, vehicles.Length);
            if (destination != targetIndex) SetTarget(destination);
            var entry = vehicles[shooterIndex];
            var weapon = entry.WeaponAt(weaponIndex);
            var next = Cycle("Орудие", weapon.Label, weaponIndex, entry.WeaponCount);
            if (next != weaponIndex)
            {
                weaponIndex = next;
                weapon = entry.WeaponAt(next);
                SelectRound(0);
            }
            next = Cycle("Снаряд", $"{Round.Label} · {Round.Penetration:F0} мм", roundIndex, weapon.SlotCount);
            if (next != roundIndex) SelectRound(next);
            GUILayout.Space(14f);
            scroll = GUILayout.BeginScrollView(scroll, false, false);
            DrawInspection();
            GUILayout.EndScrollView();
            GUILayout.Label("ЛКМ · вращение\nПКМ · закрепить попадание", ModeTheme.Secondary);
            GUILayout.EndArea();
        }

        private static int Cycle(string label, string value, int index, int count)
        {
            GUILayout.Label(label, ModeTheme.Secondary);
            var oldEnabled = GUI.enabled;
            GUILayout.BeginHorizontal();
            GUI.enabled = oldEnabled && count > 1;
            if (GUILayout.Button("‹", ModeTheme.Button, GUILayout.Width(28f))) index = (index + count - 1) % count;
            GUI.enabled = oldEnabled;
            GUILayout.Label(value, ModeTheme.Center);
            GUI.enabled = oldEnabled && count > 1;
            if (GUILayout.Button("›", ModeTheme.Button, GUILayout.Width(28f))) index = (index + 1) % count;
            GUI.enabled = oldEnabled;
            GUILayout.EndHorizontal();
            return index;
        }

        private void DrawInspection()
        {
            if (component is { } hit)
            {
                GUILayout.Label(target.Layout.Label(hit), body);
                if (hit.Crew)
                {
                    var spec = target.Profile.Crew[hit.Index];
                    GUILayout.Label($"{spec.Purpose}\nМакс. прочность {spec.Integrity:F0}", body);
                }
                else
                {
                    var spec = target.Profile.Modules[hit.Index];
                    GUILayout.Label($"{spec.Purpose}\nМакс. прочность {spec.Integrity:F0}", body);
                }
                if (!pinned) return;
                GUILayout.Space(7f);
            }
            if (inspection.Plate == null)
            {
                GUILayout.Label("Выберите точку на модели", body);
                return;
            }
            GUILayout.Label(inspection.Plate.Label, body);
            GUILayout.Label($"{inspection.Plate.Millimeters:F0} мм → {inspection.Effective:F1} мм\n" +
                $"Угол к нормали {Mathf.Acos(inspection.Facing) * Mathf.Rad2Deg:F0}°", body);
            if (inspection.Spent > .01f) GUILayout.Label($"Внешние слои −{inspection.Spent:F1} мм", body);
            GUILayout.Label(inspection.Outcome switch
            {
                HitOutcome.Ricochet => "Рикошет",
                HitOutcome.ExternalModule => $"Внешний модуль · 0 HP\nОстаток {inspection.Margin:F1} мм",
                HitOutcome.Penetration => $"Пробитие · запас {inspection.Margin:F1} мм",
                _ => $"Непробитие · не хватает {-inspection.Margin:F1} мм"
            }, body);
            if (!pinned) return;
            GUILayout.Space(7f);
            foreach (var stage in raster.Stages)
                GUILayout.Label($"{stage.Plate.Label} · " + (stage.Outcome == HitOutcome.ExternalModule
                    ? $"остаток {stage.Margin:F1} мм" : stage.Outcome == HitOutcome.Penetration
                        ? "пробитие" : stage.Outcome == HitOutcome.Ricochet ? "рикошет" : "остановил снаряд"),
                    ModeTheme.Secondary);
            foreach (var affected in raster.Components)
                GUILayout.Label($"{target.Layout.Label(affected)} · −{(affected.Crew ? Round.CrewDamage : Round.ModuleDamage):F0}",
                    ModeTheme.Secondary);
        }

        private static void Legend(ref Rect row, Color color, string label)
        {
            ModeTheme.Fill(new Rect(row.x, row.y + 4f, 9f, 9f), color);
            GUI.Label(new Rect(row.x + 14f, row.y, row.width - 14f, row.height), label, ModeTheme.Secondary);
            row.x += row.width;
        }
    }
}
