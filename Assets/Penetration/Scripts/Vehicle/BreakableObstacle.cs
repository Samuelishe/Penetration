using UnityEngine;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent]
    public sealed class BreakableObstacle : MonoBehaviour
    {
        [SerializeField] private Collider intactCollider;
        [SerializeField] private Rigidbody[] fragments = System.Array.Empty<Rigidbody>();
        [SerializeField, Min(1f)] private float normalEnergyJoules = 3500f;
        [SerializeField, Min(0f)] private float minimumImpulseNs = 900f;
        [SerializeField, Min(0.1f)] private float minimumApproachSpeed = 0.85f;

        private Vector3[] restPositions;
        private Quaternion[] restRotations;

        public bool IsBroken { get; private set; }
        public float LastImpactEnergy { get; private set; }
        public float LastImpulse { get; private set; }
        public int FragmentCount => fragments.Length;
        public Collider IntactCollider => intactCollider;
        public Rigidbody GetFragment(int index) => fragments[index];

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
            for (var index = 0; index < fragments.Length; index++)
            {
                restPositions[index] = fragments[index].transform.localPosition;
                restRotations[index] = fragments[index].transform.localRotation;
                fragments[index].detectCollisions = false;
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
            foreach (var fragment in fragments)
            {
                fragment.isKinematic = false;
                fragment.detectCollisions = true;
                fragment.maxDepenetrationVelocity = 2.4f;
                var velocity = direction * Mathf.Min(1.65f, speed * 0.42f);
                if (fragments.Length == 1)
                {
                    fragment.AddForce(velocity * .55f, ForceMode.VelocityChange);
                    fragment.AddTorque(Vector3.Cross(Vector3.up, direction) * 0.95f, ForceMode.VelocityChange);
                    continue;
                }
                var strikeHeight = Mathf.Clamp(contactPoint.y, fragment.worldCenterOfMass.y - 1f, fragment.worldCenterOfMass.y + 1f);
                var strike = new Vector3(fragment.worldCenterOfMass.x, strikeHeight, fragment.worldCenterOfMass.z);
                fragment.AddForceAtPosition(velocity, strike, ForceMode.VelocityChange);
            }
        }

        public void Restore()
        {
            if (IsBroken)
            {
                for (var index = 0; index < fragments.Length; index++)
                {
                    var fragment = fragments[index];
                    fragment.linearVelocity = Vector3.zero;
                    fragment.angularVelocity = Vector3.zero;
                    fragment.detectCollisions = false;
                    fragment.isKinematic = true;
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
