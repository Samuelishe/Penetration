using Penetration.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Penetration.Vehicle
{
    [DefaultExecutionOrder(20), DisallowMultipleComponent]
    public sealed class ProvingGroundDriver : MonoBehaviour
    {
        [SerializeField] private TrackedVehicle vehicle;
        [SerializeField] private OrbitCamera orbit;
        [SerializeField] private ProvingGroundEnvironment environment;
        [SerializeField] private ProvingGroundRange combatRange;

        private InputActionMap actions;
        private InputAction move, look, zoom, reset, diagnostics, escape, capture, camouflage;
        private InputAction[] ammoSlots;
        private InputAction repair, exercise;
        private readonly FireInterlock trigger = new();
        private bool queuedFire;
        private int queuedSlot = -1;
        private Vector3 startPosition;
        private Quaternion startRotation;
        private bool focused;
        private bool captured;
        private bool awaitNeutral;
        private bool discardDelta;
        private bool paused;
        private GUIStyle heading, text;
        private ProvingGroundGraphics graphics;
        private RenaultFTVisuals visuals;

        public TrackedVehicle Vehicle => vehicle;
        public OrbitCamera Orbit => orbit;
        public ProvingGroundRange Range => combatRange;
        public CombatVehicle Combat => combatRange == null ? null : combatRange.Player;
        public CombatVehicle ObservedTarget { get; private set; }
        public Vector3 ActualMarker { get; private set; }
        public float MarkerTravel { get; private set; }
        public bool CoverBetweenGunAndTarget { get; private set; }
        public bool Paused => paused;
        public bool DiagnosticsEnabled { get; private set; }
        public bool HasControl => focused && captured && !paused;
        public bool WindowFocused => focused;
        public int FocusLossCount { get; private set; }
        public int ResetCount { get; private set; }

        public void Configure(TrackedVehicle target, OrbitCamera camera)
        {
            vehicle = target;
            orbit = camera;
        }

        public void SetEnvironment(ProvingGroundEnvironment ground) => environment = ground;
        public void SetRange(ProvingGroundRange range) => combatRange = range;

        private void Awake()
        {
            graphics = new ProvingGroundGraphics();
            visuals = vehicle.GetComponent<RenaultFTVisuals>();
            startPosition = vehicle.transform.position;
            startRotation = vehicle.transform.rotation;
            actions = new InputActionMap("ProvingGround");
            move = actions.AddAction("Drive", InputActionType.Value);
            move.AddCompositeBinding("2DVector(mode=1)")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            look = actions.AddAction("Orbit", InputActionType.PassThrough, "<Mouse>/delta");
            zoom = actions.AddAction("Zoom", InputActionType.PassThrough, "<Mouse>/scroll/y");
            reset = actions.AddAction("Reset", InputActionType.Button, "<Keyboard>/r");
            diagnostics = actions.AddAction("Diagnostics", InputActionType.Button, "<Keyboard>/f3");
            escape = actions.AddAction("Pause", InputActionType.Button, "<Keyboard>/escape");
            capture = actions.AddAction("Capture", InputActionType.Button, "<Mouse>/leftButton");
            camouflage = actions.AddAction("Camouflage", InputActionType.Button, "<Keyboard>/c");
            ammoSlots = new InputAction[3];
            for (var slot = 0; slot < ammoSlots.Length; slot++)
                ammoSlots[slot] = actions.AddAction($"Ammunition {slot + 1}", InputActionType.Button,
                    $"<Keyboard>/{slot + 1}");
            repair = actions.AddAction("Repair", InputActionType.Button, "<Keyboard>/4");
            exercise = actions.AddAction("Service exercise", InputActionType.Button, "<Keyboard>/t");
        }

        private void OnEnable()
        {
            actions.Enable();
            focused = PlayerWindowFocus.HasFocus;
            SetCursor(focused);
        }

        private void OnDisable()
        {
            actions?.Disable();
            vehicle?.SetCommand(default);
            SetCursor(false);
            SetPause(false);
        }

        private void OnDestroy() => actions?.Dispose();

        private void OnApplicationFocus(bool hasFocus)
        {
            if (isActiveAndEnabled) UpdateFocus(hasFocus);
        }

        private void UpdateFocus(bool hasFocus)
        {
            if (focused == hasFocus)
                return;
            focused = hasFocus;
            if (!hasFocus)
            {
                FocusLossCount++;
                SetCursor(false);
            }
        }

        private void SetCursor(bool value)
        {
            captured = value;
            trigger.Disarm();
            queuedFire = false;
            queuedSlot = -1;
            Cursor.lockState = value ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !value;
            vehicle?.SetCommand(default);
            awaitNeutral = true;
            discardDelta = true;
        }

        private void SetPause(bool value)
        {
            if (paused == value)
                return;
            paused = value;
            Time.timeScale = value ? 0f : 1f;
        }

        public void ResetToStart()
        {
            vehicle.ResetAt(startPosition, startRotation);
            visuals?.ResetMotion();
            combatRange?.Restore();
            trigger.Disarm();
            queuedFire = false;
            queuedSlot = -1;
            if (environment != null)
                environment.Restore();
            orbit.Recenter(startRotation.eulerAngles.y);
            ResetCount++;
            awaitNeutral = true;
            discardDelta = true;
        }

        private void Update()
        {
            queuedFire = false;
            queuedSlot = -1;
            UpdateFocus(PlayerWindowFocus.HasFocus);
            if (!focused)
                return;

            if (escape.WasPressedThisFrame())
            {
                SetPause(!paused && captured);
                SetCursor(!paused);
                return;
            }

            if (!paused && !captured && capture.WasPressedThisFrame())
            {
                SetPause(false);
                SetCursor(true);
                return;
            }

            if (!HasControl)
                return;

            if (diagnostics.WasPressedThisFrame())
                DiagnosticsEnabled = !DiagnosticsEnabled;
            if (reset.WasPressedThisFrame())
            {
                ResetToStart();
                return;
            }

            if (camouflage.WasPressedThisFrame())
                visuals?.CyclePaint();

            var input = move.ReadValue<Vector2>();
            if (input.sqrMagnitude < 0.001f)
                awaitNeutral = false;
            vehicle.SetCommand(awaitNeutral ? default : TrackCommand.FromPlayerInput(input.y, input.x));
            if (!discardDelta)
                orbit.Look(look.ReadValue<Vector2>(), zoom.ReadValue<float>());
            discardDelta = false;
            if (Combat == null || Combat.IsDestroyed) return;
            queuedFire = trigger.Update(capture.IsPressed(), capture.WasPressedThisFrame());
            for (var slot = 0; slot < ammoSlots.Length; slot++)
                if (ammoSlots[slot].WasPressedThisFrame())
                    queuedSlot = slot;
            if (repair.WasPressedThisFrame()) Combat.Repair();
            if (exercise.WasPressedThisFrame()) combatRange.ServiceExercise();
        }

        private void LateUpdate()
        {
            var combat = Combat;
            if (combat == null || !HasControl || combat.IsDestroyed) return;
            var cameraRay = orbit.Lens.ViewportPointToRay(new Vector3(.5f, .5f));
            var world = combatRange.World;
            var aim = cameraRay.GetPoint(190f);
            ObservedTarget = null;
            if (world.Trace(cameraRay.origin, cameraRay.direction, 190f, combat, out var selected, out var zone))
            {
                aim = selected.point;
                ObservedTarget = zone == null ? null : zone.Owner;
            }

            combat.Control(new WeaponCommand(aim, queuedFire, queuedSlot), Time.deltaTime);
            var muzzle = combat.Mount.Muzzle.position;
            var range = Mathf.Clamp(Vector3.Distance(muzzle, aim), .15f, 190f);
            var direction = combat.Mount.Direction;
            var ammo = combat.Weapon.SelectedAmmo;
            var blocked = world.Predict(combat, muzzle, direction, Mathf.Min(ammo.Lifetime, range / ammo.Speed),
                out var marker, out var travel, out var zoneHit);
            ActualMarker = marker;
            MarkerTravel = travel;
            CoverBetweenGunAndTarget = world.FindMuzzleObstruction(combat, combat.Mount.ElevatingPart.position,
                muzzle, direction) != null || blocked && zoneHit == null && travel < range - .45f;
        }

        private void OnGUI()
        {
            var original = GUI.matrix;
            var scale = Mathf.Clamp(Screen.height / 820f, 0.75f, 2f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f)) * original;
            var width = Screen.width / scale;
            var height = Screen.height / scale;
            heading ??= new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, richText = false };
            text ??= new GUIStyle(GUI.skin.label) { fontSize = 13, richText = false };

            if (Combat == null)
            {
                GUI.Box(new Rect(12, 12, 352, 91), GUIContent.none);
                GUI.Label(new Rect(22, 17, 292, 23),
                    $"RENAULT FT   {vehicle.Body.linearVelocity.magnitude * 3.6f:F1} км/ч",
                    heading);
                GUI.Label(new Rect(22, 41, 292, 18), "WASD — гусеницы  •  Мышь / колесо — камера", text);
                GUI.Label(new Rect(22, 59, 292, 18), "R — сброс   F3 — диагностика   Esc — пауза", text);

                GUI.Label(new Rect(22, 77, 332, 18), "WASD — движение   C — окраска", text);
            }

            if (paused)
            {
                graphics.Draw(width, height, Resume);
            }
            else if (!HasControl)
            {
                var x = (width - 272) * 0.5f;
                var y = (height - 52) * 0.5f;
                GUI.Box(new Rect(x, y, 272, 52), GUIContent.none);
                GUI.Label(new Rect(x + 12, y + 1, 248, 25), paused ? "ПАУЗА" : "УПРАВЛЕНИЕ ОСВОБОЖДЕНО", heading);
                GUI.Label(new Rect(x + 12, y + 26, 248, 20), "Щелчок в окне — продолжить", text);
            }

            if (DiagnosticsEnabled)
                DrawDiagnostics();
            GUI.matrix = original;
        }

        private void Resume()
        {
            SetPause(false);
            SetCursor(true);
        }

        private void DrawDiagnostics()
        {
            var transform = vehicle.transform;
            var pitch = Mathf.Asin(Mathf.Clamp(transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            var roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, transform.forward), transform.up,
                transform.forward);
            var left = vehicle.LeftTrack;
            var right = vehicle.RightTrack;
            var center = vehicle.Body.worldCenterOfMass;
            var saved = GUI.matrix;
            if (Combat != null) GUI.matrix = Matrix4x4.Translate(new Vector3(0, -91f, 0)) * saved;
            GUI.Box(new Rect(12, 109, 352, 134), GUIContent.none);
            GUI.Label(new Rect(22, 114, 332, 18),
                $"Крен {roll:F1}°  Тангаж {pitch:F1}°  Решатель {vehicle.StepMilliseconds:F2} мс", text);
            GUI.Label(new Rect(22, 132, 332, 18),
                $"Л {left.Command:+0.0;-0.0;0.0} {left.Traction / 1000f:+0.0;-0.0;0.0} кН   П {right.Command:+0.0;-0.0;0.0} {right.Traction / 1000f:+0.0;-0.0;0.0} кН",
                text);
            GUI.Label(new Rect(22, 150, 332, 18), $"Центр масс  {center.x:F1}, {center.y:F1}, {center.z:F1} м", text);
            GUI.Label(new Rect(22, 168, 332, 18), "Опоры от кормы: ход, см  /  * буксование", text);
            DrawSupports(false, 186);
            DrawSupports(true, 205);
            GUI.matrix = saved;
        }

        private void DrawSupports(bool right, int y)
        {
            var count = vehicle.SupportCount / 2;
            var row = right ? "П   " : "Л   ";
            for (var index = 0; index < count; index++)
            {
                var support = vehicle.GetSupport(index + (right ? count : 0));
                row += support.Grounded
                    ? $"{100f * support.Compression:F0}{(support.GripUsage > 1.02f ? "*" : " ")}  "
                    : "—   ";
            }

            GUI.Label(new Rect(22, y, 292, 19), row, text);
        }
    }
}
