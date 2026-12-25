using Penetration.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Penetration.Vehicle
{
    [DefaultExecutionOrder(-20), DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class OrbitCamera : MonoBehaviour
    {
        private const float StartPitch = 4.6f;
        private const float StartDistance = 7.6f;
        private static readonly float[] ScopeFov = { 30f, 18f, 10f };

        [SerializeField] private Transform target;
        [SerializeField] private LayerMask obstacles = Physics.DefaultRaycastLayers;
        [SerializeField] private float orbitHeight = 2.68f;
        [SerializeField] private float sensitivity = .16f;
        [SerializeField] private float probeRadius = .27f;
        [SerializeField] private float minimumDistance = 3.4f;
        [SerializeField] private float maximumDistance = 13f;

        private readonly RaycastHit[] probes = new RaycastHit[24];
        private readonly Collider[] overlaps = new Collider[24];
        private Vector3 followPoint;
        private Camera lens;
        private float wideFov, scopeBlend;
        private int scopeStep = -1;
        private Renderer[] ownRenderers;
        private ShadowCastingMode[] ownShadowModes;
        private CombatVehicle combatTarget;
        private bool hideTank;

        public bool IsScoped => scopeStep >= 0;
        public int ScopeStep => scopeStep;

        public float ScopeMagnification => Mathf.Tan(wideFov * .5f * Mathf.Deg2Rad) /
                                           Mathf.Tan(lens.fieldOfView * .5f * Mathf.Deg2Rad);

        public bool OpticsSettled => IsScoped && scopeBlend > .995f &&
                                     Mathf.Abs(lens.fieldOfView - ScopeFov[scopeStep]) < .15f;

        public Camera Lens => lens;
        public float Yaw { get; private set; }
        public float Pitch { get; private set; } = StartPitch;
        public float RequestedDistance { get; private set; } = StartDistance;
        public float ActualDistance { get; private set; }
        public Vector3 ViewDirection => Quaternion.Euler(Pitch, Yaw, 0f) * Vector3.forward;

        public void Configure(Transform follow, LayerMask layers)
        {
            target = follow;
            obstacles = layers;
            combatTarget = target != null ? target.GetComponent<CombatVehicle>() : null;
        }

        public void Look(Vector2 mouseDelta, float wheelDelta)
        {
            var gain = IsScoped ? sensitivity / ScopeMagnification : sensitivity;
            Yaw = Mathf.Repeat(Yaw + mouseDelta.x * gain + 180f, 360f) - 180f;
            Pitch = Mathf.Clamp(Pitch - mouseDelta.y * gain, -12f, 70f);
            if (wheelDelta > .001f && (IsScoped || RequestedDistance <= minimumDistance + .001f))
                scopeStep = Mathf.Min(scopeStep + 1, ScopeFov.Length - 1);
            else if (wheelDelta < -.001f && IsScoped)
                scopeStep--;
            else if (Mathf.Abs(wheelDelta) > .001f)
                RequestedDistance = Mathf.Clamp(RequestedDistance - Mathf.Sign(wheelDelta) * .85f,
                    minimumDistance, maximumDistance);
        }

        public void Recenter(float yaw = 0f, float pitch = StartPitch, float distance = StartDistance)
        {
            Yaw = yaw;
            Pitch = Mathf.Clamp(pitch, -12f, 70f);
            RequestedDistance = Mathf.Clamp(distance, minimumDistance, maximumDistance);
            scopeStep = -1;
            scopeBlend = 0f;
            Place(true);
        }

        private void Awake()
        {
            lens = GetComponent<Camera>();
            wideFov = lens.fieldOfView;
        }

        private void Start()
        {
            if (target != null) combatTarget = target.GetComponent<CombatVehicle>();
            Place(true);
        }
        private void LateUpdate() => Place(false);
        private void OnDisable() => ShowOwnTank(true);

        private void Place(bool snap)
        {
            if (target == null) return;

            var anchor = target.position + Vector3.up * Mathf.Min(1.85f, orbitHeight);
            var clearance = ClearDistance(anchor, Vector3.up, Mathf.Max(0f, orbitHeight - 1.85f), probeRadius);
            var desiredPivot = anchor + Vector3.up * clearance;
            var smoothed = snap
                ? desiredPivot
                : Vector3.Lerp(followPoint, desiredPivot,
                    1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            // При въезде под перекрытие сглаженная точка не может остаться за крышей или стеной.
            followPoint = Reach(anchor, smoothed, probeRadius);
            var orbit = Quaternion.Euler(Pitch, Yaw, 0f);
            var direction = orbit * Vector3.back;
            var safe = ClearDistance(followPoint, direction, RequestedDistance, probeRadius);

            // Сразу останавливаемся у преграды и плавно возвращаемся на прежнюю дистанцию.
            ActualDistance = snap || safe < ActualDistance
                ? safe
                : Mathf.Lerp(ActualDistance, safe, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            var frame = 1f - Mathf.Exp(-15f * Time.unscaledDeltaTime);
            scopeBlend = snap ? 0f : Mathf.Lerp(scopeBlend, IsScoped ? 1f : 0f, frame);
            var fov = IsScoped ? ScopeFov[scopeStep] : wideFov;
            lens.fieldOfView = snap ? wideFov : Mathf.Lerp(lens.fieldOfView, fov, frame);
            lens.nearClipPlane = Mathf.Lerp(.16f, .055f, scopeBlend);

            var eye = followPoint + Quaternion.Euler(0f, Yaw, 0f) * new Vector3(0f, -.24f, .38f);
            eye.y = Mathf.Max(eye.y, target.TransformPoint(new Vector3(0f, 2.18f, 0f)).y + .12f);
            var sight = combatTarget != null && combatTarget.Mount != null ? combatTarget.Mount.Optics : null;
            if (sight != null) eye = sight.position;
            eye = Reach(followPoint, eye, .19f);
            var offset = Vector3.Lerp(direction * ActualDistance, eye - followPoint, scopeBlend);
            offset += Vector3.up * (Mathf.Sin(scopeBlend * Mathf.PI) * .25f);
            var position = Reach(followPoint, followPoint + offset, Mathf.Lerp(probeRadius, .15f, scopeBlend));
            ShowOwnTank(scopeBlend < .86f);
            transform.SetPositionAndRotation(position, orbit);
        }

        private float ClearDistance(Vector3 origin, Vector3 direction, float distance, float radius)
        {
            if (distance <= .001f) return 0f;
            var count = Physics.SphereCastNonAlloc(origin, radius, direction, probes, distance,
                obstacles.value & Penetration.Combat.CombatCover.MovementLayers, QueryTriggerInteraction.Ignore);
            var clear = distance;
            for (var index = 0; index < count; index++)
            {
                var hit = probes[index];
                if (OwnsObstacle(hit.transform)) continue;
                clear = Mathf.Min(clear, Mathf.Max(.025f, hit.distance - .055f));
            }

            return clear;
        }

        private Vector3 Reach(Vector3 origin, Vector3 destination, float radius)
        {
            var span = destination - origin;
            var distance = span.magnitude;
            if (distance <= .001f) return origin;
            var direction = span / distance;
            var safe = ClearDistance(origin, direction, distance, radius);
            // PhysX пропускает начальные пересечения SphereCast. Проверяем ближний конец перехода.
            while (safe > .03f && Occupied(origin + direction * safe, radius))
                safe = Mathf.Max(0f, safe - .12f);
            return origin + direction * safe;
        }

        private bool Occupied(Vector3 point, float radius)
        {
            var count = Physics.OverlapSphereNonAlloc(point, radius, overlaps,
                obstacles.value & Penetration.Combat.CombatCover.MovementLayers,
                QueryTriggerInteraction.Ignore);
            for (var index = 0; index < count; index++)
                if (!OwnsObstacle(overlaps[index].transform))
                    return true;
            return false;
        }

        private bool OwnsObstacle(Transform obstacle) => combatTarget != null
            ? combatTarget.OwnsCameraObstacle(obstacle) : obstacle.IsChildOf(target);

        private void ShowOwnTank(bool visible)
        {
            if (hideTank == !visible) return;
            hideTank = !visible;
            if (target != null && target.TryGetComponent<CombatVehicle>(out var vehicle) && vehicle.World != null)
                vehicle.World.ShowImpactDecals(vehicle, visible);
            if (!visible)
            {
                ownRenderers = target.GetComponentsInChildren<Renderer>(true);
                ownShadowModes = new ShadowCastingMode[ownRenderers.Length];
            }

            for (var index = 0; index < ownRenderers.Length; index++)
            {
                var renderer = ownRenderers[index];
                if (renderer == null) continue;
                if (!visible) ownShadowModes[index] = renderer.shadowCastingMode;
                renderer.shadowCastingMode = visible ? ownShadowModes[index] : ShadowCastingMode.ShadowsOnly;
            }
        }
    }
}
