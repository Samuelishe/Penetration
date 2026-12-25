using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Penetration.Combat
{
    internal sealed class ArmorRangeDisplay : MonoBehaviour
    {
        private CombatWorld world;
        private CombatVehicle player;
        private Camera lens;
        private Material material;
        private Mesh highlight;
        private ArmorSurface surface;
        private ArmorPlate plate;
        private float facing;
        private bool shown;

        internal void Configure(CombatWorld combatWorld, CombatVehicle shooter)
        {
            world = combatWorld;
            player = shooter;
            lens = Camera.main;
            world.SetArmorObserver(player);
        }

        private void LateUpdate()
        {
            if (Keyboard.current?.f4Key.wasPressedThisFrame == true) shown = !shown;
            if (!shown || lens == null) return;
            var ray = lens.ViewportPointToRay(new Vector3(.5f, .5f));
            if (!world.Trace(ray.origin, ray.direction, 300f, player, out var contact, out var selected) ||
                selected == null)
            {
                surface = null;
                plate = null;
                return;
            }

            facing = ArmorPlate.Facing(ray.direction, contact.Normal);
            if (contact.Surface != surface || selected != plate)
            {
                surface = contact.Surface;
                plate = selected;
                RebuildHighlight();
            }
            if (material == null || highlight == null) return;
            var parameters = new RenderParams(material) { camera = lens, shadowCastingMode = ShadowCastingMode.Off };
            Graphics.RenderMesh(parameters, highlight, 0, surface.Visual.transform.localToWorldMatrix);
        }

        private void RebuildHighlight()
        {
            if (material == null && Resources.Load<Shader>("CombatFx") is { } shader)
                material = new Material(shader);
            if (highlight == null) highlight = new Mesh { name = "Armor zone highlight" };
            highlight.Clear();
            var vertices = new System.Collections.Generic.List<Vector3>();
            var color = plate.External ? new Color(1f, .64f, .12f, .58f) :
                Color.Lerp(new Color(.18f, .86f, .52f, .60f), new Color(.9f, .26f, .16f, .60f),
                    Mathf.InverseLerp(21f, 75f, plate.Millimeters));
            for (var triangle = 0; triangle < surface.TriangleCount; triangle++)
            {
                if (surface.PlateAt(triangle) != plate) continue;
                surface.Read(triangle, out var a, out var b, out var c);
                var lift = .002f * Vector3.Cross(b - a, c - a).normalized;
                vertices.Add(a + lift);
                vertices.Add(b + lift);
                vertices.Add(c + lift);
            }
            var indices = new int[vertices.Count];
            var colors = new Color[vertices.Count];
            var uv = new Vector2[vertices.Count];
            for (var index = 0; index < indices.Length; index++)
            {
                indices[index] = index;
                colors[index] = color;
                uv[index] = Vector2.one * .5f;
            }
            highlight.indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            highlight.SetVertices(vertices);
            highlight.colors = colors;
            highlight.uv = uv;
            highlight.SetTriangles(indices, 0);
        }

        private void OnGUI()
        {
            if (!shown) return;
            GUILayout.BeginArea(new Rect(Mathf.Max(12, Screen.width - 380), 88, 365, 260), GUI.skin.box);
            GUILayout.Label("Броня · F4");
            GUILayout.Label(plate == null ? "Под прицелом нет броневой зоны" : Describe(plate, facing));
            if (world.LastArmorResults is { } results)
            {
                GUILayout.Label("Последнее попадание");
                foreach (var result in results)
                    GUILayout.Label($"{Describe(result.Contact.Plate, result.Facing)}\n" +
                        $"{Outcome(result.Impact)}" +
                        (result.Impact.Outcome == HitOutcome.ExternalModule ? $" · остаток {result.Remaining:F0} мм" : ""));
            }
            GUILayout.EndArea();
        }

        private static string Describe(ArmorPlate selected, float cosine) =>
            $"{selected.Label} · {selected.Millimeters:F0} → {selected.Effective(cosine):F0} мм · " +
            $"{Mathf.Acos(cosine) * Mathf.Rad2Deg:F0}°" + (cosine < ArmorPlate.RicochetCosine ? " · рикошет" : "");

        private static string Outcome(Impact hit) => hit.Outcome switch
        {
            HitOutcome.Penetration => $"Пробитие · −{hit.Damage} HP",
            HitOutcome.Destroyed => $"Уничтожение · −{hit.Damage} HP",
            HitOutcome.ExternalModule => "Пробит внешний слой · 0 HP",
            HitOutcome.Ricochet => "Рикошет",
            _ => "Непробитие"
        };

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
            if (highlight != null) Destroy(highlight);
        }
    }
}
