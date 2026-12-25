using System.Collections.Generic;
using UnityEngine;

namespace Penetration.Vehicle
{
    // Маленький граф проездов с проверкой ширины корпуса между узлами.
    internal sealed class DuelNavigation
    {
        private readonly PhysicsScene physics;
        private readonly float clearance;
        private readonly Terrain terrain;
        private readonly Transform[] passages;
        private readonly Vector3[] points;
        private readonly float[] distances;
        private readonly int[] previous;
        private readonly bool[] visited;
        private readonly RaycastHit[] obstacles = new RaycastHit[24];

        public DuelNavigation(PhysicsScene physics, Vector3[] points, Terrain terrain = null,
            Transform[] passages = null, float clearance = 1.43f)
        {
            this.physics = physics;
            this.clearance = clearance;
            this.terrain = terrain;
            this.passages = passages ?? System.Array.Empty<Transform>();
            this.points = new Vector3[points.Length + 2];
            points.CopyTo(this.points, 1);
            distances = new float[this.points.Length];
            previous = new int[this.points.Length];
            visited = new bool[this.points.Length];
        }

        public bool TryRoute(Vector3 start, Vector3 goal, out Vector3 next, out int legs,
            List<Vector3> route = null)
        {
            route?.Clear();
            start = Ground(start);
            goal = Ground(goal);
            if (Clear(start, goal))
            {
                next = goal;
                legs = 1;
                route?.Add(goal);
                return true;
            }

            var destination = points.Length - 1;
            points[0] = start;
            points[destination] = goal;
            System.Array.Fill(distances, float.PositiveInfinity);
            System.Array.Fill(previous, -1);
            System.Array.Clear(visited, 0, visited.Length);
            distances[0] = 0f;
            next = start;
            legs = 0;

            while (true)
            {
                var current = -1;
                var best = float.PositiveInfinity;
                for (var index = 0; index < points.Length; index++)
                    if (!visited[index] && distances[index] < best)
                    {
                        current = index;
                        best = distances[index];
                    }

                if (current < 0) return false;
                if (current == destination) break;
                visited[current] = true;

                for (var index = 1; index < points.Length; index++)
                {
                    if (visited[index]) continue;
                    var length = Vector3.Distance(points[current], points[index]);
                    var candidate = best + length + .35f;
                    if (candidate >= distances[index] || !Clear(points[current], points[index])) continue;
                    distances[index] = candidate;
                    previous[index] = current;
                }
            }

            for (var node = destination; node != 0; node = previous[node])
            {
                next = points[node];
                legs++;
                route?.Add(next);
            }

            route?.Reverse();
            return true;
        }

        private bool Clear(Vector3 start, Vector3 end)
        {
            // Запас к полуширине учитывает дугу длинного корпуса при сходе с прямой.
            var along = Vector3.ProjectOnPlane(end - start, Vector3.up);
            if (along.sqrMagnitude < .0025f) return true;
            foreach (var passage in passages)
            {
                var entry = passage.InverseTransformPoint(start);
                var exit = passage.InverseTransformPoint(end);
                if (entry.z * exit.z >= 0f) continue;
                var crossing = Mathf.Lerp(entry.x, exit.x, entry.z / (entry.z - exit.z));
                if (Mathf.Abs(crossing) > 3f) continue;
                if (clearance > 1.8f) return false;
                // В воротах длинный корпус должен уже смотреть вдоль проезда.
                var alignment = Mathf.Abs(Vector3.Dot(along.normalized, passage.forward));
                if (Mathf.Abs(crossing) > 1.27f || alignment < .94f) return false;
            }

            var sections = terrain == null ? 1 : Mathf.CeilToInt(along.magnitude / 4f);
            var sectionStart = start;
            for (var section = 1; section <= sections; section++)
            {
                var point = Ground(Vector3.Lerp(start, end, (float)section / sections));
                var segment = point - sectionStart;
                // Для проезда проверяем подъём и спуск между опорами, а также ширину прохода.
                if (Mathf.Abs(segment.y) > .30f * Vector3.ProjectOnPlane(segment, Vector3.up).magnitude)
                    return false;
                var count = physics.SphereCast(sectionStart + Vector3.up * 1.63f, clearance, segment.normalized,
                    obstacles, segment.magnitude, Physics.DefaultRaycastLayers & Penetration.Combat.CombatCover.MovementLayers,
                    QueryTriggerInteraction.Ignore);
                for (var index = 0; index < count; index++)
                {
                    var collider = obstacles[index].collider;
                    if (collider.attachedRigidbody == null && collider is not TerrainCollider) return false;
                }

                sectionStart = point;
            }

            return true;
        }

        internal Vector3 Ground(Vector3 point)
        {
            if (terrain != null) point.y = terrain.SampleHeight(point) + terrain.transform.position.y;
            return point;
        }

        internal Vector3 SurfaceUp(Vector3 point)
        {
            if (terrain == null) return Vector3.up;
            var offset = point - terrain.transform.position;
            var size = terrain.terrainData.size;
            return terrain.terrainData.GetInterpolatedNormal(Mathf.Clamp01(offset.x / size.x),
                Mathf.Clamp01(offset.z / size.z));
        }
    }

    internal static class DuelTrackDriver
    {
        public static TrackCommand Drive(Vector3 position, Vector3 forward, Vector3 waypoint, float throttle,
            bool allowReverse = false)
        {
            var reverse = allowReverse && Vector3.Angle(forward, waypoint - position) > 151f;
            return DriveLeg(position, forward, waypoint, throttle, reverse);
        }

        public static TrackCommand DriveLeg(Vector3 position, Vector3 forward, Vector3 waypoint, float throttle,
            bool reverse)
        {
            var direction = Vector3.ProjectOnPlane(waypoint - position, Vector3.up);
            if (direction.sqrMagnitude < .9f * .9f) return default;
            var heading = Vector3.ProjectOnPlane(reverse ? -forward : forward, Vector3.up);
            var angle = Vector3.SignedAngle(heading, direction, Vector3.up);
            if (Mathf.Abs(angle) > 43f)
                return TrackCommand.Mix(0f, Mathf.Clamp(angle / 78f, -.83f, .83f));
            var speed = Mathf.Lerp(throttle, throttle * .54f, Mathf.Abs(angle) / 43f);
            speed *= Mathf.Lerp(.62f, 1f, Mathf.InverseLerp(1.2f, 5.5f, direction.magnitude));
            var turn = Mathf.Clamp(angle / 39f, -.78f, .78f);
            return reverse ? TrackCommand.FromPlayerInput(-speed, -turn) : TrackCommand.FromPlayerInput(speed, turn);
        }
    }
}
