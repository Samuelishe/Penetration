using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Penetration.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Penetration.EditorTools
{
    public static class CountrysideAuthoring
    {
        private const string Root = "Assets/Penetration/";
        private const string Art = Root + "Art/Countryside/";
        private const string Prefabs = Root + "Prefabs/Environment/";
        private static readonly Vector3 TerrainOrigin = new(-104f, -5f, -73f);
        private static readonly Vector3 TerrainSize = new(208f, 24f, 224f);

        private static readonly Dictionary<string, string> Palette = new()
        {
            ["Bark"] = "594126", ["Pale bark"] = "90816A",
            ["Leaf shade"] = "46552A", ["Leaf middle"] = "61723C", ["Leaf light"] = "818846",
            ["Hedge"] = "687141", ["Meadow"] = "778247", ["Dry grass"] = "94814B",
            ["Stone shade"] = "727268", ["Stone light"] = "908B79",
            ["Oak"] = "6D4E35", ["Weathered wood"] = "8C6B46", ["Dark timber"] = "573E2B",
            ["Roof"] = "5C5845", ["Limewash"] = "A18D64"
        };

        [MenuItem("Penetration/Authoring/Regenerate Proving Ground Countryside")]
        public static void Run()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            var scene = EditorSceneManager.OpenScene(Root + "Scenes/ProvingGround.unity");
            var old = scene.GetRootGameObjects().SingleOrDefault(obj => obj.name == "Countryside");
            if (old != null) UnityEngine.Object.DestroyImmediate(old);
            Directory.CreateDirectory(Art + "Materials");
            Directory.CreateDirectory(Art + "Terrain");
            Directory.CreateDirectory(Prefabs);
            AssetDatabase.Refresh();

            var ground = new GameObject("Countryside");
            var environment = ground.AddComponent<ProvingGroundEnvironment>();
            var terrain = BuildTerrain(ground.transform);
            SetYardMaterials();
            OffsetTrainingSurfaces(scene);
            var kit = CreateKit();
            Scatter(ground.transform, terrain, kit);
            PlaceExercises(ground.transform, terrain, kit);
            var driver = UnityEngine.Object.FindAnyObjectByType<ProvingGroundDriver>();
            driver.SetEnvironment(environment);
            EditorUtility.SetDirty(driver);

            var camera = driver.GetComponent<Camera>();
            camera.farClipPlane = 265f;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.backgroundColor = ColorOf("B5BEB4");
            var sky = LoadAsset<Material>(Art + "Materials/CountrySky.mat",
                () => new Material(Shader.Find("Skybox/Procedural")));
            sky.SetColor("_SkyTint", ColorOf("ABC9D2"));
            sky.SetColor("_GroundColor", ColorOf("AFB29D"));
            sky.SetFloat("_AtmosphereThickness", 0.77f);
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_Exposure", 1.08f);
            RenderSettings.skybox = sky;
            RenderSettings.fogColor = camera.backgroundColor;
            RenderSettings.fogStartDistance = 78f;
            RenderSettings.fogEndDistance = 215f;
            RenderSettings.ambientLight = ColorOf("9C9B86");
            EditorUtility.SetDirty(sky);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException(scene.path);
            AssetDatabase.SaveAssets();
            Debug.Log("Proving Ground: terrain, prefab kit and interaction lanes saved.");
        }

        [MenuItem("Penetration/Authoring/Apply R2 training surface offsets")]
        public static void OffsetR2TrainingSurfaces()
        {
            var scene = EditorSceneManager.OpenScene(Root + "Scenes/ProvingGround.unity");
            OffsetTrainingSurfaces(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException(scene.path);
        }

        private static void OffsetTrainingSurfaces(UnityEngine.SceneManagement.Scene scene)
        {
            var course = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>())
                .Where(node => node.name is "Rough slab" or "Cross Bank" or "Longitudinal Ramp");
            foreach (var mesh in course)
            {
                // Верхние грани выступают над общей плитой полигона, включая пологие края.
                var position = mesh.localPosition;
                position.y = mesh.name == "Rough slab" ? .055f : .03f;
                mesh.localPosition = position;
            }
        }

        private static Terrain BuildTerrain(Transform parent)
        {
            const int resolution = 257;
            const int splatResolution = 256;
            var data = LoadAsset<TerrainData>(Art + "Terrain/ProvingGroundTerrain.asset", () => new TerrainData());
            data.heightmapResolution = resolution;
            data.alphamapResolution = splatResolution;
            data.baseMapResolution = 256;
            data.size = TerrainSize;
            var heights = new float[resolution, resolution];
            for (var z = 0; z < resolution; z++)
            for (var x = 0; x < resolution; x++)
            {
                var wx = TerrainOrigin.x + TerrainSize.x * x / (resolution - 1);
                var wz = TerrainOrigin.z + TerrainSize.z * z / (resolution - 1);
                heights[z, x] = (LandHeight(wx, wz) - TerrainOrigin.y) / TerrainSize.y;
            }

            data.SetHeights(0, 0, heights);
            data.terrainLayers = new[]
            {
                Layer("Grass", "746F42", "909152", 6f),
                Layer("Pasture", "555F37", "777E49", 5f),
                Layer("Road", "847052", "A88D63", 4f),
                Layer("Stone", "716652", "948770", 5f)
            };
            var splats = new float[splatResolution, splatResolution, 4];
            for (var z = 0; z < splatResolution; z++)
            for (var x = 0; x < splatResolution; x++)
            {
                var wx = TerrainOrigin.x + TerrainSize.x * (x + 0.5f) / splatResolution;
                var wz = TerrainOrigin.z + TerrainSize.z * (z + 0.5f) / splatResolution;
                var noise = Mathf.PerlinNoise(wx * 0.062f + 30, wz * 0.072f + 17);
                var road = RoadWeight(wx, wz);
                var stone = (1f - road) * Mathf.SmoothStep(0, 0.65f,
                    Mathf.InverseLerp(0.17f, 0.42f, data.GetSteepness(x / 255f, z / 255f) / 90f + noise * .09f));
                splats[z, x, 0] = (1f - road - stone) * noise;
                splats[z, x, 1] = (1f - road - stone) * (1f - noise);
                splats[z, x, 2] = road;
                splats[z, x, 3] = stone;
            }

            data.SetAlphamaps(0, 0, splats);
            EditorUtility.SetDirty(data);
            var instance = Terrain.CreateTerrainGameObject(data);
            instance.name = "Meadows and cart tracks";
            instance.transform.SetParent(parent, false);
            instance.transform.position = TerrainOrigin;
            var terrain = instance.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 6f;
            terrain.basemapDistance = 65f;
            return terrain;
        }

        private static float LandHeight(float x, float z)
        {
            var beyondYard = Mathf.Max(x > 0 ? x - 51f : -54f - x, z > 0 ? z - 38f : -36f - z);
            var transition = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0f, 8f, beyondYard));
            var hill = Hill(x, z, -34, 83, 23, 30) * 6.6f
                       + Hill(x, z, 45, 99, 27, 26) * 10f
                       + Hill(x, z, -70, 24, 16, 22) * 5.2f
                       + Hill(x, z, 80, -8, 19, 33) * 7.8f
                       + Hill(x, z, -39, -59, 19, 10) * 3.5f;
            var gully = Hill(x, z, 8f + 5f * Mathf.Sin(z * .08f), z, 4.5f, 1) * Hill(x, z, 8, 90, 35, 26) * 1.75f;
            var noise = (Mathf.PerlinNoise(46 + x * .085f, 27 + z * .08f) - .5f) * .82f;
            var lumps = Hill(x, z, 34, 57, 10, 13) * .27f * Mathf.Sin(x * 1.06f + z * 1.38f);
            var trench = x >= 34.8f && x <= 51f && z > 10.4f && z < 25.6f ? -1.83f : -.10f;
            return Mathf.Lerp(trench, hill - gully + noise + lumps, transition);
        }

        private static float Hill(float x, float z, float centerX, float centerZ, float width, float length)
        {
            var dx = (x - centerX) / width;
            var dz = (z - centerZ) / length;
            return Mathf.Exp(-2f * (dx * dx + dz * dz));
        }

        private static float RoadWeight(float x, float z)
        {
            var main = Mathf.Abs(x - (7f + 11f * Mathf.Sin((z - 37f) * .028f)));
            var lane = Mathf.Abs(z - (45f + 4f * Mathf.Sin(x * .047f)));
            var trail = Mathf.Abs(x - (-33f + 6.0f * Mathf.Sin((z - 51f) * .048f)));
            var edge = (Mathf.PerlinNoise(x * .18f + 25f, z * .18f + 38f) - .5f) * .8f;
            var mainWeight = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.35f, 3.45f, main + edge));
            var laneWeight = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.05f, 2.55f, lane + edge));
            var trailWeight = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.68f, 1.67f, trail + edge));
            if (Mathf.Abs(x) > 55 || z < 25) laneWeight = 0;
            if (z < 45 || z > 114) trailWeight = 0;
            return Mathf.Max(mainWeight, Mathf.Max(laneWeight, trailWeight));
        }

        private static TerrainLayer Layer(string name, string dark, string light, float tile)
        {
            var layer = LoadAsset<TerrainLayer>(Art + "Terrain/" + name + ".terrainlayer", () => new TerrainLayer());
            layer.diffuseTexture = Texture(name, dark, light);
            layer.tileSize = new Vector2(tile, tile);
            layer.smoothness = .04f;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static Texture2D Texture(string name, string darkHex, string lightHex)
        {
            const int size = 256;
            var path = Art + "Terrain/" + name + ".png";
            var dark = ColorOf(darkHex);
            var light = ColorOf(lightHex);
            var image = new Texture2D(size, size, TextureFormat.RGB24, false);
            var pixels = new Color32[size * size];
            var random = new System.Random(name.Length * 173);
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var gx = 12f + x / 24f;
                var gy = 17f + y / 24f;
                var wx = x / (float)size;
                var wy = y / (float)size;
                var period = size / 24f;
                var n = Mathf.Lerp(Mathf.Lerp(Mathf.PerlinNoise(gx, gy), Mathf.PerlinNoise(gx - period, gy), wx),
                    Mathf.Lerp(Mathf.PerlinNoise(gx, gy - period), Mathf.PerlinNoise(gx - period, gy - period), wx),
                    wy);
                var grains = Mathf.Sin(wx * Mathf.PI * 96f) * Mathf.Cos(wy * Mathf.PI * 84f) * .065f;
                var fibre = name == "TimberGrain" ? Mathf.Cos((wx * 19f + n * .22f) * Mathf.PI * 2f) * .18f : 0f;
                pixels[y * size + x] = Color.Lerp(dark, light, Mathf.Clamp01(n * .81f + grains + fibre +
                                                                             (float)random.NextDouble() * .16f));
            }

            image.SetPixels32(pixels);
            var bytes = image.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(image);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(bytes))
            {
                File.WriteAllBytes(path, bytes);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void SetYardMaterials()
        {
            var assignments = new Dictionary<string, Texture2D>
            {
                ["Asphalt"] = Texture("TrainingYard", "726048", "9A8360"),
                ["Rough_concrete"] = Texture("RoughGround", "827158", "A09271"),
                ["Ramp_concrete"] = Texture("CutEarth", "6F5740", "A47F59"),
                ["Bank_concrete"] = Texture("BankSoil", "656348", "83825C"),
                ["Trench_concrete"] = Texture("TrenchEarth", "674F38", "8F7050")
            };
            foreach (var (name, texture) in assignments)
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(Root + "Art/ProvingGround/" + name + ".mat");
                material.SetTexture("_BaseMap", texture);
                material.SetTextureScale("_BaseMap", name == "Asphalt" ? new Vector2(19, 15) : Vector2.one);
                material.SetColor("_BaseColor", Color.white);
                EditorUtility.SetDirty(material);
            }

            // У контрольных насыпей UV в метрах. Даже резкая грань сохраняет непрерывный рисунок грунта.
            foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { Root + "Art/ProvingGround" }))
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(AssetDatabase.GUIDToAssetPath(guid));
                mesh.uv = mesh.vertices.Select(vertex => new Vector2((vertex.x + vertex.y * 2f) / 4f, vertex.z / 4f))
                    .ToArray();
                EditorUtility.SetDirty(mesh);
            }
        }

        private static Dictionary<string, GameObject> CreateKit()
        {
            var materials = new Dictionary<string, Material>();
            var timber = Texture("TimberGrain", "8B7964", "D5C4A3");
            var stone = Texture("RockGrain", "9D9786", "D3CEBD");
            foreach (var (name, hex) in Palette)
            {
                var material = LoadAsset<Material>(Art + "Materials/" + name.Replace(' ', '_') + ".mat",
                    () => new Material(Shader.Find("Universal Render Pipeline/Lit")));
                material.SetColor("_BaseColor", ColorOf(hex));
                material.SetFloat("_Smoothness", .12f);
                material.enableInstancing = true;
                if (name is "Bark" or "Pale bark" or "Oak" or "Weathered wood" or "Dark timber")
                    material.SetTexture("_BaseMap", timber);
                if (name is "Stone shade" or "Stone light")
                    material.SetTexture("_BaseMap", stone);
                if (name is "Meadow" or "Dry grass")
                {
                    material.SetColor("_BaseColor", ColorOf(name == "Meadow" ? "859250" : "A39D5F"));
                    material.SetFloat("_Cull", 0f);
                    material.SetFloat("_ReceiveShadows", 0f);
                    material.EnableKeyword("_RECEIVE_SHADOWS_OFF");
                }

                EditorUtility.SetDirty(material);
                materials.Add(name, material);
            }

            var kit = new Dictionary<string, GameObject>();
            foreach (var path in Directory.GetFiles(Art + "Models", "*.fbx")
                         .OrderBy(path => path, StringComparer.Ordinal))
            {
                var normalizedPath = path.Replace('\\', '/');
                var name = Path.GetFileNameWithoutExtension(path);
                var importer = (ModelImporter)AssetImporter.GetAtPath(normalizedPath);
                if (!importer.bakeAxisConversion)
                {
                    importer.bakeAxisConversion = true;
                    importer.SaveAndReimport();
                }

                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(normalizedPath);
                var prefab = new GameObject(name);
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely,
                    InteractionMode.AutomatedAction);
                visual.transform.SetParent(prefab.transform, false);
                var renderers = visual.GetComponentsInChildren<MeshRenderer>();
                foreach (var renderer in renderers)
                {
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(material =>
                        materials.TryGetValue(material.name, out var mapped)
                            ? mapped
                            : throw new InvalidOperationException(material.name)).ToArray();
                    if (name.EndsWith("Tuft")) renderer.shadowCastingMode = ShadowCastingMode.Off;
                }

                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                Debug.Log($"R1 kit | {name}: {bounds.size:F2} m, {renderers.Length} meshes");
                ConfigureProp(prefab, visual, renderers, bounds);
                kit.Add(name, PrefabUtility.SaveAsPrefabAsset(prefab, Prefabs + name + ".prefab"));
                UnityEngine.Object.DestroyImmediate(prefab);
            }

            return kit;
        }

        private static void ConfigureProp(GameObject prefab, GameObject visual, MeshRenderer[] renderers, Bounds bounds)
        {
            switch (prefab.name)
            {
                case "YoungBirch": BuildTree(prefab, visual, bounds, .13f, 145f, 6500f, 1200f); break;
                case "FieldElm": BuildTree(prefab, visual, bounds, .25f, 530f, 23900f, 2600f); break;
                case "OldOak": BuildTree(prefab, visual, bounds, .46f, 1700f, 85000f, 5200f); break;
                case "Flint":
                case "SplitStone":
                case "Boulder":
                    var shape = visual.GetComponentInChildren<MeshFilter>();
                    var hull = shape.gameObject.AddComponent<MeshCollider>();
                    hull.sharedMesh = shape.sharedMesh;
                    hull.convex = true;
                    break;
                case "Hawthorn":
                case "LowScrub":
                    var trigger = prefab.AddComponent<SphereCollider>();
                    trigger.center = Vector3.up * (bounds.size.y * .40f);
                    trigger.radius = Mathf.Clamp(bounds.extents.x, .35f, .78f);
                    trigger.isTrigger = true;
                    prefab.AddComponent<CompressibleShrub>().Configure(visual.transform);
                    break;
                case "RailFence": BuildTimber(prefab, renderers, bounds, 2900f, 720f, 120f); break;
                case "PaleFence": BuildTimber(prefab, renderers, bounds, 4100f, 850f, 145f); break;
                case "FieldGate": BuildTimber(prefab, renderers, bounds, 4700f, 920f, 190f); break;
                case "FieldShed": BuildTimber(prefab, renderers, bounds, 11800f, 1600f, 640f); break;
            }
        }

        private static void BuildTree(GameObject prefab, GameObject visual, Bounds bounds, float radius, float mass,
            float energy, float impulse)
        {
            var height = bounds.size.y * .83f;
            var intact = Stem(prefab, height, radius);
            var trunk = new GameObject("Falling trunk");
            trunk.transform.SetParent(prefab.transform, false);
            visual.transform.SetParent(trunk.transform, true);
            Stem(trunk, height, radius);
            var piece = Fragment(trunk, mass);
            prefab.AddComponent<BreakableObstacle>().Configure(intact, new[] { piece }, energy, impulse, 1.05f);
        }

        private static CapsuleCollider Stem(GameObject obj, float height, float radius)
        {
            var capsule = obj.AddComponent<CapsuleCollider>();
            capsule.radius = radius;
            capsule.height = height;
            capsule.center = Vector3.up * (height * .5f);
            return capsule;
        }

        internal static void BuildTimber(GameObject prefab, MeshRenderer[] renderers, Bounds bounds,
            float energy, float impulse, float mass)
        {
            var box = prefab.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size * .99f;
            var fragments = new List<Rigidbody>();
            foreach (var renderer in renderers)
            {
                var obj = renderer.gameObject;
                var meshBounds = obj.GetComponent<MeshFilter>().sharedMesh.bounds;
                var piece = obj.AddComponent<BoxCollider>();
                piece.center = meshBounds.center;
                piece.size = meshBounds.size * .92f;
                fragments.Add(Fragment(obj, mass / renderers.Length));
            }

            prefab.AddComponent<BreakableObstacle>().Configure(box, fragments.ToArray(), energy, impulse, .85f);
        }

        private static Rigidbody Fragment(GameObject obj, float mass)
        {
            var body = obj.AddComponent<Rigidbody>();
            body.mass = mass;
            body.isKinematic = true;
            body.detectCollisions = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.angularDamping = .32f;
            return body;
        }

        private static void Scatter(Transform parent, Terrain terrain, Dictionary<string, GameObject> kit)
        {
            var random = new System.Random(524);
            var groves = new (float x, float z, float radius, int count)[]
            {
                (-68, 42, 12, 12), (-67, -24, 13, 10), (64, 13, 13, 9), (77, 80, 14, 12),
                (-56, 106, 16, 11), (22, 128, 16, 10), (-22, -52, 13, 8), (54, -53, 16, 9),
                (64, 115, 13, 8), (-85, 72, 10, 8), (-20, 28, 5, 4), (45, 32, 4, 4)
            };
            var trees = new[] { "YoungBirch", "FieldElm", "OldOak" };
            var placed = new List<Vector2>();
            foreach (var grove in groves)
                for (var index = 0; index < grove.count * 3; index++)
                {
                    var dx = Range(random, -grove.radius, grove.radius);
                    var dz = Range(random, -grove.radius, grove.radius);
                    var x = grove.x + dx;
                    var z = grove.z + dz;
                    var point = new Vector2(x, z);
                    if (dx * dx + dz * dz > grove.radius * grove.radius || RoadWeight(x, z) > .35f
                                                                        || placed.Any(other =>
                                                                            (other - point).sqrMagnitude < 9f))
                        continue;
                    placed.Add(point);
                    var scale = Range(random, .86f, 1.16f);
                    Place(parent, terrain, kit[trees[random.Next(trees.Length)]], x, z, Range(random, 0, 360), scale);
                    if (index % 3 == 0)
                        Place(parent, terrain, kit[index % 2 == 0 ? "Hawthorn" : "LowScrub"],
                            x + 1.45f, z + 1.1f, Range(random, 0, 360), Range(random, .78f, 1.38f));
                }

            for (var index = 0; index < 64; index++)
            {
                var x = Range(random, -92f, 91f);
                var z = Range(random, -63f, 138f);
                if (InsideYard(x, z) || (z > 39 && z < 73 && Mathf.Abs(x) < 44) || RoadWeight(x, z) > .2f) continue;
                var rock = index % 4 == 0 ? "SplitStone" : "Flint";
                Place(parent, terrain, kit[rock], x, z, Range(random, 0, 360), Range(random, .64f, 1.36f));
            }

            BatchGrass(parent, terrain, kit, random);
        }

        private static void BatchGrass(Transform parent, Terrain terrain, Dictionary<string, GameObject> kit,
            System.Random random)
        {
            var grass = new GameObject("Grass patches").transform;
            grass.SetParent(parent, false);
            foreach (var name in new[] { "MeadowTuft", "DryTuft" })
            {
                var source = kit[name].GetComponentInChildren<MeshFilter>();
                var shared = source.GetComponent<MeshRenderer>().sharedMaterial;
                var meshToPrefab = kit[name].transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
                for (var row = 0; row < 4; row++)
                for (var column = 0; column < 4; column++)
                {
                    var samples = new List<GrassPatches.Tuft>();
                    for (var attempt = 0; attempt < 70; attempt++)
                    {
                        var x = -98f + column * 49f + Range(random, 0, 49);
                        var z = -68f + row * 52f + Range(random, 0, 52);
                        if (InsideYard(x, z) || RoadWeight(x, z) > .32f) continue;
                        var position = new Vector3(x, Height(terrain, x, z), z);
                        samples.Add(new GrassPatches.Tuft
                        {
                            Position = position,
                            Yaw = Range(random, 0, 360),
                            Scale = Range(random, .78f, 1.75f)
                        });
                    }

                    if (samples.Count == 0) continue;
                    var label = $"{name}_{row}_{column}";
                    var chunk = new GameObject(label);
                    chunk.transform.SetParent(grass, false);
                    chunk.AddComponent<GrassPatches>()
                        .Configure(source.sharedMesh, shared, meshToPrefab, samples.ToArray());
                }
            }
        }

        private static bool InsideYard(float x, float z) => x > -54f && x < 51f && z > -36f && z < 38f;

        private static void PlaceExercises(Transform parent, Terrain terrain, Dictionary<string, GameObject> kit)
        {
            var group = new GameObject("Farm enclosure and obstacle lane").transform;
            group.SetParent(parent, false);
            Exercise("RailFence", "Fence run", -12, 54);
            Exercise("FieldGate", "Gate run", -6, 54);
            Exercise("YoungBirch", "Birch run", 3, 58);
            Exercise("OldOak", "Oak run", 10, 58);
            Exercise("Boulder", "Boulder run", 22, 56);
            Exercise("FieldShed", "Shed run", 29, 58);
            Place(group, terrain, kit["PaleFence"], -15, 54, 0, 1f);
            Place(group, terrain, kit["RailFence"], -9, 54, 0, 1f);
            Place(group, terrain, kit["RailFence"], -3, 54, 0, 1f);
            Place(group, terrain, kit["FieldElm"], -18, 61, 30, 1f);
            Place(group, terrain, kit["Hawthorn"], 1.4f, 55, 12, 1.1f);
            Place(group, terrain, kit["LowScrub"], 8.6f, 55.8f, 14, 1.25f);
            Place(group, terrain, kit["PaleFence"], 31.5f, 58.7f, 90, 1f);
            Place(group, terrain, kit["SplitStone"], 32.3f, 55, 0, 1f);
            Mark("Hill run", -34, 61);
            Mark("Hill bypass", -49, 55);
            Mark("Country rough", 35, 47);
            Mark("Camera obstruction", -12, 56);

            void Exercise(string prefab, string marker, float x, float z)
            {
                Place(group, terrain, kit[prefab], x, z, 0, 1f);
                Mark(marker, x, z - (prefab == "FieldShed" ? 7.8f : 6.1f));
            }

            void Mark(string name, float x, float z)
            {
                var markers = GameObject.Find("Course Marks").transform;
                var mark = markers.Find(name);
                if (mark == null)
                {
                    mark = new GameObject(name).transform;
                    mark.SetParent(markers, false);
                }

                mark.position = new Vector3(x, Height(terrain, x, z) + .10f, z);
            }
        }

        private static GameObject Place(Transform parent, Terrain terrain, GameObject prefab,
            float x, float z, float yaw, float size)
        {
            var obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            obj.transform.SetPositionAndRotation(new Vector3(x, Height(terrain, x, z), z), Quaternion.Euler(0, yaw, 0));
            obj.transform.localScale = Vector3.one * size;
            return obj;
        }

        private static float Height(Terrain terrain, float x, float z) =>
            Mathf.Max(InsideYard(x, z) ? 0f : -4f,
                terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y);

        private static float Range(System.Random random, float min, float max) =>
            Mathf.Lerp(min, max, (float)random.NextDouble());

        private static Color ColorOf(string hex)
        {
            if (!ColorUtility.TryParseHtmlString("#" + hex, out var color)) throw new ArgumentException(hex);
            return color;
        }

        private static T LoadAsset<T>(string path, Func<T> create) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = create();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
