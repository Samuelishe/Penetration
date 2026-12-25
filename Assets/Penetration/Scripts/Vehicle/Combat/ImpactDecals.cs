using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Penetration.Combat
{
    internal sealed class ImpactDecals
    {
        internal const int VehicleLimit = 18;
        private const int EnvironmentLimit = 32;
        private static readonly int Stamp = Shader.PropertyToID("_Stamp");

        private readonly struct Decal
        {
            public readonly MeshRenderer Renderer;
            public readonly Mesh Mesh;

            public Decal(MeshRenderer renderer, Mesh mesh)
            {
                Renderer = renderer;
                Mesh = mesh;
            }

            public void Remove()
            {
                if (Renderer != null)
                {
                    Renderer.enabled = false;
                    Object.Destroy(Renderer.gameObject);
                }
                Object.Destroy(Mesh);
            }
        }

        private readonly ImpactSurfaces surfaces = new();
        private readonly Material material;
        private readonly MaterialPropertyBlock properties = new();
        private readonly Dictionary<CombatVehicle, Queue<Decal>> vehicles = new();
        private readonly Queue<Decal> environment = new();
        private readonly HashSet<CombatVehicle> hidden = new();

        public ImpactDecals()
        {
            var shader = Resources.Load<Shader>("ImpactMark");
            if (shader != null && shader.isSupported) material = new Material(shader);
        }

        internal int Count(CombatVehicle vehicle) =>
            vehicles.TryGetValue(vehicle, out var marks) ? marks.Count : 0;

        internal Vector3 RecentPosition(CombatVehicle vehicle)
        {
            var position = vehicle.transform.position;
            if (!vehicles.TryGetValue(vehicle, out var marks)) return position;
            foreach (var mark in marks)
                if (mark.Renderer != null) position = mark.Renderer.bounds.center;
            return position;
        }

        public void Add(Shot shot, HitOutcome result, CombatContact contact,
            out Vector3 position, out Vector3 normal)
        {
            position = contact.Point;
            normal = contact.Normal;
            if (material == null) return;
            var variation = new System.Random(unchecked(shot.Id * 16777619));
            var seed = (float)variation.NextDouble();
            var angle = 360f * (float)variation.NextDouble();
            var scale = Mathf.Lerp(.86f, 1.15f, (float)variation.NextDouble());
            var highExplosive = shot.Ammunition.Appearance == AmmunitionAppearance.HighExplosive;
            var style = result switch
            {
                HitOutcome.Penetration or HitOutcome.Destroyed or HitOutcome.ExternalModule => 0,
                HitOutcome.Ricochet => 2,
                HitOutcome.Terrain => 3,
                _ => 1
            };

            if (contact.Collider is TerrainCollider terrain)
            {
                var ground = surfaces.Ground(terrain, position, Vector2.one * (.22f * scale), angle);
                if (ground != null) Add(ground, terrain.transform, null, 4, seed, highExplosive);
                return;
            }
            if (!surfaces.Fit(contact, shot.Direction, out var surface)) return;

            position = surface.Point;
            normal = surface.Normal;
            var along = Vector3.ProjectOnPlane(shot.Direction, normal);
            if (style != 2 || along.sqrMagnitude < .005f)
                along = Vector3.ProjectOnPlane(surface.Visual.transform.right, normal);
            if (along.sqrMagnitude < .005f) along = Vector3.Cross(normal, Vector3.up);
            if (along.sqrMagnitude < .005f) along = Vector3.Cross(normal, Vector3.right);
            var rotated = Quaternion.AngleAxis(style == 2 ? seed * 14f - 7f : angle, normal) * along.normalized;
            var extents = style == 2 ? new Vector2(.255f, .075f) :
                Vector2.one * (highExplosive ? .24f : style == 0 ? .155f : .145f);
            var patch = surfaces.Patch(surface, rotated, extents * scale);
            if (patch != null) Add(patch, surface.Visual.transform, contact.Owner, style, seed, highExplosive);
        }

        private void Add(Mesh mesh, Transform parent, CombatVehicle vehicle, int style, float seed, bool highExplosive)
        {
            Queue<Decal> marks;
            if (vehicle == null) marks = environment;
            else if (!vehicles.TryGetValue(vehicle, out marks))
                vehicles.Add(vehicle, marks = new Queue<Decal>(VehicleLimit));
            if (marks.Count >= (vehicle == null ? EnvironmentLimit : VehicleLimit)) marks.Dequeue().Remove();
            var node = new GameObject("Impact decal");
            node.transform.SetParent(parent, false);
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = vehicle == null || vehicle.BattleVisible && !hidden.Contains(vehicle);
            properties.SetVector(Stamp, new Vector4(style, seed, highExplosive ? 1f : 0f, 0f));
            renderer.SetPropertyBlock(properties);
            marks.Enqueue(new Decal(renderer, mesh));
        }

        public void SetVisible(CombatVehicle vehicle, bool visible)
        {
            if (visible) hidden.Remove(vehicle);
            else hidden.Add(vehicle);
            if (!vehicles.TryGetValue(vehicle, out var marks)) return;
            foreach (var mark in marks)
                if (mark.Renderer != null) mark.Renderer.enabled = visible && vehicle.BattleVisible;
        }

        public void Clear()
        {
            foreach (var marks in vehicles.Values) Clear(marks);
            vehicles.Clear();
            Clear(environment);
        }

        private static void Clear(Queue<Decal> marks)
        {
            while (marks.Count > 0) marks.Dequeue().Remove();
        }

        public void Dispose()
        {
            Clear();
            if (material != null) Object.Destroy(material);
        }
    }
}
