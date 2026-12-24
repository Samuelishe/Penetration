using System;
using System.Linq;
using Penetration.Vehicle;
using UnityEditor;
using UnityEngine;

namespace Penetration.EditorTools
{
    internal static class RenaultFTAuthoring
    {
        private const string Art = "Assets/Penetration/Art/Vehicles/RenaultFT/";
        private const string Prefab = "Assets/Penetration/Prefabs/Vehicles/RenaultFT.prefab";

        [MenuItem("Penetration/Authoring/Regenerate Renault FT R2")]
        public static void Run()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var paint = Paints();
            var guard = SharedTrackGuard();
            var contact = LoadOrCreate("TrackContact.asset", () => new PhysicsMaterial("Track contact"));
            contact.staticFriction = .06f;
            contact.dynamicFriction = .04f;
            contact.frictionCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(contact);

            var root = PrefabUtility.LoadPrefabContents(Prefab);
            try
            {
                foreach (var name in new[] { "TrackColliderL", "TrackColliderR", "R2 physical outline" })
                {
                    var existing = root.transform.Find(name);
                    if (existing != null)
                        UnityEngine.Object.DestroyImmediate(existing.gameObject);
                }

                var shapes = Child(root.transform, "R2 physical outline", Vector3.zero).transform;
                foreach (var side in new[] { -1, 1 })
                {
                    var track = Child(shapes, side < 0 ? "Left track envelope" : "Right track envelope",
                        new Vector3(side * .70f, 0f, 0f)).AddComponent<MeshCollider>();
                    track.sharedMesh = guard;
                    track.convex = true;
                    track.sharedMaterial = contact;
                }

                root.transform.Find("HullCollider").gameObject.layer = 2;
                Box(shapes, "Lower nose", new Vector3(0, .692f, 1.54f), new Vector3(.64f, .24f, .44f), 18f);
                Box(shapes, "Rear transmission", new Vector3(0, .77f, -1.57f), new Vector3(.76f, .51f, .40f), 0);
                Box(shapes, "Tail runner", new Vector3(0, .612f, -2.15f), new Vector3(.60f, .079f, .87f), 13f, contact);
                Box(shapes, "Tail tip", new Vector3(0, .862f, -2.70f), new Vector3(.59f, .085f, .58f), 36f, contact);
                var yaw = root.GetComponentsInChildren<Transform>().Single(part => part.name == "Turret_Yaw");
                var turret = Child(shapes, "Girod casting", root.transform.InverseTransformPoint(yaw.position)
                    + new Vector3(0, .25f, -.006f)).AddComponent<MeshCollider>();
                turret.sharedMesh = TurretHull();
                turret.convex = true;
                var cupola = Child(shapes, "Cupola", new Vector3(-.046f, 1.98f, .084f)).AddComponent<SphereCollider>();
                cupola.radius = .15f;

                var visuals = root.GetComponent<RenaultFTVisuals>() ?? root.AddComponent<RenaultFTVisuals>();
                visuals.Configure(paint);
                if (PrefabUtility.SaveAsPrefabAsset(root, Prefab) == null)
                    throw new InvalidOperationException($"Cannot save {Prefab}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("R2 Renault FT: contact envelope, visual controls and three material sets saved.");
        }

        private static Mesh SharedTrackGuard()
        {
            var outline = new[]
            {
                new Vector2(-1.98f, .46f), new Vector2(-1.84f, .24f), new Vector2(-1.41f, .105f),
                new Vector2(1.16f, .105f), new Vector2(1.44f, .18f), new Vector2(1.88f, .47f),
                new Vector2(2.00f, .68f), new Vector2(1.86f, 1.02f), new Vector2(1.40f, 1.18f),
                new Vector2(-1.54f, .90f), new Vector2(-1.84f, .77f)
            };
            var lower = outline.Select(point => new Vector3(-.141f, point.y, point.x)).ToArray();
            var upper = outline.Select(point => new Vector3(.141f, point.y, point.x)).ToArray();
            return Prism("TrackEnvelope.asset", lower, upper);
        }

        private static Mesh TurretHull()
        {
            const int sides = 16;
            var low = new Vector3[sides];
            var high = new Vector3[sides];
            for (var index = 0; index < sides; index++)
            {
                var angle = index * 2f * Mathf.PI / sides;
                low[index] = new Vector3(Mathf.Cos(angle) * .50f, -.22f, Mathf.Sin(angle) * .46f);
                high[index] = new Vector3(Mathf.Cos(angle) * .405f, .23f, Mathf.Sin(angle) * .39f);
            }
            return Prism("TurretEnvelope.asset", low, high);
        }

        private static Mesh Prism(string name, Vector3[] lower, Vector3[] upper)
        {
            var mesh = LoadOrCreate(name, () => new Mesh());
            mesh.Clear();
            var count = lower.Length;
            mesh.vertices = lower.Concat(upper).ToArray();
            var triangles = new System.Collections.Generic.List<int>();
            for (var index = 1; index + 1 < count; index++)
                triangles.AddRange(new[] { 0, index + 1, index, count, count + index, count + index + 1 });
            for (var index = 0; index < count; index++)
            {
                var next = (index + 1) % count;
                triangles.AddRange(new[] { index, next, count + next, index, count + next, count + index });
            }
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static GameObject Child(Transform parent, string name, Vector3 center)
        {
            var node = new GameObject(name) { layer = 2 };
            node.transform.SetParent(parent, false);
            node.transform.localPosition = center;
            return node;
        }

        private static void Box(Transform parent, string name, Vector3 center, Vector3 size, float pitch,
            PhysicsMaterial material = null)
        {
            var box = Child(parent, name, center).AddComponent<BoxCollider>();
            box.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            box.size = size;
            box.sharedMaterial = material;
        }

        private static RenaultFTVisuals.Paint[] Paints()
        {
            var paint = new[] { "Olive_armour", "Olive_fittings", "Olive_cast_steel" };
            var livery = new[] { "Olive", "TwoTone", "ThreeTone" };
            var output = new RenaultFTVisuals.Paint[livery.Length];
            var normal = Texture("SurfaceNormal", false, true);
            var occlusion = Texture("SurfaceOcclusion", false);
            var paintMetal = Texture("PaintMetallic", false);
            for (var skin = 0; skin < livery.Length; skin++)
            {
                var color = Texture(livery[skin], true);
                var materials = new Material[paint.Length];
                for (var part = 0; part < paint.Length; part++)
                {
                    var name = skin == 0 ? paint[part] : livery[skin] + "_" + part;
                    materials[part] = LoadOrCreate("Materials/" + name + ".mat",
                        () => new Material(Shader.Find("Universal Render Pipeline/Lit")));
                    var tint = new[] { Color.white, new Color(.89f, .90f, .87f), new Color(.93f, .94f, .96f) };
                    SetMaps(materials[part], color, paintMetal, normal, occlusion, tint[part], part == 2 ? .95f : .56f);
                }
                output[skin] = new RenaultFTVisuals.Paint
                {
                    Armour = materials[0], Fittings = materials[1], Casting = materials[2]
                };
            }
            foreach (var name in new[] { "Blued_steel", "Dark_track_steel", "Oxidised_exhaust", "Rivets_and_fasteners", "Worn_steel" })
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(Art + "Materials/" + name + ".mat");
                SetMaps(material, Texture("Steel", true), Texture("SteelMetallic", false), normal, occlusion,
                    material.GetColor("_BaseColor"), .68f);
                material.SetTextureScale("_BaseMap", Vector2.one * 2.2f);
            }
            return output;
        }

        private static void SetMaps(Material material, Texture2D color, Texture2D metallic, Texture2D normal,
            Texture2D occlusion, Color tint, float normalStrength)
        {
            material.SetColor("_BaseColor", tint);
            material.SetTexture("_BaseMap", color);
            material.SetTexture("_MetallicGlossMap", metallic);
            material.SetTexture("_BumpMap", normal);
            material.SetTexture("_OcclusionMap", occlusion);
            material.SetFloat("_Smoothness", .91f);
            material.SetFloat("_BumpScale", normalStrength);
            material.SetFloat("_OcclusionStrength", .64f);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_OCCLUSIONMAP");
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
        }

        private static Texture2D Texture(string name, bool srgb, bool normal = false)
        {
            var path = Art + "Textures/" + name + ".png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != type || importer.sRGBTexture != srgb || importer.anisoLevel != 4 ||
                importer.textureCompression != TextureImporterCompression.CompressedHQ)
            {
                importer.textureType = type;
                importer.sRGBTexture = srgb;
                importer.anisoLevel = 4;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static T LoadOrCreate<T>(string name, Func<T> factory) where T : UnityEngine.Object
        {
            var path = Art + name;
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;
            asset = factory();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
