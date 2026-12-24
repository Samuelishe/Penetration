using System;
using System.Linq;
using UnityEngine;

namespace Penetration.Vehicle
{
    [RequireComponent(typeof(TrackedVehicle))]
    public sealed class RenaultFTVisuals : MonoBehaviour
    {
        [Serializable]
        public struct Paint
        {
            public Material Armour, Fittings, Casting;
        }

        [SerializeField] private Paint[] paints = Array.Empty<Paint>();

        private TrackedVehicle vehicle;
        private Part turret, gun;
        private Belt left, right;
        private MeshRenderer[] painted;
        private Material[][] originalSlots;
        private int paintIndex;
        private float yaw, elevation;

        public float LeftPhase => left.Phase;
        public float RightPhase => right.Phase;
        public int PaintIndex => paintIndex;
        public float TurretYaw => yaw;
        public float GunElevation => elevation;

        public void Configure(Paint[] finishes) => paints = finishes;

        private void Awake()
        {
            vehicle = GetComponent<TrackedVehicle>();
            var parts = GetComponentsInChildren<Transform>();
            turret = new Part(transform, parts.Single(part => part.name == "Turret_Yaw"));
            gun = new Part(transform, parts.Single(part => part.name == "Gun_Pitch_SA18"));
            left = new Belt(transform, parts, "L", false);
            right = new Belt(transform, parts, "R", true);
            if (paints.Length == 0)
                return;
            painted = GetComponentsInChildren<MeshRenderer>().Where(renderer =>
                renderer.sharedMaterials.Any(material => PaintSlot(material) >= 0)).ToArray();
            originalSlots = painted.Select(renderer => renderer.sharedMaterials).ToArray();
        }

        public void CyclePaint()
        {
            if (paints.Length < 2)
                return;
            paintIndex = (paintIndex + 1) % paints.Length;
            var finish = paints[paintIndex];
            for (var renderer = 0; renderer < painted.Length; renderer++)
            {
                var slots = originalSlots[renderer];
                var replaced = new Material[slots.Length];
                for (var slot = 0; slot < slots.Length; slot++)
                    replaced[slot] = PaintSlot(slots[slot]) switch
                    {
                        0 => finish.Armour,
                        1 => finish.Fittings,
                        2 => finish.Casting,
                        _ => slots[slot]
                    };
                painted[renderer].sharedMaterials = replaced;
            }
        }

        private int PaintSlot(Material material) => material == paints[0].Armour ? 0 :
            material == paints[0].Fittings ? 1 : material == paints[0].Casting ? 2 : -1;

        public void FollowView(Vector3 worldDirection, float seconds)
        {
            var view = transform.InverseTransformDirection(worldDirection);
            var horizontal = new Vector2(view.x, view.z).magnitude;
            if (horizontal > .001f)
            {
                var wantedYaw = Mathf.Atan2(view.x, view.z) * Mathf.Rad2Deg;
                yaw = Mathf.DeltaAngle(0f, Mathf.MoveTowardsAngle(yaw, wantedYaw, 38f * seconds));
            }
            var wantedElevation = Mathf.Atan2(view.y, horizontal) * Mathf.Rad2Deg;
            elevation = Mathf.MoveTowards(elevation, Mathf.Clamp(wantedElevation, -7f, 28f), 24f * seconds);
            turret.Rotate(Vector3.up, yaw);
            gun.Rotate(Vector3.right, -elevation);
        }

        public void ResetMotion()
        {
            yaw = elevation = 0f;
            turret.Rotate(Vector3.up, 0f);
            gun.Rotate(Vector3.right, 0f);
            left.Reset();
            right.Reset();
        }

        private void LateUpdate() => Animate(Time.deltaTime);

        internal void Animate(float seconds)
        {
            left.Update(vehicle, vehicle.LeftTrack, seconds);
            right.Update(vehicle, vehicle.RightTrack, seconds);
        }

        private readonly struct Part
        {
            public readonly Transform Node;
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;
            private readonly Vector3 localPosition;
            private readonly Quaternion localRotation;
            private readonly Quaternion rootAxes;

            public Part(Transform root, Transform node)
            {
                Node = node;
                Position = root.InverseTransformPoint(node.position);
                Rotation = Quaternion.Inverse(root.rotation) * node.rotation;
                localPosition = node.localPosition;
                localRotation = node.localRotation;
                rootAxes = Quaternion.Inverse(node.parent.rotation) * root.rotation;
            }

            public void Rotate(Vector3 rootAxis, float angle) =>
                Node.localRotation = Quaternion.AngleAxis(angle, rootAxes * rootAxis) * localRotation;

            public void Deflect(float metres) => Node.localPosition = localPosition + rootAxes * Vector3.up * metres;
        }

        private sealed class Belt
        {
            private readonly Transform root;
            private readonly bool right;
            private readonly Part[] links, bogies, roadWheels, returnWheels;
            private readonly Part idler, sprocket, spring;
            private readonly Vector3 springScale;
            private readonly int springAxis;
            private readonly float[] spans;
            private readonly float length;
            private float speed;
            private double wheelDistance;
            public float Phase { get; private set; }

            public Belt(Transform root, Transform[] nodes, string side, bool right)
            {
                this.root = root;
                this.right = right;
                links = Find(nodes, $"Track_{side}_Link_");
                bogies = Find(nodes, $"Bogie_{side}_", node => node.name.Length == 9);
                roadWheels = Find(nodes, $"RoadWheel_{side}_");
                returnWheels = Find(nodes, $"ReturnRoller_{side}_");
                idler = new Part(root, nodes.Single(node => node.name == $"Idler_{side}"));
                sprocket = new Part(root, nodes.Single(node => node.name == $"Sprocket_{side}"));
                spring = new Part(root, nodes.Single(node => node.name == $"Spring_{side}"));
                springScale = spring.Node.localScale;
                var up = spring.Node.InverseTransformDirection(root.up);
                springAxis = Mathf.Abs(up.x) > Mathf.Abs(up.y)
                    ? (Mathf.Abs(up.x) > Mathf.Abs(up.z) ? 0 : 2)
                    : (Mathf.Abs(up.y) > Mathf.Abs(up.z) ? 1 : 2);
                spans = new float[links.Length + 1];
                for (var index = 0; index < links.Length; index++)
                    spans[index + 1] = spans[index] + Vector3.Distance(links[index].Position,
                        links[(index + 1) % links.Length].Position);
                length = spans[^1];
            }

            private Part[] Find(Transform[] nodes, string prefix, Func<Transform, bool> filter = null) =>
                nodes.Where(node => node.name.StartsWith(prefix, StringComparison.Ordinal) &&
                        (filter == null || filter(node)))
                    .OrderBy(node => node.name).Select(node => new Part(root, node)).ToArray();

            public void Reset()
            {
                speed = Phase = 0f;
                wheelDistance = 0d;
            }

            public void Update(TrackedVehicle vehicle, TrackedVehicle.TrackState track, float seconds)
            {
                var target = track.Contacts == 0 ? track.BeltSpeed :
                    track.GroundSpeed + Mathf.Clamp(track.BeltSpeed - track.GroundSpeed, -.9f, .9f) * .55f;
                speed = Mathf.MoveTowards(speed, target, 11f * seconds);
                var distance = speed * seconds;
                Phase = Mathf.Repeat(Phase + distance, length);
                wheelDistance += distance;

                foreach (var bogie in bogies)
                    bogie.Deflect(Deflection(vehicle, bogie.Position.z));
                foreach (var wheel in roadWheels)
                    Spin(wheel, .127f);
                foreach (var wheel in returnWheels)
                    Spin(wheel, .080f);
                Spin(idler, .50f);
                Spin(sprocket, .40f);

                var scale = springScale;
                scale[springAxis] *= 1f - Deflection(vehicle, spring.Position.z) / .47f;
                spring.Node.localScale = scale;

                for (var index = 0; index < links.Length; index++)
                {
                    var sample = spans[index] + Phase;
                    var position = Sample(sample);
                    var lowerRun = 1f - Mathf.InverseLerp(.13f, .47f, position.y);
                    position.y += lowerRun * Deflection(vehicle, position.z);
                    var restDirection = Sample(spans[index] + .05f) - Sample(spans[index] - .05f);
                    var direction = Sample(sample + .05f) - Sample(sample - .05f);
                    var bend = Quaternion.AngleAxis(Vector3.SignedAngle(restDirection, direction, Vector3.right), Vector3.right);
                    links[index].Node.SetPositionAndRotation(root.TransformPoint(position),
                        root.rotation * bend * links[index].Rotation);
                }
            }

            private void Spin(Part wheel, float radius) => wheel.Rotate(Vector3.right, (float)(wheelDistance / radius * Mathf.Rad2Deg % 360d));

            private Vector3 Sample(float distance)
            {
                distance = Mathf.Repeat(distance, length);
                var index = Array.BinarySearch(spans, distance);
                if (index < 0)
                    index = ~index - 1;
                index = Mathf.Min(index, links.Length - 1);
                return Vector3.Lerp(links[index].Position, links[(index + 1) % links.Length].Position,
                    Mathf.InverseLerp(spans[index], spans[index + 1], distance));
            }

            private float Deflection(TrackedVehicle vehicle, float longitudinal)
            {
                var profile = vehicle.Profile;
                var requested = 0f;
                var weights = 0f;
                var nominal = vehicle.Body.mass * Physics.gravity.magnitude / (vehicle.SupportCount * profile.Spring);
                for (var index = 0; index < profile.StationCount; index++)
                {
                    var gap = Mathf.Abs(longitudinal - profile.GetMount(index, right).z);
                    var weight = Mathf.Max(0f, 1f - gap / .77f);
                    var support = vehicle.GetSupport(index + (right ? profile.StationCount : 0));
                    requested += weight * (support.Grounded ? support.Compression - nominal : -.09f);
                    weights += weight;
                }
                return weights < .001f ? 0f : Mathf.Clamp(requested / weights, -.085f, .19f);
            }
        }
    }
}
