using UnityEngine;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent]
    public sealed class BreakableObstacle : MonoBehaviour
    {
        internal const string DebrisLayerName = "VehicleDebris";
        [SerializeField] private Collider intactCollider;
        [SerializeField] private Rigidbody[] fragments = System.Array.Empty<Rigidbody>();
        [SerializeField, Min(1f)] private float normalEnergyJoules = 3500f;
        [SerializeField, Min(0f)] private float minimumImpulseNs = 900f;
        [SerializeField, Min(0.1f)] private float minimumApproachSpeed = 0.85f;

        private Vector3[] restPositions;
        private Quaternion[] restRotations;
        private Collider[] shapes;
        private float[] groundedTime;
        private bool[] settled;
        private readonly RaycastHit[] groundHits = new RaycastHit[8];

        public bool IsBroken { get; private set; }
        public float LastImpactEnergy { get; private set; }
        public float LastImpulse { get; private set; }
        public int FragmentCount => fragments.Length;
        public Collider IntactCollider => intactCollider;
        public Rigidbody GetFragment(int index) => fragments[index];
        public bool IsFragmentSettled(int index) => settled[index];

        public void Configure(Collider intact, Rigidbody[] pieces, float energy, float impulse, float speed)
        {
            intactCollider = intact;
            fragments = pieces;
            normalEnergyJoules = energy;
            minimumImpulseNs = impulse;
            minimumApproachSpeed = speed;
        }

        private void Awake()
        {
            restPositions = new Vector3[fragments.Length];
            restRotations = new Quaternion[fragments.Length];
            shapes = new Collider[fragments.Length];
            groundedTime = new float[fragments.Length];
            settled = new bool[fragments.Length];
            var debrisLayer = LayerMask.NameToLayer(DebrisLayerName);
            for (var index = 0; index < fragments.Length; index++)
            {
                restPositions[index] = fragments[index].transform.localPosition;
                restRotations[index] = fragments[index].transform.localRotation;
                fragments[index].detectCollisions = false;
                shapes[index] = fragments[index].GetComponent<Collider>();
                if (debrisLayer >= 0)
                    fragments[index].gameObject.layer = debrisLayer;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (IsBroken || collision.rigidbody == null
                         || !collision.rigidbody.TryGetComponent<TrackedVehicle>(out var vehicle))
                return;

            var speed = 0f;
            var contactPoint = transform.position;
            for (var index = 0; index < collision.contactCount; index++)
            {
                var contact = collision.GetContact(index);
                var normalSpeed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
                if (normalSpeed <= speed)
                    continue;
                speed = normalSpeed;
                contactPoint = contact.point;
            }

            LastImpactEnergy = 0.5f * vehicle.Body.mass * speed * speed;
            LastImpulse = collision.impulse.magnitude;
            if (speed < minimumApproachSpeed || LastImpactEnergy < normalEnergyJoules || LastImpulse < minimumImpulseNs)
                return;

            IsBroken = true;
            intactCollider.enabled = false;
            var direction = Vector3.ProjectOnPlane(collision.relativeVelocity, Vector3.up).normalized;
            if (Vector3.Dot(direction, transform.position - vehicle.Body.position) < 0f)
                direction = -direction;
            var vehicleShapes = vehicle.GetComponentsInChildren<Collider>();
            for (var index = 0; index < fragments.Length; index++)
            {
                var fragment = fragments[index];
                SeparateFromVehicle(fragment, shapes[index], vehicleShapes);
                fragment.isKinematic = false;
                fragment.detectCollisions = true;
                fragment.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                fragment.maxDepenetrationVelocity = 1.4f;
                var velocity = direction * Mathf.Min(1.30f, speed * 0.37f);
                if (fragments.Length == 1)
                {
                    fragment.AddForce(velocity * .38f, ForceMode.VelocityChange);
                    fragment.AddTorque(Vector3.Cross(Vector3.up, direction) * 0.77f, ForceMode.VelocityChange);
                    continue;
                }

                var strikeHeight = Mathf.Clamp(contactPoint.y, fragment.worldCenterOfMass.y - 1f,
                    fragment.worldCenterOfMass.y + 1f);
                var strike = new Vector3(fragment.worldCenterOfMass.x, strikeHeight, fragment.worldCenterOfMass.z);
                fragment.AddForceAtPosition(velocity, strike, ForceMode.VelocityChange);
            }
        }

        private static void SeparateFromVehicle(Rigidbody fragment, Collider shape, Collider[] vehicleShapes)
        {
            // Фрагменты активируются в момент, когда цельный объект ещё перекрывает точку удара.
            var position = fragment.position;
            for (var pass = 0; pass < 6; pass++)
            {
                var separated = true;
                foreach (var vehicleShape in vehicleShapes)
                {
                    if (!vehicleShape.enabled || vehicleShape.isTrigger ||
                        !Physics.ComputePenetration(shape, position, fragment.rotation, vehicleShape,
                            vehicleShape.transform.position, vehicleShape.transform.rotation, out var normal,
                            out var depth))
                        continue;
                    position += normal * (depth + .012f);
                    separated = false;
                }

                if (separated)
                    break;
            }

            fragment.position = position;
        }

        private void FixedUpdate() => UpdateFragments(Time.fixedDeltaTime);

        internal void UpdateFragments(float seconds)
        {
            if (!IsBroken)
                return;
            for (var index = 0; index < fragments.Length; index++)
            {
                if (settled[index])
                    continue;
                var fragment = fragments[index];
                var tree = fragments.Length == 1 && shapes[index] is CapsuleCollider;
                // Поваленный ствол может долго катиться на круглой капсуле даже после контакта с землёй.
                var slow = fragment.IsSleeping() || (tree
                    ? Mathf.Abs(fragment.linearVelocity.y) < .42f
                    : fragment.linearVelocity.sqrMagnitude < .09f && fragment.angularVelocity.sqrMagnitude < .16f);
                var fallen = !tree || Mathf.Abs(Vector3.Dot(fragment.transform.up, Vector3.up)) < .48f;
                groundedTime[index] = slow && fallen && TouchesGround(shapes[index])
                    ? groundedTime[index] + seconds
                    : 0f;
                if (groundedTime[index] < .60f)
                    continue;

                settled[index] = true;
                fragment.linearVelocity = Vector3.zero;
                fragment.angularVelocity = Vector3.zero;
                fragment.detectCollisions = false;
                fragment.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                fragment.isKinematic = true;
            }
        }

        private bool TouchesGround(Collider shape)
        {
            if (shape is CapsuleCollider capsule)
            {
                var node = capsule.transform;
                var axis = Vector3.up * (capsule.height * .5f - capsule.radius);
                var radius = capsule.radius * Mathf.Max(node.lossyScale.x, node.lossyScale.z);
                // На неровном грунте дерево часто опирается одним концом капсулы.
                return GroundBelow(node.TransformPoint(capsule.center - axis), radius)
                       || GroundBelow(node.TransformPoint(capsule.center + axis), radius)
                       || GroundBelow(node.TransformPoint(capsule.center), radius);
            }

            var bounds = shape.bounds;
            return GroundBelow(bounds.center, bounds.extents.y);
        }

        private bool GroundBelow(Vector3 point, float radius)
        {
            var count = Physics.RaycastNonAlloc(point + Vector3.up * .03f, Vector3.down, groundHits,
                radius + .19f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var index = 0; index < count; index++)
                if (groundHits[index].rigidbody == null && groundHits[index].normal.y > .50f)
                    return true;
            return false;
        }

        public void Restore()
        {
            if (IsBroken)
            {
                for (var index = 0; index < fragments.Length; index++)
                {
                    var fragment = fragments[index];
                    if (!fragment.isKinematic)
                    {
                        fragment.linearVelocity = Vector3.zero;
                        fragment.angularVelocity = Vector3.zero;
                    }

                    fragment.detectCollisions = false;
                    fragment.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                    fragment.isKinematic = true;
                    settled[index] = false;
                    groundedTime[index] = 0f;
                    fragment.transform.SetLocalPositionAndRotation(restPositions[index], restRotations[index]);
                    var parent = fragment.transform.parent;
                    fragment.position = parent.TransformPoint(restPositions[index]);
                    fragment.rotation = parent.rotation * restRotations[index];
                }

                intactCollider.enabled = true;
                IsBroken = false;
            }

            LastImpactEnergy = 0f;
            LastImpulse = 0f;
        }
    }
}
