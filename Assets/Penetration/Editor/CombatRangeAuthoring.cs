using System;
using System.Linq;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Penetration.EditorTools
{
    internal static class CombatRangeAuthoring
    {
        private const string Root = "Assets/Penetration/";
        private const string ScenePath = Root + "Scenes/ProvingGround.unity";
        private const string PrefabPath = Root + "Prefabs/Vehicles/RenaultFT.prefab";

        [MenuItem("Penetration/Authoring/Build R3 combat range")]
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var driver = UnityEngine.Object.FindAnyObjectByType<ProvingGroundDriver>();
            if (driver == null) throw new InvalidOperationException("Proving ground driver is missing.");
            var courses = scene.GetRootGameObjects().Single(node => node.name == "Courses").transform;
            PlaceCourseSign(courses, "РАЗГОН", -17.5f);
            PlaceCourseSign(courses, "СКОЛЬЗКО", 16.5f);
            var generated = scene.GetRootGameObjects().SingleOrDefault(node => node.name == "R3 Combat Range");
            if (generated != null) UnityEngine.Object.DestroyImmediate(generated);
            var rangeRoot = new GameObject("R3 Combat Range");
            var range = rangeRoot.AddComponent<ProvingGroundRange>();

            var definition = LoadOrCreate<WeaponDefinition>(Root + "Data/SA18.asset");
            definition.Id = "puteaux.sa18";
            definition.Label = "SA18 · 37 мм";
            definition.MinimumSpread = 1.30f;
            definition.SettledCenterBias = 5f;
            definition.CloseFocusChance = .84f;
            definition.CloseFocusRadius = .04f;
            definition.CloseFocusRange = 72f;
            definition.SetSlots(
                new Ammunition
                {
                    Id = "sa18.ap", Label = "ББ", Capacity = 24, Damage = 70, Penetration = 68,
                    ModuleDamage = 34, CrewDamage = 32, InteriorReach = 3.8f,
                    Speed = 126, Drop = 6f, Lifetime = 2.3f
                },
                new Ammunition
                {
                    Id = "sa18.he", Label = "ОФ", Appearance = AmmunitionAppearance.HighExplosive, Capacity = 12,
                    Damage = 110, Penetration = 35,
                    ModuleDamage = 44, CrewDamage = 40, InteriorReach = 2.1f,
                    Speed = 104, Drop = 7.5f, Lifetime = 2.3f
                });
            var profile = LoadOrCreate<TankCombatProfile>(Root + "Data/RenaultFTCombat.asset");
            profile.Id = "renault-ft.girod.sa18";
            profile.ModelName = "Renault FT";
            profile.MainWeapon = definition;
            EditorUtility.SetDirty(definition);
            EditorUtility.SetDirty(profile);

            var player = ConfigureVehicle(driver.Vehicle.gameObject, profile, "Renault FT");
            var targets = new[]
            {
                Target(rangeRoot.transform, profile, new Vector3(-2f, .035f, -3f), 180f, "FT · фронт 22 м"),
                Target(rangeRoot.transform, profile, new Vector3(9, .035f, 13f), 93f, "FT · борт 39 м"),
                Target(rangeRoot.transform, profile, new Vector3(-15, .035f, 20f), 25f, "FT · под углом 47 м"),
                Target(rangeRoot.transform, profile, new Vector3(17, .035f, 31f), 160f, "FT · за укрытием")
            };
            var pad = Child(rangeRoot.transform, "Service pad", new Vector3(-2f, .028f, -28.1f));
            var ochre = Material("Range markings", new Color(.80f, .50f, .18f));
            var muted = Material("Range boards", new Color(.085f, .11f, .095f));
            var masonry = Material("Range shelter", new Color(.36f, .35f, .28f));
            for (var side = -1; side <= 1; side += 2)
            {
                Mark(pad, "Service bay", new Vector3(side * 1.55f, 0f, 0f), new Vector3(.09f, .012f, 2.9f), ochre);
                Mark(rangeRoot.transform, "Firing lane", new Vector3(-2 + side * 2.25f, .032f, -19f),
                    new Vector3(.10f, .014f, 9f), ochre);
            }

            Label(rangeRoot.transform, "ПОЛИГОН · ОГОНЬ", new Vector3(9.2f, 1.14f, -31.5f), muted, 2.15f);
            Label(rangeRoot.transform, "T · УЧЕБНЫЙ УДАР", new Vector3(-9.8f, 1.03f, -31f), muted, 2f);
            Label(rangeRoot.transform, "ПЛИТА", new Vector3(-17.8f, 1.31f, 3.9f), muted, 1.8f);
            Label(rangeRoot.transform, "КОСАЯ ПЛИТА", new Vector3(20.3f, 1.2f, 4.9f), muted, 2.2f);
            Plate(rangeRoot.transform, profile, new Vector3(-10, .63f, 4f), 0f, 130f, "Учебная плита", masonry);
            Plate(rangeRoot.transform, profile, new Vector3(5.4f, .63f, 5f), 79f, 27f, "Косая плита", masonry);
            Box(rangeRoot.transform, "Cover before FT", new Vector3(16.1f, 1.16f, 25.9f),
                new Vector3(3.5f, 2.32f, .45f), masonry, true);
            range.Configure(player, targets, pad);
            driver.SetRange(range);
            if (!driver.TryGetComponent<CombatHud>(out _)) driver.gameObject.AddComponent<CombatHud>();
            EditorUtility.SetDirty(driver);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save R3 scene.");
            AssetDatabase.SaveAssets();
            Debug.Log("R3 range saved: one player, four Renault FT targets, two study plates and a service pad.");
        }

        [MenuItem("Penetration/Authoring/Fit R3 weak spots")]
        public static void FitWeakSpots()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            foreach (var root in scene.GetRootGameObjects())
            foreach (var actor in root.GetComponentsInChildren<CombatVehicle>())
                if (actor.Mount != null)
                    ConfigureWeakSpots(actor);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Cannot save R3 weak spots.");
        }

        private static void ConfigureWeakSpots(CombatVehicle actor)
        {
            var root = actor.transform;
            var parts = root.GetComponentsInChildren<Transform>();
            var visor = parts.Single(part => part.name == "Driver_Visor_Hinge");
            var lid = parts.Single(part => part.name == "Cupola_Lid");
            var front = root.Find("R3 Hit Zones/Верхний лоб").GetComponent<BoxCollider>();
            var physicalCupola = root.Find("R2 physical outline/Cupola").GetComponent<Collider>();

            // Наклон и края ВЛД между передними сечениями корпуса в конвейере Renault FT.
            var plateNormal = new Vector3(0f, .31f, .28f).normalized;
            front.transform.SetPositionAndRotation(
                root.TransformPoint(new Vector3(0f, 1.27f, .835f) + plateNormal * .015f),
                root.rotation * Quaternion.LookRotation(plateNormal));
            front.size = new Vector3(.95f, .44f, .10f);

            var slit = WeakSpotChild(visor, "Смотровая щель мехвода");
            // Центр тёмной вставки Driver_Visor_Hinge из конвейера Renault FT.
            slit.SetPositionAndRotation(root.TransformPoint(new Vector3(0f, 1.296f, .884f)),
                root.rotation * Quaternion.LookRotation(new Vector3(0f, .65f, .76f)));
            if (!slit.TryGetComponent<BoxCollider>(out var slitShape))
                slitShape = slit.gameObject.AddComponent<BoxCollider>();
            slitShape.size = new Vector3(.205f, .024f, .014f);
            slitShape.isTrigger = true;
            if (!slit.TryGetComponent<CombatHitZone>(out var slitZone))
                slitZone = slit.gameObject.AddComponent<CombatHitZone>();
            slitZone.Configure(actor, slit.name, 32f, ModuleId.None, visor, proxy: front);

            var hatch = WeakSpotChild(lid, "Верхний люк");
            if (!hatch.TryGetComponent<MeshCollider>(out var hatchShape))
                hatchShape = hatch.gameObject.AddComponent<MeshCollider>();
            hatchShape.sharedMesh = lid.GetComponent<MeshFilter>().sharedMesh;
            hatchShape.convex = true;
            hatchShape.isTrigger = true;
            if (!hatch.TryGetComponent<CombatHitZone>(out var hatchZone))
                hatchZone = hatch.gameObject.AddComponent<CombatHitZone>();
            hatchZone.Configure(actor, hatch.name, 42f, ModuleId.None, lid, proxy: physicalCupola);
        }

        private static Transform WeakSpotChild(Transform surface, string name)
        {
            var node = surface.Find(name);
            if (node == null) node = Child(surface, name, Vector3.zero);
            node.gameObject.layer = LayerMask.NameToLayer("CombatHit");
            return node;
        }

        private static void PlaceCourseSign(Transform courses, string text, float x)
        {
            var panel = courses.Find(text + " panel");
            var displacement = x - panel.localPosition.x;
            foreach (Transform item in courses)
                if (item.name.StartsWith(text + " ", StringComparison.Ordinal))
                    item.localPosition += Vector3.right * displacement;
        }

        private static CombatVehicle Target(Transform parent, TankCombatProfile profile, Vector3 position, float yaw,
            string label)
        {
            var node = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            node.name = label;
            node.transform.SetParent(parent, false);
            node.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            node.GetComponent<TrackedVehicle>().enabled = false;
            var body = node.GetComponent<Rigidbody>();
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.isKinematic = true;
            node.GetComponent<RenaultFTVisuals>().enabled = false;
            return ConfigureVehicle(node, profile, label);
        }

        internal static CombatVehicle ConfigureVehicle(GameObject node, TankCombatProfile profile, string label)
        {
            var root = node.transform;
            var all = root.GetComponentsInChildren<Transform>();
            var turret = all.Single(part => part.name == "Turret_Yaw");
            var gun = all.Single(part => part.name == "Gun_Pitch_SA18");
            var muzzle = all.Single(part => part.name == "Muzzle");
            if (!node.TryGetComponent<GunMount>(out var mount)) mount = node.AddComponent<GunMount>();
            mount.Configure(turret, gun, muzzle);
            if (!node.TryGetComponent<CombatVehicle>(out var actor)) actor = node.AddComponent<CombatVehicle>();
            actor.Configure(profile, mount, label);
            actor.ConfigureSighting(node.GetComponentsInChildren<MeshFilter>().Where(filter =>
                filter.name is "Hull" or "Turret_Girod_Casting" or "Cupola_Lid").ToArray());

            foreach (var parent in new[] { root, turret, gun })
            {
                var previous = parent.Find("R3 Hit Zones");
                if (previous != null) UnityEngine.Object.DestroyImmediate(previous.gameObject);
            }

            var hullZones = Child(root, "R3 Hit Zones", Vector3.zero);
            Zone(actor, hullZones, root, "Нижний лоб", new Vector3(0, .69f, 1.17f),
                new Vector3(.72f, .40f, 1.03f), 37f, ModuleId.None, 49f, 24f);
            Zone(actor, hullZones, root, "Верхний лоб", new Vector3(0, 1.10f, 1.17f),
                new Vector3(.72f, .42f, 1.03f), 37f, ModuleId.None, 75f, 25f);
            Zone(actor, hullZones, root, "Корпус", new Vector3(0, .91f, -.03f),
                new Vector3(.88f, .92f, 1.48f), 34f, ModuleId.None, 56f, 25f);
            Zone(actor, hullZones, root, "Моторный отсек", new Vector3(0, .82f, -1.23f),
                new Vector3(.82f, .75f, .95f), 26f, ModuleId.Engine, 31f, 21f);
            Zone(actor, hullZones, root, "Левая гусеница", new Vector3(-.70f, .47f, .01f),
                new Vector3(.31f, .80f, 3.71f), 16f, ModuleId.LeftTrack);
            Zone(actor, hullZones, root, "Правая гусеница", new Vector3(.70f, .47f, .01f),
                new Vector3(.31f, .80f, 3.71f), 16f, ModuleId.RightTrack);
            var turretZones = Child(turret, "R3 Hit Zones", Vector3.zero);
            Zone(actor, turretZones, root, "Башня", new Vector3(0, 1.68f, .291f),
                new Vector3(.86f, .47f, .83f), 38f, ModuleId.Traverse, 72f, 27f);
            var gunZones = Child(gun, "R3 Hit Zones", Vector3.zero);
            var gunWorldCenter = Vector3.Lerp(gun.position, muzzle.position, .65f);
            Zone(actor, gunZones, root, "Орудие", root.InverseTransformPoint(gunWorldCenter),
                new Vector3(.25f, .21f, .31f), 18f, ModuleId.Gun);
            ConfigureWeakSpots(actor);
            EditorUtility.SetDirty(mount);
            EditorUtility.SetDirty(actor);
            return actor;
        }

        private static void Zone(CombatVehicle actor, Transform parent, Transform orientation, string label,
            Vector3 position,
            Vector3 size, float armor, ModuleId module, float frontalArmor = 0f, float rearArmor = 0f)
        {
            var node = Child(parent, label, Vector3.zero);
            node.SetPositionAndRotation(orientation.TransformPoint(position), orientation.rotation);
            var layer = LayerMask.NameToLayer("CombatHit");
            if (layer >= 0) node.gameObject.layer = layer;
            var shape = node.gameObject.AddComponent<BoxCollider>();
            shape.isTrigger = true;
            shape.size = size;
            var surface = parent == actor.transform ? parent : parent.parent;
            node.gameObject.AddComponent<CombatHitZone>()
                .Configure(actor, label, armor, module, surface, frontalArmor, rearArmor);
        }

        private static void Plate(Transform parent, TankCombatProfile profile, Vector3 position, float yaw, float armor,
            string label, Material material)
        {
            var node = Child(parent, label, position);
            node.localRotation = Quaternion.Euler(0, yaw, 0);
            var actor = node.gameObject.AddComponent<CombatVehicle>();
            actor.Configure(profile, null, label);
            var size = new Vector3(1.45f, 1.22f, .18f);
            Box(node, "Metal study target", Vector3.zero, size, material, false);
            Zone(actor, node, node, label, Vector3.zero, size, armor, ModuleId.None);
        }

        private static void Label(Transform parent, string text, Vector3 position, Material material, float width)
        {
            var root = Child(parent, text, position);
            Box(root, "Board", Vector3.zero, new Vector3(width, .38f, .08f), material, false);
            Box(root, "Post", new Vector3(-width * .40f, -.56f, 0), new Vector3(.075f, 1.0f, .075f), material, false);
            var label = Child(root, "Text", new Vector3(0, 0, -.049f)).gameObject.AddComponent<TextMesh>();
            label.text = text;
            label.fontSize = 64;
            label.characterSize = Mathf.Min(.051f, width / (4.8f * text.Length));
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.color = new Color(.90f, .84f, .65f);
        }

        private static Transform Child(Transform parent, string name, Vector3 local)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = local;
            return node;
        }

        private static void Mark(Transform parent, string name, Vector3 position, Vector3 size, Material material) =>
            Box(parent, name, position, size, material, false);

        private static void Box(Transform parent, string name, Vector3 position, Vector3 size, Material material,
            bool solid)
        {
            var node = GameObject.CreatePrimitive(PrimitiveType.Cube);
            node.name = name;
            node.transform.SetParent(parent, false);
            node.transform.localPosition = position;
            node.transform.localScale = size;
            node.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!solid) UnityEngine.Object.DestroyImmediate(node.GetComponent<BoxCollider>());
        }

        private static Material Material(string name, Color color)
        {
            var path = Root + "Art/ProvingGround/" + name.Replace(' ', '_') + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", .22f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
