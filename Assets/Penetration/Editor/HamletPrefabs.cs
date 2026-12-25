using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Penetration.EditorTools
{
    internal static class HamletPrefabs
    {
        private const string Root = "Assets/Penetration/";
        private const string Art = Root + "Art/DuelHamlet/";
        private const string Prefabs = Root + "Prefabs/Environment/Hamlet/";

        [MenuItem("Penetration/Authoring/Build R4 hamlet prefabs")]
        public static void Build()
        {
            Directory.CreateDirectory(Art + "Materials");
            Directory.CreateDirectory(Prefabs);
            AssetDatabase.Refresh();
            foreach (var file in Directory.GetFiles(Art + "Models", "*.fbx").OrderBy(name => name, StringComparer.Ordinal))
            {
                var path = file.Replace('\\', '/');
                var name = Path.GetFileNameWithoutExtension(path);
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                if (!importer.bakeAxisConversion)
                {
                    importer.bakeAxisConversion = true;
                    importer.SaveAndReimport();
                }
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var root = new GameObject(name);
                try
                {
                    var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                    PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely,
                        InteractionMode.AutomatedAction);
                    visual.transform.SetParent(root.transform, false);
                    var renderers = visual.GetComponentsInChildren<MeshRenderer>();
                    var bounds = renderers[0].bounds;
                    foreach (var renderer in renderers)
                    {
                        renderer.sharedMaterials = renderer.sharedMaterials.Select(Finish).ToArray();
                        bounds.Encapsulate(renderer.bounds);
                    }
                    Configure(root, renderers, bounds);
                    if (name is not ("HayStack" or "WoodCrate"))
                        root.AddComponent<Penetration.Combat.CombatCover>();
                    if (PrefabUtility.SaveAsPrefabAsset(root, Prefabs + name + ".prefab") == null)
                        throw new InvalidOperationException($"Cannot save hamlet prefab {name}.");
                    Debug.Log($"R4 hamlet {name}: bounds={bounds.size:F2}, meshes={renderers.Length}");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
            AssetDatabase.SaveAssets();
        }

        private static Material Finish(Material template)
        {
            var name = template.name;
            var path = Art + "Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", template.color);
            material.SetFloat("_Smoothness", name == "Glass" ? .35f : .10f);
            material.enableInstancing = true;
            var texture = name switch
            {
                "Straw" or "StrawTips" => Art + "HamletStraw.png",
                "Pine" or "Timber" => Root + "Art/Countryside/Terrain/TimberGrain.png",
                "Limestone" or "StoneWarm" or "StoneMoss" => Root + "Art/Countryside/Terrain/RockGrain.png",
                _ => null
            };
            if (texture != null)
            {
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texture));
                if (name is "Straw" or "StrawTips") material.SetTextureScale("_BaseMap", new Vector2(4f, 5f));
            }
            if (name == "StrawTips")
            {
                material.SetFloat("_Cull", (float)CullMode.Off);
                material.doubleSidedGI = true;
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void Configure(GameObject root, MeshRenderer[] renderers, Bounds bounds)
        {
            if (root.name == "ThroughBarn")
            {
                foreach (var side in new[] { -1f, 1f })
                {
                    Shape(root, "Long wall", new Vector3(side * 5.32f, 2.26f, 0f), new Vector3(.49f, 5.05f, 15.36f));
                    foreach (var end in new[] { -1f, 1f })
                        Shape(root, "Gate pier", new Vector3(side * 4.18f, 2.24f, end * 7.57f),
                            new Vector3(2.95f, 4.99f, .47f));
                    Shape(root, "Roof slope", new Vector3(side * 2.84f, 5.49f, 0f), new Vector3(6.12f, .21f, 16.12f),
                        side * -17.4f);
                    Shape(root, "Gable panel", new Vector3(0f, 5.17f, side * 7.57f), new Vector3(3.8f, .93f, .37f));
                    Shape(root, "Gate lintel", new Vector3(0f, 4.2f, side * 7.57f), new Vector3(5.70f, .96f, .37f));
                }
                foreach (var z in new[] { -6.3f, -3.1f, 0f, 3.1f, 6.3f })
                    Shape(root, "Interior beam", new Vector3(0f, 4.38f, z), new Vector3(10.36f, .25f, .25f));
                return;
            }
            if (root.name is "HayStack" or "WoodCrate")
            {
                var hay = root.name == "HayStack";
                CountrysideAuthoring.BuildTimber(root, renderers, bounds, hay ? 580f : 1250f,
                    hay ? 280f : 590f, hay ? 52f : 88f);
                return;
            }
            if (root.name == "Well")
            {
                var curb = root.AddComponent<CapsuleCollider>();
                curb.center = new Vector3(0f, .39f, 0f);
                curb.height = .96f;
                curb.radius = .83f;
                return;
            }
            var height = bounds.size.y;
            if (root.name.StartsWith("House", StringComparison.Ordinal)) height = 3.1f;
            if (root.name.StartsWith("Motor", StringComparison.Ordinal) || root.name == "FarmTractor")
                height *= .83f;
            Shape(root, "Static cover", new Vector3(bounds.center.x, bounds.min.y + height * .5f - .06f,
                bounds.center.z), new Vector3(bounds.size.x * .91f, height + .15f, bounds.size.z * .88f));
        }

        private static void Shape(GameObject root, string name, Vector3 center, Vector3 size, float roll = 0f)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            child.transform.localPosition = center;
            child.transform.localRotation = Quaternion.Euler(0f, 0f, roll);
            child.AddComponent<BoxCollider>().size = size;
        }
    }
}
