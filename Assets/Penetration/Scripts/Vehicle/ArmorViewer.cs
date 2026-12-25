using System;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Penetration.Vehicle
{
    public sealed class ArmorViewer : MonoBehaviour
    {
        private static readonly string[] Views = { "Пробитие", "Модули", "Экипаж", "Окраска" };
        [Serializable]
        private struct VehicleEntry
        {
            public string Name;
            public GameObject Prefab;
            public TankCombatProfile Profile;
        }

        [SerializeField] private VehicleEntry[] vehicles;
        private GunMount[][] mounts;
        private ArmorRaster raster;
        private CombatVehicle target;
        private int shooterIndex, targetIndex, weaponIndex, roundIndex, paintIndex;
        private float yaw = 207f, pitch = 17f, nextRefresh;
        private bool projectionDirty = true, colorsDirty = true, dragging, leaving;
        private Vector2 pointer = new(-1f, -1f);
        private Vector2 sampledPointer = new(-2f, -2f);
        private Vector2 componentPointer = new(-2f, -2f);
        private Vector2 pinnedPointer, scroll;
        private bool pinned, paintView;
        private Camera previewCamera;
        private RenderTexture previewImage;
        private Bounds previewBounds;
        private ArmorViewMode mode;
        private DamageContact? component;
        private ArmorRaster.Inspection inspection;
        private GUIStyle heading, body;

        internal CombatVehicle Target => target;
        internal Ammunition Round => SelectedWeapon.Slot(roundIndex);
        internal WeaponDefinition SelectedWeapon => mounts[shooterIndex].Length > 0 ?
            mounts[shooterIndex][weaponIndex].ConfiguredWeapon : vehicles[shooterIndex].Profile.MainWeapon;
        internal Texture2D CollisionImage => raster.Image;
        internal ArmorRaster.Inspection Inspect(Vector2 viewport) =>
            raster.Inspect(viewport, Round.Penetration, target.Layout, Round);
        internal System.Collections.Generic.IReadOnlyList<DamageContact> ShotComponents => raster.Components;

        public void ConfigureAlternate(GameObject prefab, TankCombatProfile profile)
        {
            Array.Resize(ref vehicles, 2);
            vehicles[1] = new VehicleEntry { Name = profile.ModelName, Prefab = prefab, Profile = profile };
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) dragging = false;
        }

        private void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            mounts = Array.ConvertAll(vehicles, entry => entry.Prefab.GetComponentsInChildren<GunMount>());
            shooterIndex = VehicleSelection.PlayerMarkI && vehicles.Length > 1 ? 1 : 0;
            raster = new ArmorRaster();
            SetTarget(shooterIndex);
            Refresh();
        }

        private void Update()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) OpenMenu();
            if (leaving || raster == null) return;
            if (paintView) PlacePreview();
            else Refresh();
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

        internal void SetTarget(int index)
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
            if (copy.TryGetComponent<TrackedVehicleVisuals>(out var alternateVisuals)) alternateVisuals.enabled = false;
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
            paintIndex = index == shooterIndex ? VehicleSelection.PlayerPaint : 0;
            VehicleSelection.Paint(target, paintIndex);
            var renderers = target.GetComponentsInChildren<Renderer>();
            previewBounds = renderers[0].bounds;
            foreach (var renderer in renderers) previewBounds.Encapsulate(renderer.bounds);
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

        internal void SelectShooter(int index)
        {
            shooterIndex = index;
            SelectWeapon(0);
        }

        internal void SelectWeapon(int index)
        {
            weaponIndex = index;
            SelectRound(0);
        }

        internal void SelectView(ArmorViewMode view)
        {
            paintView = false;
            if (previewCamera != null) previewCamera.enabled = false;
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

        private void OnDestroy()
        {
            raster?.Dispose();
            if (previewImage != null)
            {
                previewImage.Release();
                Destroy(previewImage);
            }
        }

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
            var active = paintView ? 3 : (int)mode;
            var index = GUI.SelectionGrid(tabs, active, Views, Views.Length, ModeTheme.Button);
            if (index != active)
            {
                if (index == 3) OpenPaint();
                else SelectView((ArmorViewMode)index);
            }
            var image = new Rect(panel.x + 10f, panel.y + 47f, panel.width - 20f, panel.height - 108f);
            var ratio = ArmorRaster.Width / (float)ArmorRaster.Height;
            var size = Mathf.Min(image.width, image.height * ratio);
            var picture = new Rect(image.center.x - size * .5f, image.center.y - size / ratio * .5f, size, size / ratio);
            GUI.DrawTexture(picture, paintView ? (Texture)previewImage : raster.Image, ScaleMode.ScaleToFit);
            HandleOrbit(picture);
            if (paintView)
            {
                var finishes = VehicleSelection.PaintNames(targetIndex == 1);
                var paint = GUI.SelectionGrid(new Rect(panel.x + 14f, panel.yMax - 42f, panel.width - 28f, 28f),
                    paintIndex, finishes, finishes.Length, ModeTheme.Button);
                if (paint != paintIndex)
                {
                    paintIndex = paint;
                    VehicleSelection.Paint(target, paintIndex);
                }
                return;
            }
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
            if (!paintView && input.type == EventType.MouseDown && input.button == 1 && over)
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
            if (shooter != shooterIndex) SelectShooter(shooter);
            var destination = Cycle("Цель", vehicles[targetIndex].Name, targetIndex, vehicles.Length);
            if (destination != targetIndex) SetTarget(destination);
            var weapon = SelectedWeapon;
            var count = mounts[shooterIndex].Length;
            var installation = count > 1 ? mounts[shooterIndex][weaponIndex].Label + " · " : "";
            var next = Cycle("Орудие", installation + weapon.Label, weaponIndex, Mathf.Max(1, count));
            if (next != weaponIndex)
            {
                SelectWeapon(next);
                weapon = SelectedWeapon;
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

        internal void OpenPaint()
        {
            paintView = true;
            if (previewCamera == null)
            {
                var cameraObject = new GameObject("Paint preview camera");
                cameraObject.transform.SetParent(transform, false);
                previewCamera = cameraObject.AddComponent<Camera>();
                previewCamera.clearFlags = CameraClearFlags.SolidColor;
                previewCamera.backgroundColor = new Color(.26f, .29f, .27f);
                previewCamera.orthographic = true;
                previewCamera.nearClipPlane = .4f;
                previewCamera.farClipPlane = 32f;
                previewImage = new RenderTexture(1000, 680, 24);
                previewCamera.targetTexture = previewImage;
                var lighting = new GameObject("Paint preview light");
                lighting.transform.SetParent(transform, false);
                lighting.transform.rotation = Quaternion.Euler(38f, -36f, 0f);
                var light = lighting.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 2f;
                light.color = new Color(1f, .96f, .87f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.56f, .62f, .66f);
            }
            previewCamera.enabled = true;
            PlacePreview();
        }

        private void PlacePreview()
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            previewCamera.orthographicSize = previewBounds.extents.magnitude * .79f;
            previewCamera.transform.SetPositionAndRotation(previewBounds.center - rotation * Vector3.forward * 16f, rotation);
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
