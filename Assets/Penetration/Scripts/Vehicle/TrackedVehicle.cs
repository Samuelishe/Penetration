using System;
using System.Diagnostics;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class TrackedVehicle : MonoBehaviour
    {
        [SerializeField] private TrackedVehicleProfile profile;
        [SerializeField] private LayerMask groundLayers = Physics.DefaultRaycastLayers;
        [SerializeField] private bool drawContacts;

        public struct Support
        {
            public bool Grounded { get; internal set; }
            public Vector3 Origin { get; internal set; }
            public Vector3 Point { get; internal set; }
            public Vector3 Force { get; internal set; }
            public float Compression { get; internal set; }
            public float LongitudinalSlip { get; internal set; }
            public float LateralSlip { get; internal set; }
            public float GripUsage { get; internal set; }
            internal Vector3 Normal;
            internal Vector3 RelativeVelocity;
            internal float NormalLoad;
            internal float SurfaceGrip;
            internal Rigidbody DynamicSurface;
        }

        public readonly struct TrackState
        {
            public readonly float Command;
            public readonly float GroundSpeed;
            public readonly float BeltSpeed;
            public readonly float Traction;
            public readonly int Contacts;

            public TrackState(float command, float groundSpeed, float beltSpeed, float traction, int contacts)
            {
                Command = command;
                GroundSpeed = groundSpeed;
                BeltSpeed = beltSpeed;
                Traction = traction;
                Contacts = contacts;
            }
        }

        private PhysicsScene physicsScene;
        private readonly RaycastHit[] edgeHits = new RaycastHit[12];
        private int debrisLayerMask;
        private Support[] supports = Array.Empty<Support>();
        private TrackCommand command;
        private CombatVehicle combat;

        public TrackedVehicleProfile Profile => profile;
        public Rigidbody Body { get; private set; }
        public int SupportCount => supports.Length;
        public int ContactCount => LeftTrack.Contacts + RightTrack.Contacts;
        public TrackState LeftTrack { get; private set; }
        public TrackState RightTrack { get; private set; }
        public float StepMilliseconds { get; private set; }

        private void Awake()
        {
            Body = GetComponent<Rigidbody>();
            combat = GetComponent<CombatVehicle>();
            physicsScene = gameObject.scene.GetPhysicsScene();
            var debrisLayer = LayerMask.NameToLayer(BreakableObstacle.DebrisLayerName);
            debrisLayerMask = debrisLayer < 0 ? 0 : 1 << debrisLayer;
            if (profile != null)
                ApplyProfile();
        }

        public void Configure(TrackedVehicleProfile definition, LayerMask layers)
        {
            profile = definition != null ? definition : throw new ArgumentNullException(nameof(definition));
            groundLayers = layers;
            if (Body != null)
                ApplyProfile();
        }

        public void SetCommand(TrackCommand value) => command = value;

        public Support GetSupport(int index) => supports[index];

        public void ResetAt(Vector3 position, Quaternion rotation)
        {
            command = default;
            Body.position = position;
            Body.rotation = rotation;
            if (!Body.isKinematic)
            {
                Body.linearVelocity = Vector3.zero;
                Body.angularVelocity = Vector3.zero;
                Body.WakeUp();
            }
            Array.Clear(supports, 0, supports.Length);
            LeftTrack = RightTrack = default;
        }

        private void ApplyProfile()
        {
            Body.mass = profile.Mass;
            Body.centerOfMass = profile.CenterOfMass;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = Body.isKinematic ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;
            Body.solverIterations = 10;
            Body.solverVelocityIterations = 4;
            supports = new Support[profile.StationCount * 2];
        }

        private void FixedUpdate() => Step(Time.fixedDeltaTime);

        internal void Step(float dt)
        {
            if (supports.Length == 0)
                return;

            var start = Stopwatch.GetTimestamp();
            var rotation = Body.rotation;
            var up = rotation * Vector3.up;
            var forward = rotation * Vector3.forward;
            var leftPower = combat == null ? 1f : combat.DriveFactor(ModuleId.LeftTrack);
            var rightPower = combat == null ? 1f : combat.DriveFactor(ModuleId.RightTrack);
            LeftTrack = SolveTrack(false, command.Left * leftPower, leftPower, up, forward, rotation, dt);
            RightTrack = SolveTrack(true, command.Right * rightPower, rightPower, up, forward, rotation, dt);
            StepMilliseconds = (Stopwatch.GetTimestamp() - start) * (1000f / Stopwatch.Frequency);
        }

        private TrackState SolveTrack(bool right, float request, float power, Vector3 up, Vector3 forward,
            Quaternion rotation, float dt)
        {
            var first = right ? profile.StationCount : 0;
            var contacts = 0;
            var massShare = Body.mass / supports.Length;
            for (var station = 0; station < profile.StationCount; station++)
            {
                var origin = Body.position + rotation * profile.GetMount(station, right);
                var outerStation = station == 0 || station == profile.StationCount - 1;
                var support = SampleSupport(origin, up, massShare, outerStation);
                supports[first + station] = support;
                if (support.Grounded)
                    contacts++;
            }

            var drive = !command.Braking && Mathf.Abs(request) > 0.01f;
            var beltSpeed = drive ? request * (request < 0f ? profile.ReverseSpeed : profile.ForwardSpeed) : 0f;
            var traction = 0f;
            var speed = 0f;
            var skidDemand = command.Braking ? 0f : Mathf.Abs(command.Left - command.Right) * 0.5f;
            var lateralResponse = Mathf.Lerp(16f, 7f, skidDemand);
            if (contacts == 0)
                return new TrackState(request, 0f, beltSpeed, 0f, 0);

            for (var station = 0; station < profile.StationCount; station++)
            {
                ref var sample = ref supports[first + station];
                if (!sample.Grounded)
                    continue;

                var longitudinal = Vector3.ProjectOnPlane(forward, sample.Normal).normalized;
                var lateral = Vector3.Cross(sample.Normal, longitudinal);
                var vForward = Vector3.Dot(sample.RelativeVelocity, longitudinal);
                var vSide = Vector3.Dot(sample.RelativeVelocity, lateral);
                var slip = beltSpeed - vForward;
                var tangentGravity = Vector3.ProjectOnPlane(Physics.gravity, sample.Normal);
                var fx = drive
                    ? Mathf.Clamp(massShare * CorrAcceleration(slip, 6f, dt),
                        -profile.TrackForce * power / contacts, profile.TrackForce * power / contacts)
                    : massShare * (CorrAcceleration(-vForward, 14f, dt) - Vector3.Dot(tangentGravity, longitudinal));
                if (drive)
                    fx -= sample.NormalLoad * profile.RollingResistance * Mathf.Clamp(vForward / 0.25f, -1f, 1f);
                var fy = massShare * (CorrAcceleration(-vSide, lateralResponse, dt) -
                                      Vector3.Dot(tangentGravity, lateral));
                var limits = new Vector2(profile.LongitudinalGrip, profile.LateralGrip)
                             * (sample.NormalLoad * sample.SurfaceGrip);
                var utilization = new Vector2(fx / limits.x, fy / limits.y).magnitude;
                var limitScale = 1f / Mathf.Max(1f, utilization);
                var force = sample.Normal * sample.NormalLoad + (longitudinal * fx + lateral * fy) * limitScale;
                Body.AddForceAtPosition(force, sample.Point, ForceMode.Force);
                if (sample.DynamicSurface != null)
                    sample.DynamicSurface.AddForceAtPosition(-force, sample.Point, ForceMode.Force);

                sample.Force = force;
                sample.LongitudinalSlip = slip;
                sample.LateralSlip = vSide;
                sample.GripUsage = utilization;
                traction += fx * limitScale;
                speed += vForward;
            }

            return new TrackState(request, speed / contacts, beltSpeed, traction, contacts);
        }

        private Support SampleSupport(Vector3 origin, Vector3 up, float massShare, bool outerStation)
        {
            var sample = new Support { Origin = origin, Point = origin - up * profile.RayLength };
            var contactMask = groundLayers.value & ~debrisLayerMask;
            var found = physicsScene.Raycast(origin, -up, out var hit, profile.RayLength, contactMask,
                QueryTriggerInteraction.Ignore) && IsSupportingSurface(hit, up);
            var distance = found ? hit.distance : profile.RayLength;
            if (outerStation && profile.EdgeProbeRadius > 0f)
            {
                // Объёмная выборка захватывает кромку до того, как она окажется прямо под осью опоры.
                var count = physicsScene.SphereCast(origin + up * profile.EdgeProbeRadius, profile.EdgeProbeRadius,
                    -up, edgeHits, profile.RayLength, contactMask, QueryTriggerInteraction.Ignore);
                for (var index = 0; index < count; index++)
                {
                    var edge = edgeHits[index];
                    if (!IsSupportingSurface(edge, up))
                        continue;
                    var height = Vector3.Dot(origin - edge.point, up);
                    if (height < -profile.Travel || height >= distance - 0.018f)
                        continue;
                    found = true;
                    hit = edge;
                    distance = height;
                }
            }

            if (!found)
                return sample;

            var alignment = Vector3.Dot(hit.normal, up);
            var relative = Body.GetPointVelocity(hit.point);
            var contactedBody = hit.rigidbody;
            if (contactedBody != null)
            {
                relative -= contactedBody.GetPointVelocity(hit.point);
                if (!contactedBody.isKinematic)
                {
                    sample.DynamicSurface = contactedBody;
                    massShare = Mathf.Min(massShare, contactedBody.mass);
                }
            }

            var compression = Mathf.Clamp(profile.RayLength - distance, 0f, profile.Travel);
            var compressionSpeed = -Vector3.Dot(relative, hit.normal) / alignment;
            // Ограничиваем пиковую нагрузку отдельной опоры при ударе о кромку.
            var maxLoad = massShare * Physics.gravity.magnitude * 4f;
            var normalLoad = Mathf.Clamp((profile.Spring * compression + profile.Damper * compressionSpeed)
                                         * alignment, 0f, maxLoad);
            if (normalLoad < 0.01f)
                return sample;

            sample.Grounded = true;
            sample.Point = hit.point;
            sample.Normal = hit.normal;
            sample.RelativeVelocity = relative;
            sample.NormalLoad = normalLoad;
            sample.Compression = compression;
            sample.SurfaceGrip = hit.collider.TryGetComponent<TrackSurface>(out var surface) ? surface.Grip : 1f;
            return sample;
        }

        private bool IsSupportingSurface(RaycastHit hit, Vector3 up) =>
            hit.rigidbody != Body && Vector3.Dot(hit.normal, up) >= 0.42f;

        private static float CorrAcceleration(float slip, float response, float dt) =>
            slip * Mathf.Min(response, 1f / dt);

        private void OnDrawGizmosSelected()
        {
            if (!drawContacts || profile == null)
                return;

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(
                Body != null ? Body.worldCenterOfMass : transform.TransformPoint(profile.CenterOfMass), 0.09f);
            for (var index = 0; index < profile.StationCount * 2; index++)
            {
                var sample = index < supports.Length ? supports[index] : default;
                var origin =
                    transform.TransformPoint(profile.GetMount(index % profile.StationCount,
                        index >= profile.StationCount));
                Gizmos.color = sample.Grounded ? Color.green : Color.red;
                Gizmos.DrawLine(origin, sample.Grounded ? sample.Point : origin - transform.up * profile.RayLength);
                if (sample.Grounded)
                {
                    Gizmos.DrawSphere(sample.Point, 0.045f);
                    Gizmos.DrawRay(sample.Point, sample.Force / 15000f);
                }
            }
        }
    }
}
