using System;
using System.Linq;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Penetration.EditorTools
{
    internal static class MarkIAuthoring
    {
        private const string Root = "Assets/Penetration/";
        private const string Art = Root + "Art/Vehicles/MarkI/";
        private const string ModelPath = Art + "MarkI.fbx";
        private const string PrefabPath = Root + "Prefabs/Vehicles/MarkI.prefab";

        [MenuItem("Penetration/Authoring/Regenerate Mark I Male")]
        public static void Run()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            importer.isReadable = true;
            importer.bakeAxisConversion = true;
            importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.SaveAndReimport();

            var gun = Weapon();
            var profile = Combat(gun);
            var mobility = Physics();
            Vehicle(profile, gun, mobility);
            AssetDatabase.SaveAssets();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Connect<ProvingGroundRange>("ProvingGround", range => range.ConfigureAlternate(prefab));
            Connect<DuelMatch>("Duel", duel => duel.ConfigureAlternate(prefab));
            Connect<ArmorViewer>("ArmorViewer", viewer => viewer.ConfigureAlternate(prefab, profile));
            Connect<GameMenu>("MainMenu", menu => menu.ConfigureCatalog(
                AssetDatabase.LoadAssetAtPath<TankCombatProfile>(Root + "Data/RenaultFTCombat.asset"),
                AssetDatabase.LoadAssetAtPath<TrackedVehicleProfile>(Root + "Data/RenaultFTPhysics.asset"), profile, mobility));
            AssetDatabase.SaveAssets();
            Debug.Log("Mark I Male data, prefab and mode bindings saved.");
        }

        private static void Connect<T>(string name, Action<T> configure) where T : MonoBehaviour
        {
            var scene = EditorSceneManager.OpenScene(Root + "Scenes/" + name + ".unity");
            var component = UnityEngine.Object.FindAnyObjectByType<T>();
            configure(component);
            EditorUtility.SetDirty(component);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static WeaponDefinition Weapon()
        {
            var asset = Asset<WeaponDefinition>(Root + "Data/MarkI57mm.asset");
            asset.Id = "hotchkiss.6pdr";
            asset.Label = "Hotchkiss · 57 мм";
            asset.MinimumYaw = -46f;
            asset.MaximumYaw = 46f;
            asset.YawSpeed = 24f;
            asset.PitchSpeed = 19f;
            asset.Depression = 12f;
            asset.Elevation = 20f;
            asset.ReloadSeconds = 6.4f;
            asset.MinimumSpread = .82f;
            asset.MaximumSpread = 4.25f;
            asset.MoveSpread = .42f;
            asset.HullTurnSpread = .66f;
            asset.Recovery = .98f;
            asset.SettledCenterBias = 3.7f;
            asset.SetSlots(new Ammunition
            {
                Id = "6pdr.ap", Label = "ББ", Capacity = 22, Damage = 120, Penetration = 95,
                ModuleDamage = 43, CrewDamage = 38, InteriorReach = 4.5f, Speed = 149, Drop = 6.0f, Lifetime = 2.3f
            }, new Ammunition
            {
                Id = "6pdr.he", Label = "ОФ", Capacity = 8, Damage = 156, Penetration = 38,
                ModuleDamage = 50, CrewDamage = 44, InteriorReach = 2.3f, Speed = 115, Drop = 7.4f, Lifetime = 2.3f,
                Appearance = AmmunitionAppearance.HighExplosive
            });
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static TankCombatProfile Combat(WeaponDefinition gun)
        {
            var profile = Asset<TankCombatProfile>(Root + "Data/MarkICombat.asset");
            profile.Id = "mark-i.male.1916";
            profile.ModelName = "Mark I Male";
            profile.MainWeapon = gun;
            profile.Role = VehicleRole.AntiTankSupport;
            profile.Health = 650;
            profile.ViewRange = 98;
            profile.ViewOrigin = new Vector3(0, 2.26f, 2.05f);
            profile.StationaryConcealment = .18f;
            profile.MovingConcealment = .08f;
            profile.FiringConcealment = .01f;
            profile.ConcealmentRecovery = 4.25f;
            profile.TacticalHullArmor = new Vector3(90, 23, 48);
            profile.Modules = new[]
            {
                Module(ModuleId.Engine, "Двигатель", "Двигатель в средней части корпуса",
                    Box(0, .96f, -.35f, .78f, .99f, 1.55f), 143, .64f, .24f, 8, CriticalEffect.Fire),
                Module(ModuleId.LeftTrack, "Левая гусеница", "Ходовая левого борта", default, 139, .70f, 0, 5.4f),
                Module(ModuleId.RightTrack, "Правая гусеница", "Ходовая правого борта", default, 139, .70f, 0, 5.4f),
                Module(ModuleId.Gun, "Левое орудие", "Ствол и затвор левого 57-мм орудия",
                    Box(-1.63f, 1.45f, .59f, .48f, .46f, .50f), 107, .74f, 0, 6),
                Module(ModuleId.SecondaryGun, "Правое орудие", "Ствол и затвор правого 57-мм орудия",
                    Box(1.63f, 1.45f, .59f, .48f, .46f, .50f), 107, .74f, 0, 6),
                Module(ModuleId.Traverse, "Левое наведение", "Привод левой установки",
                    Box(-1.63f, 1.04f, .54f, .50f, .29f, .50f), 100, .66f, 0, 6.5f),
                Module(ModuleId.SecondaryTraverse, "Правое наведение", "Привод правой установки",
                    Box(1.63f, 1.04f, .54f, .50f, .29f, .50f), 100, .66f, 0, 6.5f),
                Module(ModuleId.FuelTank, "Топливная система", "Подача топлива к двигателю",
                    Box(0, 1.14f, 1.29f, .64f, .53f, .50f), 106, .86f, .40f, 8.5f, CriticalEffect.Fire),
                Module(ModuleId.AmmoRack, "Левая боеукладка", "Боеприпасы левой установки",
                    Box(-1.36f, .85f, -.50f, .47f, .48f, .72f), 120, .80f, .55f, 9, CriticalEffect.Detonation),
                Module(ModuleId.SecondaryAmmoRack, "Правая боеукладка", "Боеприпасы правой установки",
                    Box(1.36f, .85f, -.50f, .47f, .48f, .72f), 120, .80f, .55f, 9, CriticalEffect.Detonation)
            };
            profile.Crew = new[]
            {
                Member("Механик-водитель", "Ведение машины", CrewRole.Driver, .44f, 1.80f, 1.70f),
                Member("Командир", "Наблюдение и управление экипажем", CrewRole.Commander, -.44f, 1.80f, 1.70f),
                Member("Левый наводчик", "Наводит левую установку", CrewRole.Gunner, -1.50f, 1.40f, .17f, "6pdr.left"),
                Member("Правый наводчик", "Наводит правую установку", CrewRole.Gunner, 1.50f, 1.40f, .17f, "6pdr.right"),
                Member("Левый заряжающий", "Обслуживает левое орудие", CrewRole.Loader, -1.57f, 1.36f, -.58f, "6pdr.left"),
                Member("Правый заряжающий", "Обслуживает правое орудие", CrewRole.Loader, 1.57f, 1.36f, -.58f, "6pdr.right"),
                Member("Левый трансмиссионщик", "Управляет левой бортовой передачей", CrewRole.Transmission, -.57f, 1.10f, -1.45f),
                Member("Правый трансмиссионщик", "Управляет правой бортовой передачей", CrewRole.Transmission, .57f, 1.10f, -1.45f)
            };
            EditorUtility.SetDirty(profile);
            if (!profile.IsValid()) throw new InvalidOperationException("Invalid Mark I combat profile.");
            return profile;
        }

        private static LocalHitBox Box(float x, float y, float z, float width, float height, float length) =>
            new() { Center = new Vector3(x, y, z), Size = new Vector3(width, height, length) };

        private static CrewSpec Member(string label, string purpose, CrewRole role, float x, float y, float z,
            string installation = null) => new()
        {
            Label = label, Purpose = purpose, Roles = role, Integrity = 108f,
            Volume = Box(x, y, z, .40f, .78f, .43f), InstallationId = installation
        };

        private static ModuleSpec Module(ModuleId id, string label, string purpose, LocalHitBox volume, float hp,
            float damaged, float critical, float recovery, CriticalEffect effect = CriticalEffect.None) => new()
        {
            Id = id, Label = label, Purpose = purpose, Integrity = hp, DamagedAt = hp * .73f,
            CriticalAt = hp * .24f, RecoverTo = hp * .55f, RecoverySeconds = recovery,
            RecoveryProtection = id is ModuleId.LeftTrack or ModuleId.RightTrack ? 2.4f : 0f,
            DamagedFactor = damaged, CriticalFactor = critical, OnCritical = effect,
            FireDuration = 6f, FireDamagePerSecond = 8,
            Volumes = volume.Size == Vector3.zero ? Array.Empty<LocalHitBox>() : new[] { volume }
        };

        private static void Vehicle(TankCombatProfile combat, WeaponDefinition weapon, TrackedVehicleProfile mobility)
        {
            var root = new GameObject("Mark I Male");
            try
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
                model.transform.SetParent(root.transform, false);
                var parts = model.GetComponentsInChildren<Transform>();
                Transform Find(string name) => parts.Single(part => part.name == name);
                if (Find("Armor_Nose").GetComponent<MeshRenderer>().bounds.center.z < 0f)
                    model.transform.localRotation = Quaternion.Euler(0, 180f, 0);
                var leftPivot = Find("Yaw_L").position;
                if (Mathf.Abs(leftPivot.y - 1.445f) > .01f || Mathf.Abs(leftPivot.z - .59f) > .01f)
                    throw new InvalidOperationException($"Unexpected FBX axes at gun pivot: {leftPivot}");

                var palette = Materials();
                foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(material =>
                        material != null && palette.TryGetValue(material.name, out var replacement) ? replacement :
                            throw new InvalidOperationException($"Unknown material on {renderer.name}")).ToArray();

                var body = root.AddComponent<Rigidbody>();
                body.mass = 28000f;
                var tracks = root.AddComponent<TrackedVehicle>();
                tracks.Configure(mobility, UnityEngine.Physics.DefaultRaycastLayers);
                Collision(root.transform);

                var names = new[] { "L", "R" }.OrderBy(side => Find("Yaw_" + side).position.x).ToArray();
                var mounts = new GunMount[2];
                for (var side = 0; side < mounts.Length; side++)
                {
                    var left = side == 0;
                    var name = names[side];
                    var yaw = Find("Yaw_" + name);
                    var mount = Child(root.transform, "Installation " + (left ? "L" : "R"), Vector3.zero)
                        .gameObject.AddComponent<GunMount>();
                    mount.Configure(yaw, Find("Gun_" + name), Find("Muzzle_" + name));
                    var sight = Child(root.transform, "Optics " + (left ? "L" : "R"),
                        new Vector3(yaw.position.x, 1.91f, yaw.position.z + .28f));
                    mount.ConfigureInstallation(left ? "6pdr.left" : "6pdr.right", left ? "Левое" : "Правое",
                        weapon, left ? ModuleId.Gun : ModuleId.SecondaryGun,
                        left ? ModuleId.Traverse : ModuleId.SecondaryTraverse,
                        left ? ModuleId.AmmoRack : ModuleId.SecondaryAmmoRack, sight, ArmamentGroup.Main, .85f);
                    mounts[side] = mount;
                }

                var panels = model.GetComponentsInChildren<MeshFilter>().Where(part =>
                    part.name.StartsWith("Armor_", StringComparison.Ordinal) || part.name is "Gun_L" or "Gun_R").ToArray();
                var armor = panels.Select(part => Plate(part.name, names[0])).ToArray();
                var actor = root.AddComponent<CombatVehicle>();
                actor.ConfigureInstallations(combat, combat.ModelName, mounts, panels, armor);
                actor.ConfigureSighting(panels.Where(part => part.name is "Armor_Cabin" or "Armor_Nose" or
                    "Armor_RearSlope" or "Armor_TrackFrame_L" or "Armor_TrackFrame_R").ToArray());
                var leftShoes = Shoes(names[0]);
                var rightShoes = Shoes(names[1]);
                var sharedShoe = leftShoes[0].GetComponent<MeshFilter>().sharedMesh;
                foreach (var shoe in leftShoes.Concat(rightShoes))
                    shoe.GetComponent<MeshFilter>().sharedMesh = sharedShoe;
                var marking = Find("Finish_Stencil").GetComponent<MeshRenderer>();
                marking.enabled = false;
                root.AddComponent<TrackedVehicleVisuals>().Configure(leftShoes, rightShoes, new[]
                {
                    palette["MarkI_Paint"], palette["Grey"], palette["Solomon"]
                }, marking, 2, Wheels(names[0]), Wheels(names[1]));
                if (PrefabUtility.SaveAsPrefabAsset(root, PrefabPath) == null)
                    throw new InvalidOperationException("Cannot save the Mark I prefab.");

                Transform[] Shoes(string side) => parts.Where(part =>
                    part.name.StartsWith("Track_" + side + "_Link_", StringComparison.Ordinal))
                    .OrderBy(part => part.name, StringComparer.Ordinal).ToArray();

                TrackedVehicleVisuals.Wheel[] Wheels(string side) => new[] { "Idler", "Drive" }
                    .Select(type => Find("TrackWheel_" + type + "_" + side))
                    .Select(pivot => new TrackedVehicleVisuals.Wheel
                    {
                        Pivot = pivot, Radius = pivot.GetComponent<MeshRenderer>().bounds.extents.y
                    }).ToArray();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static ArmorPlate Plate(string name, string leftSuffix)
        {
            var left = name.EndsWith("_" + leftSuffix, StringComparison.Ordinal);
            var side = left ? "Левая" : "Правая";
            if (name.StartsWith("Armor_TrackFrame_", StringComparison.Ordinal))
                return new ArmorPlate(side + " гусеница", 11, left ? ModuleId.LeftTrack : ModuleId.RightTrack, true);
            if (name.StartsWith("Gun_", StringComparison.Ordinal))
                return new ArmorPlate(left ? "Левый ствол" : "Правый ствол", 16,
                    left ? ModuleId.Gun : ModuleId.SecondaryGun, true);
            if (name.StartsWith("Armor_Shield_", StringComparison.Ordinal))
                return new ArmorPlate(left ? "Левый орудийный щит" : "Правый орудийный щит", 105);
            if (name.StartsWith("Armor_SponsonDoor_", StringComparison.Ordinal))
                return new ArmorPlate("Дверца спонсона", 42);
            if (name.StartsWith("Armor_SponsonRoof", StringComparison.Ordinal) ||
                name.StartsWith("Armor_SponsonFloor", StringComparison.Ordinal))
                return new ArmorPlate("Горизонталь спонсона", 23);
            if (name.StartsWith("Armor_Sponson_", StringComparison.Ordinal))
            {
                var segment = name.Split('_')[3];
                if (segment is "5" or "6" or "7" or "8")
                    return new ArmorPlate("Броневая рамка щита", 100);
                var front = segment == "9" || name.EndsWith("_Lower_8", StringComparison.Ordinal) ||
                            name.EndsWith("_Lower_9", StringComparison.Ordinal);
                return front ? new ArmorPlate("Лицевая стенка спонсона", 91) :
                    new ArmorPlate("Стенка спонсона", 32);
            }
            if (name.StartsWith("Armor_Visor_", StringComparison.Ordinal)) return new ArmorPlate("Смотровой щиток", 102);
            if (name.StartsWith("Armor_CabinHatch_", StringComparison.Ordinal)) return new ArmorPlate("Люк рубки", 38);
            if (name.StartsWith("Armor_HullSide_", StringComparison.Ordinal)) return new ArmorPlate("Борт корпуса", 23);
            return name switch
            {
                "Armor_Glacis" => new ArmorPlate("Наклонный лоб", 83),
                "Armor_Nose" => new ArmorPlate("Лоб корпуса", 90),
                "Armor_FrontLower" => new ArmorPlate("Нижний лоб", 82),
                "Armor_Cabin" => new ArmorPlate("Рубка", 100),
                "Armor_RoofHatch" => new ArmorPlate("Верхний люк", 29),
                "Armor_RearSlope" => new ArmorPlate("Кормовой скос", 48),
                "Armor_RearLower" => new ArmorPlate("Корма", 51),
                "Armor_Roof" => new ArmorPlate("Крыша", 21),
                _ => new ArmorPlate("Днище", 18)
            };
        }

        private static TrackedVehicleProfile Physics()
        {
            var profile = Asset<TrackedVehicleProfile>(Root + "Data/MarkIPhysics.asset");
            var data = new SerializedObject(profile);
            data.FindProperty("mass").floatValue = 28000f;
            data.FindProperty("centerOfMass").vector3Value = new Vector3(0, .93f, -1.11f);
            data.FindProperty("halfTrackGauge").floatValue = 1.32f;
            data.FindProperty("mountHeight").floatValue = .60f;
            data.FindProperty("rayLength").floatValue = .846f;
            data.FindProperty("travel").floatValue = .40f;
            data.FindProperty("edgeProbeRadius").floatValue = .13f;
            data.FindProperty("spring").floatValue = 100000f;
            data.FindProperty("damper").floatValue = 13500f;
            data.FindProperty("forwardSpeed").floatValue = 3.25f;
            data.FindProperty("reverseSpeed").floatValue = 2.0f;
            data.FindProperty("trackForce").floatValue = 40100f;
            data.FindProperty("longitudinalGrip").floatValue = .89f;
            data.FindProperty("lateralGrip").floatValue = .44f;
            data.FindProperty("rollingResistance").floatValue = .034f;
            var stations = new[] { -3.27f, -2.57f, -1.86f, -1.15f, -.44f, .27f };
            var offsets = data.FindProperty("stationOffsets");
            offsets.arraySize = stations.Length;
            for (var i = 0; i < stations.Length; i++) offsets.GetArrayElementAtIndex(i).floatValue = stations[i];
            data.ApplyModifiedPropertiesWithoutUndo();
            return profile;
        }

        private static void Collision(Transform root)
        {
            var node = Child(root, "Physical envelope", Vector3.zero);
            var trackContact = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(
                Root + "Art/Vehicles/RenaultFT/TrackContact.asset");
            Shape("Hull", new Vector3(0, 1.30f, .04f), new Vector3(1.98f, 1.72f, 5.45f));
            Shape("Casemate", new Vector3(0, 2.22f, 1.60f), new Vector3(1.69f, .46f, 1.02f));
            foreach (var side in new[] { -1, 1 })
            {
                Shape("Sponson", new Vector3(side * 1.63f, 1.34f, -.21f), new Vector3(.78f, 1.41f, 1.85f));
                Shape("Lower track", new Vector3(side * 1.32f, .39f, -1.53f), new Vector3(.49f, .48f, 4.25f), 0, trackContact);
                Shape("Raised approach", new Vector3(side * 1.32f, .985f, 2.02f), new Vector3(.49f, .44f, 3.85f),
                    -22f, trackContact);
            }

            void Shape(string name, Vector3 position, Vector3 size, float pitch = 0, PhysicsMaterial material = null)
            {
                var part = Child(node, name, position);
                part.gameObject.layer = 2;
                part.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                var shape = part.gameObject.AddComponent<BoxCollider>();
                shape.size = size;
                shape.sharedMaterial = material;
            }
        }

        private static System.Collections.Generic.Dictionary<string, Material> Materials()
        {
            foreach (var name in new[] { "Service", "Grey", "Solomon", "Steel", "PaintMS", "SteelMS", "Relief", "Occlusion" })
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(Art + "Textures/" + name + ".png");
                importer.textureType = name == "Relief" ? TextureImporterType.NormalMap : TextureImporterType.Default;
                importer.sRGBTexture = name is "Service" or "Grey" or "Solomon" or "Steel";
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.maxTextureSize = 512;
                importer.SaveAndReimport();
            }
            var result = new System.Collections.Generic.Dictionary<string, Material>();
            Add("MarkI_Paint", "Service", Color.white, true);
            Add("Grey", "Grey", Color.white, true);
            Add("Solomon", "Solomon", Color.white, true);
            Add("MarkI_Rivets", "Steel", new Color(.62f, .56f, .46f));
            Add("MarkI_Track", "Steel", new Color(.43f, .37f, .30f));
            Add("MarkI_Wear", "Steel", new Color(.63f, .58f, .49f));
            Add("MarkI_Steel", "Steel", new Color(.53f, .50f, .41f));
            Add("MarkI_Shield", "Steel", new Color(.69f, .68f, .60f));
            Add("MarkI_Gun", "Steel", new Color(.48f, .52f, .52f));
            Add("MarkI_Dark", "Steel", new Color(.24f, .23f, .20f));
            Add("MarkI_Exhaust", "Steel", new Color(.57f, .38f, .27f));
            Add("MarkI_Dust", "Steel", new Color(.61f, .53f, .43f));
            Add("MarkI_Stencil", "Steel", new Color(.89f, .84f, .71f), true);
            return result;

            void Add(string name, string albedo, Color tint, bool paint = false)
            {
                var path = Art + name + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(material, path);
                }
                material.SetColor("_BaseColor", tint);
                material.SetTexture("_BaseMap", Texture(albedo));
                material.SetTexture("_MetallicGlossMap", Texture(paint ? "PaintMS" : "SteelMS"));
                material.SetTexture("_BumpMap", Texture("Relief"));
                material.SetTexture("_OcclusionMap", Texture("Occlusion"));
                material.SetFloat("_BumpScale", paint ? .35f : .55f);
                material.SetFloat("_Smoothness", name is "MarkI_Track" or "MarkI_Dust" ? .61f : .91f);
                material.SetFloat("_OcclusionStrength", .73f);
                material.enableInstancing = true;
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                material.EnableKeyword("_NORMALMAP");
                material.EnableKeyword("_OCCLUSIONMAP");
                EditorUtility.SetDirty(material);
                result.Add(name, material);
            }
        }

        private static Texture2D Texture(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "Textures/" + name + ".png");

        private static T Asset<T>(string path) where T : ScriptableObject
        {
            var current = AssetDatabase.LoadAssetAtPath<T>(path);
            if (current != null) return current;
            current = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(current, path);
            return current;
        }

        private static Transform Child(Transform parent, string name, Vector3 position)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            child.localPosition = position;
            return child;
        }
    }
}
