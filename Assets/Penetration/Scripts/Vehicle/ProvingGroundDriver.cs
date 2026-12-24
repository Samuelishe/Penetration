using UnityEngine;
using UnityEngine.InputSystem;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent]
    public sealed class ProvingGroundDriver : MonoBehaviour
    {
        [SerializeField] private TrackedVehicle vehicle;
        [SerializeField] private OrbitCamera orbit;
        [SerializeField] private ProvingGroundEnvironment environment;

        private InputActionMap actions;
        private InputAction move, look, zoom, reset, diagnostics, escape, capture;
        private Vector3 startPosition;
        private Quaternion startRotation;
        private bool focused;
        private bool captured;
        private bool awaitNeutral;
        private bool discardDelta;
        private bool paused;
        private GUIStyle heading, text;

        public TrackedVehicle Vehicle => vehicle;
        public OrbitCamera Orbit => orbit;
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

        private void Awake()
        {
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

        private void OnApplicationFocus(bool hasFocus) => UpdateFocus(hasFocus);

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
            if (environment != null)
                environment.Restore();
            orbit.Recenter(startRotation.eulerAngles.y);
            ResetCount++;
            awaitNeutral = true;
            discardDelta = true;
        }

        private void Update()
        {
            UpdateFocus(PlayerWindowFocus.HasFocus);
            if (!focused)
                return;

            if (escape.WasPressedThisFrame())
            {
                SetPause(!paused && captured);
                SetCursor(!paused);
                return;
            }

            if (!captured && capture.WasPressedThisFrame())
            {
                SetPause(false);
                SetCursor(true);
            }
            if (!HasControl)
                return;

            if (diagnostics.WasPressedThisFrame())
                DiagnosticsEnabled = !DiagnosticsEnabled;
            if (reset.WasPressedThisFrame())
                ResetToStart();

            var input = move.ReadValue<Vector2>();
            if (input.sqrMagnitude < 0.001f)
                awaitNeutral = false;
            vehicle.SetCommand(awaitNeutral ? default : TrackCommand.Mix(input.y, input.x));
            if (!discardDelta)
                orbit.Look(look.ReadValue<Vector2>(), zoom.ReadValue<float>());
            discardDelta = false;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint)
                return;
            heading ??= new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, richText = false };
            text ??= new GUIStyle(GUI.skin.label) { fontSize = 13, richText = false };

            GUI.Box(new Rect(12, 12, 312, 71), GUIContent.none);
            GUI.Label(new Rect(22, 17, 292, 23), $"RENAULT FT   {vehicle.Body.linearVelocity.magnitude * 3.6f:F1} км/ч", heading);
            GUI.Label(new Rect(22, 41, 292, 18), "WASD — гусеницы  •  Мышь / колесо — камера", text);
            GUI.Label(new Rect(22, 59, 292, 18), "R — сброс   F3 — диагностика   Esc — пауза", text);

            if (!HasControl)
            {
                var x = (Screen.width - 272) * 0.5f;
                var y = (Screen.height - 52) * 0.5f;
                GUI.Box(new Rect(x, y, 272, 52), GUIContent.none);
                GUI.Label(new Rect(x + 12, y + 1, 248, 25), paused ? "ПАУЗА" : "УПРАВЛЕНИЕ ОСВОБОЖДЕНО", heading);
                GUI.Label(new Rect(x + 12, y + 26, 248, 20), "Щелчок в окне — продолжить", text);
            }
            if (DiagnosticsEnabled)
                DrawDiagnostics();
        }

        private void DrawDiagnostics()
        {
            var transform = vehicle.transform;
            var pitch = Mathf.Asin(Mathf.Clamp(transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            var roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(Vector3.up, transform.forward), transform.up, transform.forward);
            var left = vehicle.LeftTrack;
            var right = vehicle.RightTrack;
            var center = vehicle.Body.worldCenterOfMass;
            GUI.Box(new Rect(12, 89, 312, 134), GUIContent.none);
            GUI.Label(new Rect(22, 94, 292, 18), $"Крен {roll:F1}°  Тангаж {pitch:F1}°  Решатель {vehicle.StepMilliseconds:F2} мс", text);
            GUI.Label(new Rect(22, 112, 292, 18), $"Л {left.Command:+0.0;-0.0;0.0} {left.Traction / 1000f:+0.0;-0.0;0.0} кН   П {right.Command:+0.0;-0.0;0.0} {right.Traction / 1000f:+0.0;-0.0;0.0} кН", text);
            GUI.Label(new Rect(22, 130, 292, 18), $"Центр масс  {center.x:F1}, {center.y:F1}, {center.z:F1} м", text);
            GUI.Label(new Rect(22, 148, 292, 18), "Опоры от кормы: ход, см  /  * буксование", text);
            DrawSupports(false, 166);
            DrawSupports(true, 185);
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
