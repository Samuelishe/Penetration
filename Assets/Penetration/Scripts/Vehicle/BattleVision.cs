using System.Collections.Generic;
using Penetration.Combat;
using UnityEngine;

namespace Penetration.Vehicle
{
    internal struct BattleContact
    {
        public bool Visible { get; private set; }
        public bool Spotted { get; private set; }
        public Vector3 Position { get; private set; }
        public Vector3 Forward { get; private set; }
        private float expires;

        public bool Remembers(float now) => now < expires;

        public void Update(bool visible, Vector3 position, Vector3 forward, float now, float retention)
        {
            Visible = visible;
            Spotted = visible || Remembers(now);
            if (!visible) return;
            Position = position;
            Forward = forward;
            expires = now + retention;
        }
    }

    internal static class BattleVision
    {
        private static readonly Dictionary<Mesh, Vector3[]> SamplesByMesh = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearSamples() => SamplesByMesh.Clear();

        public static bool CanSee(CombatWorld world, CombatVehicle observer, CombatVehicle target, float range,
            float proximity = 0f)
        {
            var separation = (target.PhysicsPosition - observer.PhysicsPosition).sqrMagnitude;
            if (proximity > 0f && separation <= proximity * proximity) return true;
            var adjustedRange = range * (1f - target.Concealment);
            if (separation > adjustedRange * adjustedRange) return false;

            var origin = observer.PhysicsPosition + observer.PhysicsRotation * observer.Profile.ViewOrigin;
            var physicalPose = Matrix4x4.TRS(target.PhysicsPosition, target.PhysicsRotation, target.transform.lossyScale);
            var correction = physicalPose * target.transform.worldToLocalMatrix;
            foreach (var part in target.SightingMeshes)
            {
                if (part == null || part.sharedMesh == null) continue;
                var matrix = correction * part.transform.localToWorldMatrix;
                foreach (var sample in Samples(part.sharedMesh))
                    if (Open(matrix.MultiplyPoint3x4(sample))) return true;
            }
            return target.SightingMeshes.Length == 0 && Open(physicalPose.MultiplyPoint3x4(Vector3.up));

            bool Open(Vector3 point)
            {
                var segment = point - origin;
                return !world.Trace(origin, segment.normalized, segment.magnitude, observer, out var hit, out _) ||
                       hit.Transform.IsChildOf(target.transform);
            }
        }

        internal static Vector3[] Samples(Mesh mesh)
        {
            if (SamplesByMesh.TryGetValue(mesh, out var cached)) return cached;
            var extents = mesh.bounds.extents;
            var center = mesh.bounds.center;
            var samples = new List<Vector3>(26);
            var vertices = mesh.isReadable ? mesh.vertices : System.Array.Empty<Vector3>();
            var triangles = mesh.isReadable ? mesh.triangles : System.Array.Empty<int>();
            var inverse = new Vector3(1f / Mathf.Max(.01f, extents.x), 1f / Mathf.Max(.01f, extents.y),
                1f / Mathf.Max(.01f, extents.z));
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            for (var z = -1; z <= 1; z++)
            {
                if (x == 0 && y == 0 && z == 0) continue;
                var wanted = center + Vector3.Scale(extents, new Vector3(x, y, z));
                var selected = wanted;
                var best = float.PositiveInfinity;
                foreach (var vertex in vertices) Compare(vertex);
                for (var index = 0; index < triangles.Length; index += 3)
                {
                    var a = vertices[triangles[index]];
                    var b = vertices[triangles[index + 1]];
                    var c = vertices[triangles[index + 2]];
                    Compare((a + b + c) / 3f);
                    Compare((a + b) * .5f);
                    Compare((b + c) * .5f);
                    Compare((c + a) * .5f);
                }
                if (!samples.Exists(point => (point - selected).sqrMagnitude < .000025f))
                    samples.Add(selected);

                void Compare(Vector3 point)
                {
                    var distance = Vector3.Scale(wanted - point, inverse).sqrMagnitude;
                    if (distance >= best) return;
                    selected = point;
                    best = distance;
                }
            }
            cached = samples.ToArray();
            SamplesByMesh.Add(mesh, cached);
            return cached;
        }
    }
}
