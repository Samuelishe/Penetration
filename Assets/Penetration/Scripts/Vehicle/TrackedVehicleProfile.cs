using UnityEngine;

namespace Penetration.Vehicle
{
    [CreateAssetMenu(menuName = "Penetration/Tracked vehicle profile")]
    public sealed class TrackedVehicleProfile : ScriptableObject
    {
        [SerializeField, Min(1f)] private float mass = 8500f;
        [SerializeField] private Vector3 centerOfMass = new(0f, 1.06f, -0.06f);
        [SerializeField, Min(0.05f)] private float halfTrackGauge = 0.81f;
        [SerializeField] private float mountHeight = 0.63f;
        [SerializeField] private float[] stationOffsets = { -1.34f, -0.67f, 0f, 0.67f, 1.34f };
        [SerializeField, Min(0.05f)] private float rayLength = 0.88f;
        [SerializeField, Min(0.01f)] private float travel = 0.44f;
        [SerializeField, Min(0f)] private float edgeProbeRadius;
        [SerializeField, Min(1f)] private float spring = 36000f;
        [SerializeField, Min(0f)] private float damper = 4200f;
        [SerializeField, Min(0.1f)] private float forwardSpeed = 2.45f;
        [SerializeField, Min(0.1f)] private float reverseSpeed = 1.85f;
        [SerializeField, Min(1f)] private float trackForce = 8200f;
        [SerializeField, Min(0.01f)] private float longitudinalGrip = 0.84f;
        [SerializeField, Min(0.01f)] private float lateralGrip = 0.60f;
        [SerializeField, Range(0f, 0.2f)] private float rollingResistance = 0.035f;

        public float Mass => mass;
        public Vector3 CenterOfMass => centerOfMass;
        public float HalfTrackGauge => halfTrackGauge;
        public float MountHeight => mountHeight;
        public int StationCount => stationOffsets.Length;
        public float RayLength => rayLength;
        public float Travel => travel;
        public float EdgeProbeRadius => edgeProbeRadius;
        public float Spring => spring;
        public float Damper => damper;
        public float ForwardSpeed => forwardSpeed;
        public float ReverseSpeed => reverseSpeed;
        public float TrackForce => trackForce;
        public float LongitudinalGrip => longitudinalGrip;
        public float LateralGrip => lateralGrip;
        public float RollingResistance => rollingResistance;

        public Vector3 GetMount(int station, bool right) =>
            new(right ? halfTrackGauge : -halfTrackGauge, mountHeight, stationOffsets[station]);

        private void OnValidate()
        {
            travel = Mathf.Min(travel, rayLength);
        }
    }
}
