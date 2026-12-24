using System.Collections.Generic;
using UnityEngine;

namespace Penetration.Combat
{
    internal sealed class ImpactSurfaces
    {
        internal readonly struct Surface
        {
            public readonly MeshFilter Visual;
            public readonly Vector3 Point, Normal;

            public Surface(MeshFilter visual, Vector3 point, Vector3 normal)
            {
                Visual = visual;
                Point = point;
                Normal = normal;
            }
        }

        private sealed class Geometry
        {
            public readonly Vector3[] Vertices;
            public readonly int[] Triangles;

            public Geometry(Mesh mesh)
            {
                Vertices = mesh.vertices;
                Triangles = mesh.triangles;
            }
        }

        private readonly Dictionary<Mesh, Geometry> geometries = new();
        private readonly List<MeshFilter> candidates = new();
        private readonly List<Vector3> polygon = new(12), clipped = new(12);
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector2> uv = new();
        private readonly List<int> triangles = new();

        public bool Fit(CombatHitZone zone, RaycastHit contact, Vector3 direction, out Surface surface)
        {
            candidates.Clear();
            var root = zone != null ? zone.VisualRoot : contact.collider.transform;
            root.GetComponentsInChildren(false, candidates);
            var exclude = zone == null || zone.Owner.Mount == null ? null :
                root == zone.Owner.transform ? zone.Owner.Mount.Turret :
                root == zone.Owner.Mount.Turret ? zone.Owner.Mount.ElevatingPart : null;

            if (Find(contact.point, direction, .55f, .50f, exclude, out surface)) return true;
            var inward = -contact.normal;
            if (Find(contact.point, inward, .16f, .35f, exclude, out surface)) return true;

            // Триггер может вынести точку на несколько сантиметров за край обшивки.
            var right = Vector3.Cross(contact.normal, Vector3.up).normalized;
            if (right.sqrMagnitude < .01f) right = Vector3.right;
            var up = Vector3.Cross(contact.normal, right);
            const float tolerance = .035f;
            return Find(contact.point + right * tolerance, inward, .16f, .35f, exclude, out surface) ||
                Find(contact.point - right * tolerance, inward, .16f, .35f, exclude, out surface) ||
                Find(contact.point + up * tolerance, inward, .16f, .35f, exclude, out surface) ||
                Find(contact.point - up * tolerance, inward, .16f, .35f, exclude, out surface);
        }

        private bool Find(Vector3 contact, Vector3 direction, float before, float after, Transform exclude,
            out Surface surface)
        {
            surface = default;
            var ray = new Ray(contact - direction * before, direction);
            var distance = before + after;
            foreach (var filter in candidates)
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable || exclude != null && filter.transform.IsChildOf(exclude) ||
                    !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled ||
                    !renderer.bounds.IntersectRay(ray, out var nearby) || nearby > distance)
                    continue;

                var geometry = Read(mesh);
                var inverse = filter.transform.worldToLocalMatrix;
                var localOrigin = inverse.MultiplyPoint3x4(ray.origin);
                var localDirection = inverse.MultiplyVector(direction);
                for (var index = 0; index < geometry.Triangles.Length; index += 3)
                {
                    var first = geometry.Vertices[geometry.Triangles[index]];
                    var edgeA = geometry.Vertices[geometry.Triangles[index + 1]] - first;
                    var edgeB = geometry.Vertices[geometry.Triangles[index + 2]] - first;
                    var cross = Vector3.Cross(localDirection, edgeB);
                    var determinant = Vector3.Dot(edgeA, cross);
                    if (Mathf.Abs(determinant) <= .00000001f) continue;
                    var delta = localOrigin - first;
                    var u = Vector3.Dot(delta, cross) / determinant;
                    if (u < 0f || u > 1f) continue;
                    var other = Vector3.Cross(delta, edgeA);
                    var v = Vector3.Dot(localDirection, other) / determinant;
                    if (v < 0f || u + v > 1f) continue;
                    var along = Vector3.Dot(edgeB, other) / determinant;
                    if (along < 0f || along >= distance) continue;
                    var normal = inverse.transpose.MultiplyVector(Vector3.Cross(edgeA, edgeB)).normalized;
                    if (Vector3.Dot(normal, direction) >= -.025f) continue;
                    distance = along;
                    surface = new Surface(filter, ray.GetPoint(along), normal);
                }
            }
            return surface.Visual != null;
        }

        public Mesh Patch(Surface surface, Vector3 right, Vector2 extents)
        {
            var up = Vector3.Cross(surface.Normal, right);
            var filter = surface.Visual;
            var geometry = Read(filter.sharedMesh);
            var matrix = filter.transform.localToWorldMatrix;
            var inverse = filter.transform.worldToLocalMatrix;
            vertices.Clear();
            uv.Clear();
            triangles.Clear();
            const float depth = .030f;
            for (var offset = 0; offset < geometry.Triangles.Length; offset += 3)
            {
                var a = ToStamp(geometry.Vertices[geometry.Triangles[offset]]);
                var b = ToStamp(geometry.Vertices[geometry.Triangles[offset + 1]]);
                var c = ToStamp(geometry.Vertices[geometry.Triangles[offset + 2]]);
                if (Outside(a.x, b.x, c.x, extents.x) || Outside(a.y, b.y, c.y, extents.y) ||
                    Outside(a.z, b.z, c.z, depth) ||
                    Vector3.Cross(b - a, c - a).normalized.z < .52f)
                    continue;

                polygon.Clear();
                polygon.Add(a);
                polygon.Add(b);
                polygon.Add(c);
                Bound(0, extents.x);
                Bound(1, extents.y);
                Bound(2, depth);
                if (polygon.Count < 3) continue;

                var begin = vertices.Count;
                foreach (var point in polygon)
                {
                    var onSurface = surface.Point + right * point.x + up * point.y + surface.Normal * (point.z + .0012f);
                    vertices.Add(inverse.MultiplyPoint3x4(onSurface));
                    uv.Add(new Vector2(point.x / (2f * extents.x) + .5f, point.y / (2f * extents.y) + .5f));
                }
                for (var index = 1; index + 1 < polygon.Count; index++)
                {
                    triangles.Add(begin);
                    triangles.Add(begin + index);
                    triangles.Add(begin + index + 1);
                }
            }
            return vertices.Count == 0 ? null : CreateMesh("Conforming impact patch");

            Vector3 ToStamp(Vector3 point)
            {
                var delta = matrix.MultiplyPoint3x4(point) - surface.Point;
                return new Vector3(Vector3.Dot(delta, right), Vector3.Dot(delta, up), Vector3.Dot(delta, surface.Normal));
            }
        }

        public Mesh Ground(TerrainCollider terrain, Vector3 position, Vector2 extents, float rotation)
        {
            const int squares = 6;
            var data = terrain.terrainData;
            var origin = terrain.transform.position;
            var axis = Quaternion.AngleAxis(rotation, Vector3.up);
            var localCenter = position - origin;
            if (localCenter.x < extents.x || localCenter.x + extents.x > data.size.x ||
                localCenter.z < extents.y || localCenter.z + extents.y > data.size.z) return null;

            vertices.Clear();
            uv.Clear();
            triangles.Clear();
            for (var z = 0; z <= squares; z++)
            for (var x = 0; x <= squares; x++)
            {
                var u = x / (float)squares;
                var v = z / (float)squares;
                var local = localCenter + axis * new Vector3((2f * u - 1f) * extents.x, 0f, (2f * v - 1f) * extents.y);
                local.y = data.GetInterpolatedHeight(local.x / data.size.x, local.z / data.size.z) + .003f;
                vertices.Add(local);
                uv.Add(new Vector2(u, v));
                if (x == squares || z == squares) continue;
                var i = z * (squares + 1) + x;
                triangles.Add(i);
                triangles.Add(i + squares + 1);
                triangles.Add(i + 1);
                triangles.Add(i + 1);
                triangles.Add(i + squares + 1);
                triangles.Add(i + squares + 2);
            }
            return CreateMesh("Terrain impact patch");
        }

        private static bool Outside(float a, float b, float c, float extent) =>
            a > extent && b > extent && c > extent || a < -extent && b < -extent && c < -extent;

        private void Bound(int axis, float extent)
        {
            Clip(axis, 1f, extent);
            Clip(axis, -1f, extent);
        }

        private void Clip(int axis, float sign, float extent)
        {
            if (polygon.Count == 0) return;
            clipped.Clear();
            var previous = polygon[^1];
            var previousEdge = previous[axis] * sign - extent;
            foreach (var point in polygon)
            {
                var edge = point[axis] * sign - extent;
                if ((previousEdge <= 0f) != (edge <= 0f))
                    clipped.Add(Vector3.LerpUnclamped(previous, point, previousEdge / (previousEdge - edge)));
                if (edge <= 0f) clipped.Add(point);
                previous = point;
                previousEdge = edge;
            }
            polygon.Clear();
            polygon.AddRange(clipped);
        }

        private Geometry Read(Mesh mesh)
        {
            if (!geometries.TryGetValue(mesh, out var data)) geometries.Add(mesh, data = new Geometry(mesh));
            return data;
        }

        private Mesh CreateMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
