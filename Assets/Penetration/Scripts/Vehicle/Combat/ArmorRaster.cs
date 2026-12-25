using System;
using System.Collections.Generic;
using UnityEngine;

namespace Penetration.Combat
{
    internal enum ArmorViewMode { Armor, Modules, Crew }

    internal sealed class ArmorRaster : IDisposable
    {
        internal const int Width = 480;
        internal const int Height = 336;
        private const int Pixels = Width * Height;
        internal const float Borderline = 5f;
        internal static readonly Color32 Penetration = new(98, 169, 132, 255);
        internal static readonly Color32 Marginal = new(221, 176, 97, 255);
        internal static readonly Color32 Blocked = new(184, 104, 88, 255);
        internal static readonly Color32 Ricochet = new(118, 142, 190, 255);
        internal static readonly Color32 External = new(144, 163, 154, 255);
        private static readonly Color32[] ComponentColors = {
            new(204, 159, 97, 255), new(114, 165, 158, 255), new(171, 139, 185, 255),
            new(214, 128, 100, 255), new(148, 170, 111, 255)
        };
        private static readonly int[] BoxTriangles = {
            0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, 0, 2, 6, 0, 6, 4,
            1, 5, 7, 1, 7, 3, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6
        };

        internal readonly struct Inspection
        {
            public readonly ArmorPlate Plate;
            public readonly HitOutcome Outcome;
            public readonly float Facing, Effective, Margin, Spent;
            public readonly bool ExternalFirst;

            public Inspection(ArmorPlate plate, HitOutcome outcome, float facing, ArmorResistance resistance,
                float spent, bool externalFirst)
            {
                Plate = plate;
                Outcome = outcome;
                Facing = facing;
                Effective = resistance.Effective;
                Margin = resistance.Margin;
                Spent = spent;
                ExternalFirst = externalFirst;
            }
        }

        private struct Contact
        {
            public ArmorPlate Plate;
            public float Depth, Facing;
            public int Component;

            public readonly bool Precedes(Contact other) =>
                (other.Plate == null && other.Component == 0) || Depth < other.Depth ||
                Depth == other.Depth && Facing > other.Facing;
        }

        private readonly Contact[] main = new Contact[Pixels];
        private readonly Dictionary<ArmorPlate, Contact[]> externalLayers = new();
        private readonly HashSet<(CombatVehicle, ArmorPlate)> crossed = new();
        private readonly Color32[] colors = new Color32[Pixels];
        private readonly Color32[] display = new Color32[Pixels];
        private readonly Contact[] interiors = new Contact[Pixels];
        private readonly Vector3[] corners = new Vector3[8];
        private readonly List<Inspection> stages = new();
        private readonly List<DamageContact> contacts = new();
        private readonly List<DamageContact> hover = new();
        private Contact[] layers = Array.Empty<Contact>();
        private Vector3[] projected = Array.Empty<Vector3>();
        private ArmorModel model;
        private Quaternion rotation;
        private Matrix4x4 view;
        private Vector3 center;
        private float scale, minDepth, distance;

        public Texture2D Image { get; } = new(Width, Height, TextureFormat.RGBA32, false)
            { name = "Armor collision view", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        internal IReadOnlyList<Inspection> Stages => stages;
        internal IReadOnlyList<DamageContact> Components => contacts;

        internal void Project(ArmorModel target, Quaternion angle)
        {
            if (model != target) externalLayers.Clear();
            model = target;
            rotation = angle;
            view = Matrix4x4.Rotate(Quaternion.Inverse(angle));
            Array.Clear(main, 0, main.Length);
            foreach (var layer in externalLayers.Values) Array.Clear(layer, 0, layer.Length);

            var min = Vector3.positiveInfinity;
            var max = Vector3.negativeInfinity;
            foreach (var surface in target.Surfaces)
            {
                var matrix = view * surface.Visual.transform.localToWorldMatrix;
                var bounds = surface.LocalBounds;
                var origin = matrix.MultiplyPoint3x4(bounds.center);
                var size = bounds.extents;
                var extent = new Vector3(Extent(0), Extent(1), Extent(2));
                min = Vector3.Min(min, origin - extent);
                max = Vector3.Max(max, origin + extent);

                float Extent(int row) => Mathf.Abs(matrix[row, 0]) * size.x +
                    Mathf.Abs(matrix[row, 1]) * size.y + Mathf.Abs(matrix[row, 2]) * size.z;
            }
            center = (max + min) * .5f;
            scale = .86f * Mathf.Min(Width / (max.x - min.x), Height / (max.y - min.y));
            minDepth = min.z - .25f;
            distance = max.z - minDepth + .25f;
            var direction = angle * Vector3.forward;
            foreach (var surface in target.Surfaces) DrawSurface(surface, direction);
            if (layers.Length < externalLayers.Count + 1) layers = new Contact[externalLayers.Count + 1];
        }

        private void DrawSurface(ArmorSurface surface, Vector3 direction)
        {
            var transform = surface.Visual.transform;
            var matrix = view * transform.localToWorldMatrix;
            var normalMatrix = transform.worldToLocalMatrix.transpose;
            var vertices = surface.Vertices;
            var indices = surface.Indices;
            if (projected.Length < vertices.Length) projected = new Vector3[vertices.Length];
            for (var index = 0; index < vertices.Length; index++)
            {
                var vertex = matrix.MultiplyPoint3x4(vertices[index]);
                projected[index] = new Vector3((vertex.x - center.x) * scale + Width * .5f,
                    (vertex.y - center.y) * scale + Height * .5f, vertex.z);
            }

            ArmorPlate previous = null;
            var buffer = main;
            for (var triangle = 0; triangle < surface.TriangleCount; triangle++)
            {
                var plate = surface.PlateAt(triangle);
                if (plate == null) continue;
                var i = triangle * 3;
                var a = indices[i];
                var b = indices[i + 1];
                var c = indices[i + 2];
                var normal = normalMatrix.MultiplyVector(
                    Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a])).normalized;
                var facing = ArmorPlate.Facing(direction, normal);
                if (facing <= 0f) continue;
                if (plate != previous)
                {
                    buffer = main;
                    if (plate.External && !externalLayers.TryGetValue(plate, out buffer))
                        externalLayers.Add(plate, buffer = new Contact[Pixels]);
                    previous = plate;
                }
                DrawTriangle(projected[a], projected[b], projected[c],
                    new Contact { Plate = plate, Facing = facing }, buffer);
            }
        }

        private static void DrawTriangle(Vector3 a, Vector3 b, Vector3 c, Contact hit, Contact[] buffer)
        {
            var area = Edge(a, b, c.x, c.y);
            if (Mathf.Abs(area) < .0001f) return;
            var left = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - .5f));
            var right = Mathf.Min(Width - 1, Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - .5f));
            var bottom = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) - .5f));
            var top = Mathf.Min(Height - 1, Mathf.FloorToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - .5f));
            var inverseArea = 1f / area;
            for (var y = bottom; y <= top; y++)
            for (var x = left; x <= right; x++)
            {
                var u = Edge(b, c, x + .5f, y + .5f) * inverseArea;
                if (u < 0f) continue;
                var v = Edge(c, a, x + .5f, y + .5f) * inverseArea;
                var w = 1f - u - v;
                if (v < 0f || w < 0f) continue;
                hit.Depth = u * a.z + v * b.z + w * c.z;
                var pixel = y * Width + x;
                if (hit.Precedes(buffer[pixel])) buffer[pixel] = hit;
            }
        }

        private static float Edge(Vector3 a, Vector3 b, float x, float y) =>
            (b.x - a.x) * (y - a.y) - (b.y - a.y) * (x - a.x);

        internal void Shade(float penetration, ArmorViewMode mode = ArmorViewMode.Armor, DamageLayout layout = null)
        {
            if (mode != ArmorViewMode.Armor && layout != null) ProjectInteriors(mode, layout);
            for (var pixel = 0; pixel < Pixels; pixel++)
            {
                var count = 0;
                if (main[pixel].Plate != null) layers[count++] = main[pixel];
                foreach (var buffer in externalLayers.Values)
                {
                    var contact = buffer[pixel];
                    if (contact.Plate == null) continue;
                    var where = count++;
                    while (where > 0 && contact.Precedes(layers[where - 1]))
                    {
                        layers[where] = layers[where - 1];
                        where--;
                    }
                    layers[where] = contact;
                }

                var result = default(Inspection);
                var energy = penetration;
                for (var index = 0; index < count; index++)
                {
                    var hit = layers[index];
                    result = Evaluate(hit.Plate, hit.Facing, ref energy, penetration, layers[0].Plate.External);
                    if (result.Outcome != HitOutcome.ExternalModule) break;
                }
                colors[pixel] = mode == ArmorViewMode.Armor
                    ? result.Plate == null ? default : ColorFor(result, layers[0].Facing)
                    : InteriorColor(interiors[pixel], count == 0 ? default : layers[0]);
            }
            SmoothIsolatedPixels();
            Image.SetPixels32(display);
            Image.Apply(false);
        }

        internal Inspection Inspect(Vector2 viewport, float penetration, DamageLayout layout = null,
            Ammunition ammunition = default)
        {
            stages.Clear();
            contacts.Clear();
            if (model == null) return default;
            var ray = RayAt(viewport);
            var energy = penetration;
            var result = default(Inspection);
            crossed.Clear();
            while (true)
            {
                var hit = default(CombatContact);
                var found = false;
                model.Trace(ray, distance, crossed, ref hit, ref found);
                if (!found) return result;
                var firstWasExternal = result.ExternalFirst || (result.Plate == null && hit.Plate.External);
                result = Evaluate(hit.Plate, ArmorPlate.Facing(ray.direction, hit.Normal), ref energy, penetration,
                    firstWasExternal);
                stages.Add(result);
                if (result.Outcome != HitOutcome.ExternalModule)
                {
                    if (layout != null && result.Outcome == HitOutcome.Penetration)
                    {
                        var resistance = new ArmorResistance(hit.Plate.Millimeters, result.Facing, energy);
                        layout.Collect(hit.Point + ray.direction * .001f, ray.direction,
                            layout.Reach(ammunition, resistance), contacts);
                    }
                    return result;
                }
                crossed.Add((hit.Owner, hit.Plate));
            }
        }

        internal DamageContact? InspectComponent(Vector2 viewport, DamageLayout layout, bool crew)
        {
            var ray = RayAt(viewport);
            layout.Collect(ray.origin, ray.direction, distance, hover);
            foreach (var item in hover)
                if (item.Crew == crew) return item;
            return null;
        }

        private Ray RayAt(Vector2 viewport)
        {
            var local = new Vector3(center.x + (viewport.x - .5f) * Width / scale,
                center.y + (viewport.y - .5f) * Height / scale, minDepth);
            return new Ray(rotation * local, rotation * Vector3.forward);
        }

        private void ProjectInteriors(ArmorViewMode mode, DamageLayout layout)
        {
            Array.Clear(interiors, 0, interiors.Length);
            if (mode == ArmorViewMode.Crew)
            {
                for (var index = 0; index < layout.Profile.Crew.Length; index++)
                    DrawBox(layout.Profile.Crew[index].Volume, index + 1);
                return;
            }
            for (var index = 0; index < layout.Profile.Modules.Length; index++)
                foreach (var box in layout.Profile.Modules[index].Volumes) DrawBox(box, index + 1);

            void DrawBox(LocalHitBox box, int index)
            {
                var matrix = view * layout.Matrix(box);
                for (var i = 0; i < 8; i++)
                {
                    var signed = new Vector3((i & 1) == 0 ? -.5f : .5f, (i & 2) == 0 ? -.5f : .5f,
                        (i & 4) == 0 ? -.5f : .5f);
                    var point = matrix.MultiplyPoint3x4(box.Center + Vector3.Scale(signed, box.Size));
                    corners[i] = new Vector3((point.x - center.x) * scale + Width * .5f,
                        (point.y - center.y) * scale + Height * .5f, point.z);
                }
                for (var face = 0; face < BoxTriangles.Length; face += 3)
                {
                    var a = corners[BoxTriangles[face]];
                    var b = corners[BoxTriangles[face + 1]];
                    var c = corners[BoxTriangles[face + 2]];
                    var normal = Vector3.Cross(b - a, c - a);
                    normal.z /= scale;
                    var facing = Mathf.Abs(Vector3.Dot(normal.normalized, new Vector3(.33f, .65f, .68f)));
                    DrawTriangle(a, b, c, new Contact { Component = index, Facing = facing }, interiors);
                }
            }
        }

        private static Inspection Evaluate(ArmorPlate plate, float facing, ref float energy, float initial, bool outer)
        {
            var resistance = new ArmorResistance(plate.Millimeters, facing, energy);
            var spent = initial - energy;
            var outcome = resistance.Outcome;
            if (plate.External && outcome == HitOutcome.Penetration)
            {
                energy = resistance.Margin;
                outcome = HitOutcome.ExternalModule;
            }
            return new Inspection(plate, outcome, facing, resistance, spent, outer);
        }

        private static Color32 ColorFor(Inspection result, float face)
        {
            var color = result.Outcome switch
            {
                HitOutcome.Ricochet => Ricochet,
                HitOutcome.ExternalModule => External,
                _ when Mathf.Abs(result.Margin) <= Borderline => Marginal,
                HitOutcome.Penetration => Penetration,
                _ => Blocked
            };
            if (result.ExternalFirst && result.Outcome != HitOutcome.ExternalModule)
                color = Color32.Lerp(color, External, .32f);
            return Tone(color, face);
        }

        private static Color32 InteriorColor(Contact hit, Contact armor)
        {
            if (hit.Component > 0)
                return Tone(ComponentColors[(hit.Component - 1) % ComponentColors.Length], hit.Facing);
            if (armor.Plate == null) return default;
            var color = armor.Plate.External ? new Color32(87, 103, 95, 148) : new Color32(95, 121, 106, 159);
            return Tone(color, armor.Facing);
        }

        private static Color32 Tone(Color32 color, float facing)
        {
            // Квантуем световой тон. Одиночные пиксели мелких выступов проще приглушить без размытия целых листов.
            var tone = .78f + Mathf.Round(facing * 5f) * .044f;
            return new Color32((byte)(color.r * tone), (byte)(color.g * tone), (byte)(color.b * tone), color.a);
        }

        private void SmoothIsolatedPixels()
        {
            System.Array.Copy(colors, display, colors.Length);
            for (var y = 1; y < Height - 1; y++)
            for (var x = 1; x < Width - 1; x++)
            {
                var pixel = y * Width + x;
                var neighbor = colors[pixel - 1];
                if (!neighbor.Equals(colors[pixel]) && neighbor.Equals(colors[pixel + 1]) &&
                    neighbor.Equals(colors[pixel - Width]) && neighbor.Equals(colors[pixel + Width]))
                    display[pixel] = neighbor;
            }
        }

        public void Dispose() => UnityEngine.Object.Destroy(Image);
    }
}
