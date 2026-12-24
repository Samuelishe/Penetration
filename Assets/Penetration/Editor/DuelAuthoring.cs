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

        private static readonly DuelMatch.Opening[] Openings =
        {
            new("Амбар", new Vector2(0f, -19.8f), new Vector2(0f, 19.8f)),
            new("Восточные поля", new Vector2(42f, -12f), new Vector2(44f, 26f)),
            new("Западный склон", new Vector2(-27f, -22f), new Vector2(-26f, 28f))
        };

        private static readonly (string Name, float X, float Z, float Yaw)[] Parking =
        {
            ("MotorTourer", 17.8f, -11.55f, 12f),
            ("MotorDelivery", -21.3f, -2.9f, -21f),
            ("MotorRunabout", 13.5f, 26.5f, 55f)
        };

        [MenuItem("Penetration/Authoring/Apply R4 battle openings and parking")]
        public static void ApplyOpeningsAndParking()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var duel = UnityEngine.Object.FindAnyObjectByType<DuelMatch>();
            var terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            duel.ConfigureLayout(Openings, RoutePositions.Select(point => Ground(terrain, point.x, point.y)).ToArray());
            foreach (var (name, x, z, yaw) in Parking)
            {
                var car = GameObject.Find(name);
                car.transform.SetPositionAndRotation(Ground(terrain, x, z), Quaternion.Euler(0f, yaw, 0f));
                PrefabUtility.RecordPrefabInstancePropertyModifications(car.transform);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Cannot save R4 battle openings and parking.");
        }

        // Сектора и проезды, доступные тактике. Позиции и порядок движения выбираются в бою.
        private static readonly Vector2[] RoutePositions =
        {
            new(0f, 10.6f), new(10.3f, 12f), new(-9.2f, 13.3f), new(0f, -10.6f),
            new(0f, 4.2f), new(0f, -4.2f), new(0f, 0f), new(8.8f, 2f), new(8.9f, 8f), new(-8.8f, 1f), new(-8.9f, 8f),
            new(9f, -10f), new(-9f, -10f), new(17f, 10f), new(-17f, 14f),
            new(17f, -14f), new(-18f, -15.5f), new(22f, 3f), new(-22f, 1f),
            new(7.5f, -25f), new(-4f, -25f), new(4f, 25f), new(-9f, 23f),
            new(32f, 17f), new(34f, -11f), new(-38f, 13f), new(-38f, -12f), new(-27f, -22f),
            new(-21f, -37f), new(-30f, -22f), new(27f, 34f), new(0f, -53f), new(0f, 53f),
            new(44f, 13f), new(38f, 6f), new(48f, -4f)
        };

        [MenuItem("Penetration/Authoring/Build R4 duel")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            HamletPrefabs.Build();
            var field = new GameObject("Хутор · бой 1×1");
            var duel = field.AddComponent<DuelMatch>();
            var terrain = CreateTerrain(field.transform);
            SetLight();
            PlaceStructures(field.transform, terrain);
            PlaceVegetation(field.transform, terrain);
            PlaceBoundary(field.transform, terrain);

            var profile = AssetDatabase.LoadAssetAtPath<TankCombatProfile>(Root + "Data/RenaultFTCombat.asset");
            var player = Vehicle(profile, terrain, 0f, -19.8f, 0f, "Renault FT");
            var enemy = Vehicle(profile, terrain, 0f, 19.8f, 180f, "Противник · Renault FT");
            var behavior = LoadOrCreate(Root + "Data/RenaultFTDuelBot.asset",
                ScriptableObject.CreateInstance<BotBehaviorProfile>);
            var positions = RoutePositions.Select(point => Ground(terrain, point.x, point.y)).ToArray();
            var doorways = new[] { Doorway(-7.57f), Doorway(7.57f) };
            duel.Configure(player, enemy, behavior, terrain, doorways);
            duel.ConfigureLayout(Openings, positions);

            Transform Doorway(float z)
            {
                var marker = new GameObject("Vehicle doorway");
                marker.transform.SetParent(field.transform, false);
                marker.transform.position = Ground(terrain, 0f, z);
                return marker.transform;
            }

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
                var hamletFloor = Mathf.Max(Mathf.Abs(px) / 7.2f, Mathf.Abs(pz) / 10.4f);
                height = Mathf.Lerp(1.49f, height, Mathf.SmoothStep(0f, 1f, (hamletFloor - .88f) / .64f));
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
                var barnTrack = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.2f, 4f,
                    Mathf.Abs(px)))) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(29f, 15f, Mathf.Abs(pz)));
                var westLane = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.4f, 3.0f,
                                   Mathf.Abs(px + 10f + Mathf.Cos(pz * .11f) * 1.6f)))) *
                               Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(42f, 22f, Mathf.Abs(pz)));
                var earth = Mathf.Max(road, yard, barnTrack * .83f, westLane * .60f);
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
            Place(parent, terrain, "ThroughBarn", 0f, 0f, 0f);
            Place(parent, terrain, "HouseChalk", -15.4f, 4.1f, 2f);
            Place(parent, terrain, "HouseSage", 16.8f, -4.7f, 17f);
            Place(parent, terrain, "HouseOchre", -14f, -14.1f, -12f);
            Place(parent, terrain, "HouseOchre", 18f, 17.6f, -64f);
            Place(parent, terrain, "HouseChalk", -24f, 20f, 21f, 1.05f);
            Place(parent, terrain, "HouseSage", 25f, -23f, -24f);
            Place(parent, terrain, "HouseChalk", 17f, -36f, 12f, .87f);
            Place(parent, terrain, "HouseOchre", -31f, 34f, 28f, .88f);
            Place(parent, terrain, "Well", 12.1f, 4.7f, -24f);
            Place(parent, terrain, "Well", -21f, 10.1f, 74f, .87f);
            Place(parent, terrain, "StoneWallHigh", 14.0f, 9.0f, -43f);
            Place(parent, terrain, "StoneWallHigh", -13.6f, 9.4f, 31f);
            Place(parent, terrain, "StoneWallHigh", -13.3f, -5.0f, 79f);
            Place(parent, terrain, "StoneWallHigh", 14.1f, -14.9f, -13f);
            Place(parent, terrain, "StoneWallLow", -20f, -7.1f, 12f);
            Place(parent, terrain, "StoneWallLow", 18.8f, 12.2f, 16f);
            Place(parent, terrain, "StoneWallLow", -7.4f, 20.5f, 45f);
            Place(parent, terrain, "StoneWallLow", 15.4f, -28f, 14f);
            Place(parent, terrain, "StoneWallLow", -24.8f, 16.2f, 9f);
            Place(parent, terrain, "StoneWallLow", 25.6f, 29.0f, 40f);
            Place(parent, terrain, "StoneWallHigh", -8.4f, 35f, 9f);
            Place(parent, terrain, "StoneWallHigh", 13f, -33f, -21f);
            Place(parent, terrain, "PaleFence", 16.8f, 6.9f, 51f);
            Place(parent, terrain, "RailFence", -19.8f, 17.1f, -19f);
            Place(parent, terrain, "Boulder", 22.7f, 7.7f, -21f, 1.4f);
            Place(parent, terrain, "Boulder", -24.5f, -13.5f, 53f, 1.5f);
            Place(parent, terrain, "Boulder", -19f, 24f, 44f, 1.6f);
            Place(parent, terrain, "FarmTractor", -3.70f, 3.5f, 14f);
            foreach (var (name, x, z, yaw) in Parking)
                Place(parent, terrain, name, x, z, yaw);
            Place(parent, terrain, "HayStack", 3.56f, 4.0f, 6f);
            Place(parent, terrain, "HayStack", -3.57f, -2.7f, 100f);
            Place(parent, terrain, "HayStack", 13.9f, 6.3f, -13f);
            Place(parent, terrain, "HayStack", -17.7f, -18.1f, 38f);
            Place(parent, terrain, "HayStack", 29.7f, -18.4f, 50f);
            Place(parent, terrain, "WoodCrate", 3.95f, -4.1f, 8f);
            Place(parent, terrain, "WoodCrate", 4.1f, -2.75f, -10f);
            Place(parent, terrain, "WoodCrate", -4.3f, 5.8f, 37f);
            Place(parent, terrain, "WoodCrate", 12.9f, -9.8f, 40f);
            Place(parent, terrain, "WoodCrate", -12.2f, 6.5f, -12f);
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
            Place(parent, terrain, "YoungBirch", -11.7f, 7.4f, 25f);
            for (var index = 0; index < 64; index++)
            {
                var x = (float)(random.NextDouble() * 116 - 58);
                var z = (float)(random.NextDouble() * 100 - 50);
                if (Mathf.Abs(x) < 13f && Mathf.Abs(z) < 17f || Mathf.Abs(x - 7f) < 4f) continue;
                Place(parent, terrain, index % 3 == 0 ? "DryTuft" : "MeadowTuft", x, z,
                    (float)random.NextDouble() * 360f, .78f + (float)random.NextDouble() * .47f);
            }

            Place(parent, terrain, "Hawthorn", -15f, -9f, 20f);
            Place(parent, terrain, "LowScrub", 18f, -16f, 41f);
        }

        private static void PlaceBoundary(Transform parent, Terrain terrain)
        {
            foreach (var side in new[] { -1f, 1f })
            {
                for (var x = -102f; x <= 102f; x += 6f)
                    Place(parent, terrain, "StoneWallLow", x, side * 82f, 0f, 1.20f);
                for (var z = -78f; z <= 78f; z += 6f)
                    Place(parent, terrain, "StoneWallLow", side * 102f, z, 90f, 1.20f);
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
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Prefabs/Environment/Hamlet/" + prefab +
                                                                  ".prefab");
            if (asset == null)
                asset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Prefabs/Environment/" + prefab + ".prefab");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            instance.transform.SetParent(parent);
            instance.transform.SetPositionAndRotation(Ground(terrain, x, z), Quaternion.Euler(0f, yaw, 0f));
            instance.transform.localScale = Vector3.one * scale;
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
