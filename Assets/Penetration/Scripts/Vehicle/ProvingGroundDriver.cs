using Penetration.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Penetration.Vehicle
{
    [DefaultExecutionOrder(20), DisallowMultipleComponent]
    public sealed class ProvingGroundDriver : MonoBehaviour
    {
        private const float MaximumAimDistance = 190f;
        private const float RangeChangeConfirmation = .075f;
        private const float RangeChangeRate = 7f;

        [SerializeField] private TrackedVehicle vehicle;
        [SerializeField] private OrbitCamera orbit;
        [SerializeField] private ProvingGroundEnvironment environment;
        [SerializeField] private ProvingGroundRange combatRange;
        [SerializeField] private DuelMatch duel;

        private InputActionMap actions;
        private InputAction move, look, zoom, reset, diagnostics, escape, capture, camouflage;
        private InputAction[] ammoSlots;
        private InputAction repair, extinguisher, hitLog, exercise, optics;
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
        private float aimDistance, confirmedAimDistance, pendingAimDistance, pendingAimTime;
        private GUIStyle heading, text;
        private RenaultFTVisuals visuals;
        private TrackedVehicleVisuals alternateVisuals;
        private CombatVehicle observedTarget;

        public TrackedVehicle Vehicle => vehicle;
        public OrbitCamera Orbit => orbit;
        public ProvingGroundRange Range => combatRange;
        public DuelMatch Duel => duel;
        public CombatVehicle Combat => duel != null ? duel.Player : combatRange == null ? null : combatRange.Player;

        public CombatVehicle ObservedTarget =>
            observedTarget != null && observedTarget.BattleVisible ? observedTarget : null;

        internal bool BattleEnded => duel != null && duel.Outcome != DuelMatch.Result.Active;
        internal ShotSpread AimSpread { get; private set; }
        public Vector3 ActualMarker => AimSpread.Center;
        public float MarkerTravel => AimSpread.Travel;
        public bool CoverBetweenGunAndTarget { get; private set; }
        public bool Paused => paused;
        public bool DiagnosticsEnabled { get; private set; }
        internal bool HitLogEnabled { get; private set; }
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
        public void SetDuel(DuelMatch match) => duel = match;

        private void Awake()
        {
            if (Combat != null && Combat.gameObject != vehicle.gameObject)
            {
                vehicle = Combat.GetComponent<TrackedVehicle>();
                orbit.Configure(vehicle.transform, Physics.DefaultRaycastLayers);
            }
            visuals = vehicle.GetComponent<RenaultFTVisuals>();
            alternateVisuals = vehicle.GetComponent<TrackedVehicleVisuals>();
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
            extinguisher = actions.AddAction("Extinguish", InputActionType.Button, "<Keyboard>/5");
            hitLog = actions.AddAction("Hit log", InputActionType.Button, "<Keyboard>/h");
            exercise = actions.AddAction("Service exercise", InputActionType.Button, "<Keyboard>/t");
            optics = actions.AddAction("Optics", InputActionType.Button, "<Keyboard>/v");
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

        private void Start()
        {
            foreach (var terrain in Terrain.activeTerrains)
                if (terrain.gameObject.scene == gameObject.scene)
                    MapBoundary.Create(terrain);
            if (duel != null) orbit.Recenter(duel.PlayerOpeningYaw);
        }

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
            if (duel != null) duel.Restart();
            else
            {
                vehicle.ResetAt(startPosition, startRotation);
                visuals?.ResetMotion();
                alternateVisuals?.ResetMotion();
                combatRange?.Restore();
            }

            trigger.Disarm();
            queuedFire = false;
            queuedSlot = -1;
            if (environment != null)
                environment.Restore();
            orbit.Recenter(duel != null ? duel.PlayerOpeningYaw : startRotation.eulerAngles.y);
            aimDistance = pendingAimDistance = 0f;
            observedTarget = null;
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
            if (hitLog.WasPressedThisFrame()) HitLogEnabled = !HitLogEnabled;
            if (reset.WasPressedThisFrame())
            {
                ResetToStart();
                return;
            }

            if (camouflage.WasPressedThisFrame())
            {
                visuals?.CyclePaint();
                if (alternateVisuals != null)
                    alternateVisuals.SelectPaint((alternateVisuals.PaintIndex + 1) % alternateVisuals.PaintCount);
            }
            if (optics.WasPressedThisFrame()) Combat?.CycleOptics();

            var input = move.ReadValue<Vector2>();
            if (input.sqrMagnitude < 0.001f)
                awaitNeutral = false;
            vehicle.SetCommand(awaitNeutral || BattleEnded ? default : TrackCommand.FromPlayerInput(input.y, input.x));
            if (!discardDelta)
                orbit.Look(look.ReadValue<Vector2>(), zoom.ReadValue<float>());
            discardDelta = false;
            if (Combat == null || Combat.IsDestroyed || BattleEnded) return;
            queuedFire = trigger.Update(capture.IsPressed(), capture.WasPressedThisFrame());
            for (var slot = 0; slot < ammoSlots.Length; slot++)
                if (ammoSlots[slot].WasPressedThisFrame())
                    queuedSlot = slot;
            if (repair.WasPressedThisFrame()) Combat.Repair();
            if (extinguisher.WasPressedThisFrame()) Combat.Extinguish();
            if (combatRange != null && exercise.WasPressedThisFrame()) combatRange.ServiceExercise();
        }

        private void LateUpdate()
        {
            var combat = Combat;
            if (combat == null || !HasControl || combat.IsDestroyed || BattleEnded) return;
            UpdateWeaponAim(orbit.Lens.ViewportPointToRay(new Vector3(.5f, .5f)), Time.deltaTime);
        }

        internal void UpdateWeaponAim(Ray cameraRay, float seconds)
        {
            var combat = Combat;
            var world = duel != null ? duel.World : combatRange.World;
            var measuredDistance = MaximumAimDistance;
            observedTarget = null;
            if (world.Trace(cameraRay.origin, cameraRay.direction, MaximumAimDistance, combat, out var selected,
                    out _, visibleOnly: duel != null))
            {
                measuredDistance = selected.Distance;
                observedTarget = selected.Owner;
            }

            UpdateAimDistance(Mathf.Max(.15f, measuredDistance), seconds);
            var aim = cameraRay.GetPoint(aimDistance);
            AimSpread = combat.Control(new WeaponCommand(aim, queuedFire, queuedSlot), seconds, cameraRay.direction);
            var blocked = world.Predict(combat, AimSpread.Muzzle, AimSpread.Direction,
                AimSpread.FlightTime, out _, out var travel, out var zoneHit, visibleOnly: duel != null);
            CoverBetweenGunAndTarget = (combat.Installations.Count > 1 ?
                                           combat.Mount.Readiness == GunReadiness.Obstructed :
                                           world.FindMuzzleObstruction(combat, combat.Mount.ElevatingPart.position,
                                               AimSpread.Muzzle, AimSpread.Direction) != null) ||
                                       blocked && zoneHit == null && travel < MarkerTravel - .45f;
        }

        private void UpdateAimDistance(float measured, float seconds)
        {
            if (aimDistance <= 0f)
            {
                aimDistance = confirmedAimDistance = measured;
                return;
            }

            if (NearDistance(measured, confirmedAimDistance))
            {
                confirmedAimDistance = measured;
                pendingAimDistance = 0f;
            }
            else if (pendingAimDistance == 0f || !NearDistance(measured, pendingAimDistance))
            {
                pendingAimDistance = measured;
                pendingAimTime = 0f;
            }
            else
            {
                pendingAimTime += seconds;
                if (pendingAimTime >= RangeChangeConfirmation)
                {
                    confirmedAimDistance = measured;
                    pendingAimDistance = 0f;
                }
            }

            // Ограничиваем относительную скорость изменения дистанции, сохраняя точность вблизи.
            aimDistance = Mathf.Exp(Mathf.MoveTowards(Mathf.Log(aimDistance), Mathf.Log(confirmedAimDistance),
                RangeChangeRate * seconds));
        }

        private static bool NearDistance(float measured, float reference) =>
            Mathf.Abs(measured - reference) <= Mathf.Max(.75f, .15f * reference);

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
                    $"{Combat?.Label ?? vehicle.name}   {vehicle.Body.linearVelocity.magnitude * 3.6f:F1} км/ч",
                    heading);
                GUI.Label(new Rect(22, 41, 292, 18), "WASD — гусеницы  •  Мышь / колесо — камера", text);
                GUI.Label(new Rect(22, 59, 292, 18), "R — сброс   F3 — диагностика   Esc — пауза", text);

                GUI.Label(new Rect(22, 77, 332, 18), "WASD — движение   C — окраска", text);
            }

            if (paused)
            {
                var panel = new Rect((width - 352f) * .5f, (height - 189f) * .5f, 352f, 189f);
                ModeTheme.Fill(panel, ModeTheme.Panel);
                ModeTheme.Fill(new Rect(panel.x, panel.y, panel.width, 3f), ModeTheme.Accent);
                GUI.Label(new Rect(panel.x + 18f, panel.y + 16f, 316f, 27f), "Пауза", heading);
                if (GUI.Button(new Rect(panel.x + 18f, panel.y + 53f, 316f, 43f), "Продолжить", ModeTheme.Button))
                    Resume();
                if (GUI.Button(new Rect(panel.x + 18f, panel.y + 110f, 316f, 43f), "Главное меню", ModeTheme.Button))
                    GameModes.Load(GameModes.Menu);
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
            if (duel != null && duel.Bot != null)
            {
                var bot = duel.Bot;
                GUI.Box(new Rect(12, 246, 352, 54), GUIContent.none);
                GUI.Label(new Rect(22, 250, 332, 19),
                    !duel.PlayerSight.Spotted
                        ? "ИИ · противник вне засвета"
                        : $"ИИ · {BotActionName(bot.Plan.Action)} · маршрут {bot.RouteLegs} · выходы {bot.Recoveries}",
                    text);
                if (duel.PlayerSight.Spotted)
                    GUI.Label(new Rect(22, 270, 332, 19),
                        $"Л {bot.Command.Left:+0.00;-0.00;0.00}   П {bot.Command.Right:+0.00;-0.00;0.00}   " +
                        (duel.BotSight.Visible ? "цель видна" : "цель скрыта"), text);
            }

            GUI.matrix = saved;
        }

        private static string BotActionName(BotAction action) => action switch
        {
            BotAction.Advance => "сближение",
            BotAction.Attack => "атака",
            BotAction.Hold => "удержание позиции",
            BotAction.Armor => "давление под углом",
            BotAction.ReloadCover => "укрытие",
            BotAction.Flank => "обход",
            BotAction.Retreat => "отступление",
            _ => "поиск"
        };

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
