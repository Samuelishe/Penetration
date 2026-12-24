using System;
using System.Linq;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Penetration.EditorTools
{
    internal static class DuelAuthoring
    {
        private const string Root = "Assets/Penetration/";
        private const string ScenePath = Root + "Scenes/Duel.unity";
        private const string Country = Root + "Art/Countryside/";
        private const string TerrainAssets = Country + "Terrain/";
        private static readonly Vector3 MapOrigin = new(-110f, -3f, -90f);

        private static readonly Vector3 MapSize = new(220f, 22f, 180f);

        // Сектора и проезды, доступные тактике. Позиции и порядок движения выбираются в бою.
        private static readonly Vector2[] RoutePositions =
        {
            new(10.6f, 12f), new(-10.6f, 12f), new(8f, 2f), new(-8f, 2f),
            new(8f, -9f), new(-8f, -9f), new(0f, -10f), new(0f, 10f),
            new(17f, 16f), new(-17f, 16f), new(17f, -12f), new(-17f, -12f),
            new(20f, 2f), new(-20f, 2f), new(0f, -27f), new(0f, 27f),
            new(32f, 17f), new(34f, -11f), new(-38f, 13f), new(-38f, -12f), new(-27f, -22f),
            new(0f, -53f), new(0f, 53f)
        };

        [MenuItem("Penetration/Authoring/Build R4 duel")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var field = new GameObject("Хутор · бой 1×1");
            var duel = field.AddComponent<DuelMatch>();
            var terrain = CreateTerrain(field.transform);
            SetLight();
            PlaceStructures(field.transform, terrain);
            PlaceVegetation(field.transform, terrain);
            PlaceBoundary(field.transform, terrain);

            var profile = AssetDatabase.LoadAssetAtPath<TankCombatProfile>(Root + "Data/RenaultFTCombat.asset");
            var player = Vehicle(profile, terrain, 0f, -21f, 0f, "Renault FT");
            var enemy = Vehicle(profile, terrain, 0f, 21f, 180f, "Противник · Renault FT");
            var behavior = LoadOrCreate(Root + "Data/RenaultFTDuelBot.asset",
                ScriptableObject.CreateInstance<BotBehaviorProfile>);
            var positions = RoutePositions.Select(point => Ground(terrain, point.x, point.y)).ToArray();
            duel.Configure(player, enemy, behavior, positions, terrain);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var lens = cameraObject.AddComponent<Camera>();
            lens.fieldOfView = 62f;
            lens.nearClipPlane = .075f;
            lens.farClipPlane = 470f;
            var orbit = cameraObject.AddComponent<OrbitCamera>();
            orbit.Configure(player.transform, Physics.DefaultRaycastLayers);
            var controls = new GameObject("Battle controls");
            var driver = controls.AddComponent<ProvingGroundDriver>();
            driver.Configure(player.GetComponent<TrackedVehicle>(), orbit);
            driver.SetDuel(duel);
            controls.AddComponent<CombatHud>();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Cannot save R4 battle scene.");
            if (EditorBuildSettings.scenes.All(s => s.path != ScenePath))
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Concat(
                    new[] { new EditorBuildSettingsScene(ScenePath, true) }).ToArray();
            AssetDatabase.SaveAssets();
        }

        private static Terrain CreateTerrain(Transform parent)
        {
            const int resolution = 257, splat = 256;
            var data = LoadOrCreate(TerrainAssets + "DuelTerrain.asset", () => new TerrainData());
            data.heightmapResolution = resolution;
            data.size = MapSize;
            data.alphamapResolution = splat;
            data.baseMapResolution = 256;
            data.terrainLayers = new[] { "Grass", "Pasture", "Road", "Stone" }
                .Select(name => AssetDatabase.LoadAssetAtPath<TerrainLayer>(TerrainAssets + name + ".terrainlayer"))
                .ToArray();
            var heights = new float[resolution, resolution];
            for (var z = 0; z < resolution; z++)
            for (var x = 0; x < resolution; x++)
            {
                var px = MapOrigin.x + MapSize.x * x / (resolution - 1);
                var pz = MapOrigin.z + MapSize.z * z / (resolution - 1);
                var height = 1.25f + .24f * Mathf.Sin(px * .065f + pz * .085f) +
                             Hill(px, pz, -36f, 5f, 20f, 29f) * 4.4f +
                             Hill(px, pz, 28f, 3f, 12f, 13f) * 3.5f +
                             Hill(px, pz, 48f, -33f, 22f, 20f) * 6.1f +
                             Hill(px, pz, -60f, 38f, 23f, 20f) * 6.7f +
                             Hill(px, pz, 11f, 46f, 22f, 12f) * 2.4f +
                             Hill(px, pz, -15f, -40f, 21f, 12f) * 2.0f;
                heights[z, x] = (height - MapOrigin.y) / MapSize.y;
            }

            data.SetHeights(0, 0, heights);
            var weights = new float[splat, splat, 4];
            for (var z = 0; z < splat; z++)
            for (var x = 0; x < splat; x++)
            {
                var px = MapOrigin.x + MapSize.x * (x + .5f) / splat;
                var pz = MapOrigin.z + MapSize.z * (z + .5f) / splat;
                var road = 1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(1.8f, 3.3f, Mathf.Abs(px - 7f - Mathf.Sin(pz * .064f) * 1.5f)));
                var yard = .91f * Hill(px, pz, 0f, 1f, 11f, 8f);
                var earth = Mathf.Max(road, yard);
                var grass = Mathf.PerlinNoise(px * .045f + 12f, pz * .053f + 24f);
                weights[z, x, 0] = (1f - earth) * grass;
                weights[z, x, 1] = (1f - earth) * (1f - grass);
                weights[z, x, 2] = earth;
            }

            data.SetAlphamaps(0, 0, weights);
            EditorUtility.SetDirty(data);
            var root = Terrain.CreateTerrainGameObject(data);
            root.name = "Meadows, folds and east cart road";
            root.transform.SetParent(parent, false);
            root.transform.position = MapOrigin;
            var terrain = root.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.basemapDistance = 90f;
            return terrain;
        }

        private static void SetLight()
        {
            RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(Country + "Materials/CountrySky.mat");
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.72f, .77f, .82f);
            RenderSettings.ambientEquatorColor = new Color(.42f, .43f, .37f);
            RenderSettings.ambientGroundColor = new Color(.28f, .25f, .21f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(.68f, .73f, .69f);
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 122f;
            RenderSettings.fogEndDistance = 320f;
            var sun = new GameObject("Afternoon sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(41f, -34f, 0f);
            sun.color = new Color(1f, .94f, .83f);
            sun.intensity = 1.16f;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
        }

        private static void PlaceStructures(Transform parent, Terrain terrain)
        {
            Cover(parent, terrain, "Central farm wall", 0f, 0f, new Vector3(10f, 2.75f, 1.8f), 0f);
            Cover(parent, terrain, "East stone return", 11.8f, 9f, new Vector3(4.4f, 2.15f, 1.3f), -27f);
            Cover(parent, terrain, "West stone return", -13.1f, -4f, new Vector3(4.1f, 2.15f, 1.4f), 78f);
            Place(parent, terrain, "FieldShed", -10.8f, 3.8f, 25f, 1.35f);
            Place(parent, terrain, "FieldShed", 13.4f, -10.8f, -17f, 1.25f);
            Place(parent, terrain, "FieldShed", -22f, 16f, 78f, 1.28f);
            Place(parent, terrain, "PaleFence", -13.5f, 6.8f, 64f);
            Place(parent, terrain, "RailFence", 14.8f, -13.7f, 5f);
            Place(parent, terrain, "Boulder", 22.7f, 7.7f, -21f, 1.4f);
            Place(parent, terrain, "Boulder", -24.5f, -13.5f, 53f, 1.5f);
            Place(parent, terrain, "SplitStone", 18.8f, -27f, 18f, 1.2f);
            Place(parent, terrain, "Boulder", -19f, 24f, 44f, 1.6f);
            Cover(parent, terrain, "North orchard wall", -7f, 35f, new Vector3(5.6f, 2.05f, 1.6f), 9f);
            Cover(parent, terrain, "South orchard wall", 13f, -34f, new Vector3(5.4f, 2.05f, 1.5f), -21f);
        }

        private static void PlaceVegetation(Transform parent, Terrain terrain)
        {
            var random = new System.Random(904);
            for (var index = 0; index < 64; index++)
            {
                var x = (float)(random.NextDouble() * 202 - 101);
                var z = (float)(random.NextDouble() * 156 - 78);
                if (Mathf.Abs(x) < 39f && Mathf.Abs(z) < 51f || Mathf.Abs(x - 7f) < 7f) continue;
                var tree = index % 3 == 0 ? "OldOak" : index % 3 == 1 ? "FieldElm" : "YoungBirch";
                Place(parent, terrain, tree, x, z, (float)random.NextDouble() * 360f,
                    .85f + (float)random.NextDouble() * .32f);
            }

            Place(parent, terrain, "OldOak", -16f, -5f, 33f, 1.02f);
            Place(parent, terrain, "FieldElm", 15f, 10f, 83f, 1.05f);
            Place(parent, terrain, "YoungBirch", -9f, 8f, 25f);
            Place(parent, terrain, "Hawthorn", -15f, -9f, 20f);
            Place(parent, terrain, "LowScrub", 18f, -16f, 41f);
        }

        private static void PlaceBoundary(Transform parent, Terrain terrain)
        {
            foreach (var side in new[] { -1f, 1f })
            {
                for (var x = -100f; x <= 100f; x += 10f)
                    Cover(parent, terrain, "Field boundary", x, side * 82f, new Vector3(10.2f, 1.1f, 1.5f), 0f);
                for (var z = -75f; z <= 75f; z += 10f)
                    Cover(parent, terrain, "Field boundary", side * 102f, z, new Vector3(10.2f, 1.1f, 1.5f), 90f);
            }
        }

        private static CombatVehicle Vehicle(TankCombatProfile profile, Terrain terrain, float x, float z, float yaw,
            string label)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Prefabs/Vehicles/RenaultFT.prefab");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.SetPositionAndRotation(Ground(terrain, x, z) + Vector3.up * .045f,
                Quaternion.Euler(0f, yaw, 0f));
            instance.name = label;
            return CombatRangeAuthoring.ConfigureVehicle(instance, profile, label);
        }

        private static void Place(Transform parent, Terrain terrain, string prefab, float x, float z, float yaw,
            float scale = 1f)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Prefabs/Environment/" + prefab + ".prefab");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            instance.transform.SetParent(parent);
            instance.transform.SetPositionAndRotation(Ground(terrain, x, z), Quaternion.Euler(0f, yaw, 0f));
            instance.transform.localScale = Vector3.one * scale;
        }

        private static void Cover(Transform parent, Terrain terrain, string label, float x, float z, Vector3 size,
            float yaw)
        {
            var stone = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stone.name = label;
            stone.transform.SetParent(parent);
            stone.transform.SetPositionAndRotation(Ground(terrain, x, z) + Vector3.up * (size.y * .5f - .18f),
                Quaternion.Euler(0f, yaw, 0f));
            stone.transform.localScale = size;
            stone.GetComponent<MeshRenderer>().sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>(Country + "Materials/Stone_shade.mat");
        }

        private static Vector3 Ground(Terrain terrain, float x, float z) =>
            new(x, terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y, z);

        private static float Hill(float x, float z, float centerX, float centerZ, float radiusX, float radiusZ)
        {
            var dx = (x - centerX) / radiusX;
            var dz = (z - centerZ) / radiusZ;
            return Mathf.Exp(-(dx * dx + dz * dz));
        }

        private static T LoadOrCreate<T>(string path, Func<T> create) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = create();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
