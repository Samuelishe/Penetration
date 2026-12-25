using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Penetration.Combat
{
    [Serializable]
    public sealed class ArmorPlate
    {
        [SerializeField] private string label;
        [SerializeField, Min(.1f)] private float millimeters;
        [SerializeField] private ModuleId module;
        [SerializeField] private bool external;

        public string Label => label;
        public float Millimeters => millimeters;
        public ModuleId Module => module;
        public bool External => external;

        public ArmorPlate(string label, float millimeters, ModuleId module = ModuleId.None, bool external = false)
        {
            this.label = label;
            this.millimeters = millimeters;
            this.module = module;
            this.external = external;
        }

        internal const float RicochetCosine = .24f;
        internal static float Facing(Vector3 direction, Vector3 normal) =>
            Mathf.Clamp01(Vector3.Dot(-direction, normal));

        internal float Effective(float facing) => ArmorResistance.EffectiveThickness(Millimeters, facing);
    }

    internal readonly struct ArmorResistance
    {
        internal readonly HitOutcome Outcome;
        internal readonly float Effective, Margin;

        internal ArmorResistance(float thickness, float facing, float penetration)
        {
            facing = Mathf.Clamp01(facing);
            Effective = EffectiveThickness(thickness, facing);
            Margin = penetration - Effective;
            Outcome = facing < ArmorPlate.RicochetCosine ? HitOutcome.Ricochet :
                Margin < 0f ? HitOutcome.Blocked : HitOutcome.Penetration;
        }

        internal static float EffectiveThickness(float thickness, float facing) =>
            facing > 0f ? thickness / facing : float.PositiveInfinity;
    }

    [Serializable]
    internal struct ArmorBinding
    {
        [SerializeField] internal MeshFilter Surface;
        [SerializeField] internal ArmorPlate Plate;
    }

    public readonly struct CombatContact
    {
        public readonly Collider Collider;
        public readonly CombatVehicle Owner;
        public readonly ArmorPlate Plate;
        public readonly Vector3 Point, Normal;
        public readonly float Distance;
        internal readonly ArmorSurface Surface;
        internal readonly int Triangle;

        public Transform Transform => Surface != null ? Surface.Visual.transform : Collider.transform;

        internal CombatContact(RaycastHit hit)
        {
            Collider = hit.collider;
            Owner = null;
            Plate = null;
            Point = hit.point;
            Normal = hit.normal;
            Distance = hit.distance;
            Surface = null;
            Triangle = 0;
        }

        internal CombatContact(ArmorSurface surface, int triangle, Vector3 point, Vector3 normal, float distance)
        {
            Collider = null;
            Owner = surface.Owner;
            Plate = surface.PlateAt(triangle);
            Point = point;
            Normal = normal;
            Distance = distance;
            Surface = surface;
            Triangle = triangle;
        }
    }

    internal sealed class ArmorModel
    {
        private readonly Transform root;
        private readonly List<ArmorSurface> surfaces = new();
        private float radius;
        internal bool HasSurfaces => surfaces.Count > 0;
        internal IReadOnlyList<ArmorSurface> Surfaces => surfaces;

        internal ArmorModel(Transform root) => this.root = root;

        internal void Add(ArmorSurface surface)
        {
            surfaces.Add(surface);
            var bounds = surface.Visual.GetComponent<MeshRenderer>().bounds;
            // Запас на движение подвески, поворот башни и откат орудия Renault FT.
            radius = Mathf.Max(radius, Vector3.Distance(root.position, bounds.center) + bounds.extents.magnitude + .5f);
        }

        internal void Trace(Ray ray, float distance, HashSet<(CombatVehicle, ArmorPlate)> crossed,
            ref CombatContact closest, ref bool found, Transform excludedAssembly = null)
        {
            var delta = root.position - ray.origin;
            var along = Mathf.Clamp(Vector3.Dot(delta, ray.direction), 0f, found ? closest.Distance : distance);
            if ((delta - along * ray.direction).sqrMagnitude > radius * radius) return;
            foreach (var surface in surfaces)
            {
                if (excludedAssembly != null && surface.Visual.transform.IsChildOf(excludedAssembly)) continue;
                surface.Trace(ray, distance, crossed, ref closest, ref found);
            }
        }
    }

    internal sealed class ArmorSurface
    {
        private sealed class Geometry
        {
            internal readonly Vector3[] Vertices;
            internal readonly int[] Indices, Submeshes;

            internal Geometry(Mesh mesh)
            {
                Vertices = mesh.vertices;
                Indices = mesh.triangles;
                Submeshes = new int[Indices.Length / 3];
                var offset = 0;
                for (var index = 0; index < mesh.subMeshCount; index++)
                {
                    var count = (int)mesh.GetIndexCount(index) / 3;
                    Array.Fill(Submeshes, index, offset, count);
                    offset += count;
                }
            }
        }

        private static readonly Dictionary<Mesh, Geometry> GeometryByMesh = new();
        private readonly Geometry geometry;
        private readonly ArmorPlate[] plates;
        private readonly Bounds bounds;
        internal CombatVehicle Owner { get; }
        internal MeshFilter Visual { get; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearGeometry()
        {
            GeometryByMesh.Clear();
            SceneManager.sceneUnloaded -= ClearSceneGeometry;
            SceneManager.sceneUnloaded += ClearSceneGeometry;
        }

        private static void ClearSceneGeometry(Scene scene) => GeometryByMesh.Clear();

        internal ArmorSurface(CombatVehicle owner, MeshFilter visual, Func<Vector3, Vector3, int, ArmorPlate> select)
        {
            Owner = owner;
            Visual = visual;
            var mesh = visual.sharedMesh;
            if (!GeometryByMesh.TryGetValue(mesh, out var data))
                GeometryByMesh.Add(mesh, data = new Geometry(mesh));
            geometry = data;
            bounds = mesh.bounds;
            var toArmor = owner.transform.worldToLocalMatrix * visual.transform.localToWorldMatrix;
            plates = new ArmorPlate[geometry.Submeshes.Length];
            for (var triangle = 0; triangle < plates.Length; triangle++)
            {
                Read(triangle, out var a, out var b, out var c);
                a = toArmor.MultiplyPoint3x4(a);
                b = toArmor.MultiplyPoint3x4(b);
                c = toArmor.MultiplyPoint3x4(c);
                plates[triangle] = select((a + b + c) / 3f, Vector3.Cross(b - a, c - a).normalized,
                    geometry.Submeshes[triangle]);
            }
        }

        internal ArmorPlate PlateAt(int triangle) => plates[triangle];
        internal Bounds LocalBounds => bounds;
        internal ReadOnlySpan<Vector3> Vertices => geometry.Vertices;
        internal ReadOnlySpan<int> Indices => geometry.Indices;

        internal void Trace(Ray ray, float distance, HashSet<(CombatVehicle, ArmorPlate)> crossed,
            ref CombatContact closest, ref bool found)
        {
            if (!Visual.gameObject.activeInHierarchy ||
                Owner.Damage.Cause == DestructionCause.Ammunition && !Visual.transform.IsChildOf(Owner.transform)) return;
            var inverse = Visual.transform.worldToLocalMatrix;
            var origin = inverse.MultiplyPoint3x4(ray.origin);
            var direction = inverse.MultiplyVector(ray.direction);
            var localRay = new Ray(origin, direction);
            var limit = found ? closest.Distance : distance;
            if (!bounds.IntersectRay(localRay, out var entry) || entry > limit * direction.magnitude) return;

            var normalMatrix = inverse.transpose;
            for (var triangle = 0; triangle < plates.Length; triangle++)
            {
                var plate = plates[triangle];
                if (plate == null || plate.External && crossed != null && crossed.Contains((Owner, plate))) continue;
                Read(triangle, out var a, out var b, out var c);
                if (!Intersect(origin, direction, a, b, c, out var along) || along > limit) continue;
                var normal = normalMatrix.MultiplyVector(Vector3.Cross(b - a, c - a)).normalized;
                if (found && along == limit &&
                    ArmorPlate.Facing(ray.direction, normal) <= ArmorPlate.Facing(ray.direction, closest.Normal))
                    continue;
                limit = along;
                closest = new CombatContact(this, triangle, ray.GetPoint(along), normal, along);
                found = true;
            }
        }

        internal static bool Intersect(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c,
            out float along)
        {
            along = 0f;
            var edgeA = b - a;
            var edgeB = c - a;
            var cross = Vector3.Cross(direction, edgeB);
            var determinant = Vector3.Dot(edgeA, cross);
            if (determinant <= 1e-9f) return false;
            var delta = origin - a;
            var u = Vector3.Dot(delta, cross) / determinant;
            if (u < 0f || u > 1f) return false;
            var other = Vector3.Cross(delta, edgeA);
            var v = Vector3.Dot(direction, other) / determinant;
            if (v < 0f || u + v > 1f) return false;
            along = Vector3.Dot(edgeB, other) / determinant;
            return along >= 0f;
        }

        internal void Read(int triangle, out Vector3 a, out Vector3 b, out Vector3 c)
        {
            var offset = triangle * 3;
            a = geometry.Vertices[geometry.Indices[offset]];
            b = geometry.Vertices[geometry.Indices[offset + 1]];
            c = geometry.Vertices[geometry.Indices[offset + 2]];
        }

        internal int TriangleCount => plates.Length;
    }
}
