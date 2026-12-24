using UnityEngine;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class OrbitCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private LayerMask obstacles = Physics.DefaultRaycastLayers;
        [SerializeField] private float aimHeight = 1.25f;
        [SerializeField] private float sensitivity = 0.16f;
        [SerializeField] private float probeRadius = 0.27f;
        [SerializeField] private float minimumDistance = 3.4f;
        [SerializeField] private float maximumDistance = 13f;

        private Vector3 followPoint;

        public float Yaw { get; private set; }
        public float Pitch { get; private set; } = 18f;
        public float RequestedDistance { get; private set; } = 6.6f;
        public float ActualDistance { get; private set; }
        public Vector3 ViewDirection => Quaternion.Euler(Pitch, Yaw, 0f) * Vector3.forward;

        public void Configure(Transform follow, LayerMask layers)
        {
            target = follow;
            obstacles = layers;
        }

        public void Look(Vector2 mouseDelta, float wheelDelta)
        {
            Yaw = Mathf.Repeat(Yaw + mouseDelta.x * sensitivity + 180f, 360f) - 180f;
            Pitch = Mathf.Clamp(Pitch - mouseDelta.y * sensitivity, -12f, 70f);
            if (Mathf.Abs(wheelDelta) > 0.001f)
                RequestedDistance = Mathf.Clamp(RequestedDistance - Mathf.Sign(wheelDelta) * 0.85f,
                    minimumDistance, maximumDistance);
        }

        public void Recenter(float yaw = 0f, float pitch = 18f, float distance = 6.6f)
        {
            Yaw = yaw;
            Pitch = Mathf.Clamp(pitch, -12f, 70f);
            RequestedDistance = Mathf.Clamp(distance, minimumDistance, maximumDistance);
            Place(true);
        }

        private void Start() => Place(true);

        private void LateUpdate() => Place(false);

        private void Place(bool snap)
        {
            if (target == null)
                return;

            var requestedPoint = target.position + Vector3.up * aimHeight;
            followPoint = snap ? requestedPoint : Vector3.Lerp(followPoint, requestedPoint,
                1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            var pivot = followPoint;
            var orbit = Quaternion.Euler(Pitch, Yaw, 0f);
            var direction = orbit * Vector3.back;
            var safe = RequestedDistance;
            if (Physics.SphereCast(pivot, probeRadius, direction, out var hit, safe, obstacles, QueryTriggerInteraction.Ignore))
                safe = Mathf.Max(0.12f, hit.distance - 0.08f);

            // К препятствию приближаемся сразу, после прохода возвращаемся плавно.
            ActualDistance = snap || safe < ActualDistance
                ? safe
                : Mathf.Lerp(ActualDistance, safe, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            transform.SetPositionAndRotation(pivot + direction * ActualDistance, orbit);
        }
    }
}
