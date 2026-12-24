using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Penetration.EditorTools
{
    public static class RenaultFTIntegration
    {
        private const string Art = "Assets/Penetration/Art/Vehicles/RenaultFT";
        private const string ModelPath = Art + "/RenaultFT.fbx";
        private const string MaterialDirectory = Art + "/Materials";
        private const string PrefabDirectory = "Assets/Penetration/Prefabs/Vehicles";
        private const string PrefabPath = PrefabDirectory + "/RenaultFT.prefab";
        private const string ScenePath = "Assets/Penetration/Scenes/ProvingGround.unity";
        private const string PaletteFile = "art-source/renault-ft/r2-preview/renault-ft-materials.json";

        public static void Import()
        {
            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            Require(importer != null, $"Не найден FBX {ModelPath}.");
            importer.bakeAxisConversion = true;
            importer.useFileScale = true;
            importer.globalScale = 1f;
            importer.preserveHierarchy = true;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.SaveAndReimport();

            ConfigureMaterials(importer);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            Require(model != null, "Unity не создал модель из FBX.");
            EnsureFolder(PrefabDirectory);

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var existing = scene.GetRootGameObjects().SingleOrDefault(obj => obj.name == "RenaultFT");
            Require(existing == null, "На полигоне уже есть экземпляр RenaultFT.");
            Require(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null, "Префаб RenaultFT уже существует.");
            var wrapper = new GameObject("RenaultFT");
            var modelInstance = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            modelInstance.transform.SetParent(wrapper.transform, false);

            var width = FindPart(wrapper, "Track_R").position - FindPart(wrapper, "Track_L").position;
            var forward = Vector3.Cross(width, Vector3.up);
            Require(forward.sqrMagnitude > 0.01f, "Не удалось определить направление модели FBX.");
            // Корневой объект игрового префаба сохраняет единичный масштаб и прямые оси.
            var orientation = Quaternion.AngleAxis(Vector3.SignedAngle(forward, Vector3.forward, Vector3.up), Vector3.up);
            modelInstance.transform.localRotation = orientation * modelInstance.transform.localRotation;

            var collision = new GameObject("HullCollider");
            collision.transform.SetParent(wrapper.transform, false);
            var box = collision.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.91f, -0.04f);
            box.size = new Vector3(0.91f, 0.82f, 3.14f);
            Validate(wrapper);

            var prefab = PrefabUtility.SaveAsPrefabAsset(wrapper, PrefabPath);
            Require(prefab != null, "Не удалось сохранить игровой префаб RenaultFT.");
            UnityEngine.Object.DestroyImmediate(wrapper);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.transform.position = new Vector3(-6f, 0.023f, 0f);

            var camera = scene.GetRootGameObjects().Select(obj => obj.GetComponent<Camera>())
                .Single(component => component != null && component.CompareTag("MainCamera"));
            camera.transform.position = instance.transform.position + new Vector3(4.45f, 3.5f, 6.78f);
            camera.transform.LookAt(instance.transform.position + new Vector3(0f, 1f, -0.28f));
            camera.orthographicSize = 1.83f;
            Require(EditorSceneManager.SaveScene(scene), "Не удалось сохранить полигон с экземпляром Renault FT.");
            AssetDatabase.SaveAssets();
            Verify();
        }

        public static void Verify()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var instance = scene.GetRootGameObjects().Single(obj => obj.name == "RenaultFT");
            Require(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(instance) == PrefabPath,
                "На полигоне должна быть ссылка на игровой префаб.");
            Validate(instance);
        }

        private static void ConfigureMaterials(ModelImporter importer)
        {
            var palette = JsonUtility.FromJson<Palette>(File.ReadAllText(PaletteFile));
            var specs = palette.materials.ToDictionary(item => item.name);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Require(shader != null, "Не найден шейдер Universal Render Pipeline/Lit.");
            EnsureFolder(MaterialDirectory);

            foreach (var spec in specs.Values)
            {
                var name = spec.name;
                var path = $"{MaterialDirectory}/{name.Replace(' ', '_')}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader);
                    AssetDatabase.CreateAsset(material, path);
                }
                material.shader = shader;
                material.SetColor("_BaseColor", new Color32((byte)spec.srgb[0], (byte)spec.srgb[1], (byte)spec.srgb[2], 255));
                material.SetFloat("_Metallic", spec.metallic);
                material.SetFloat("_Smoothness", spec.smoothness);
                EditorUtility.SetDirty(material);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), material);
            }
            AssetDatabase.SaveAssets();
            importer.SaveAndReimport();
        }

        private static void Validate(GameObject instance)
        {
            var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            Require(renderers.Length == 109, $"В импорте {renderers.Length} частей вместо 109.");
            Require(renderers.SelectMany(renderer => renderer.sharedMaterials).All(material => material != null &&
                material.shader.name == "Universal Render Pipeline/Lit"), "В префабе остались материалы без URP/Lit.");

            var bounds = new Bounds();
            var first = true;
            foreach (var filter in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    var point = filter.transform.TransformPoint(vertex);
                    if (first)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        first = false;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }
            var size = bounds.size;
            Require(Mathf.Abs(size.x - 1.740f) < 0.01f && Mathf.Abs(size.y - 2.130f) < 0.02f &&
                Mathf.Abs(size.z - 5.005f) < 0.02f, $"Неверные габариты модели Unity: {size}.");
            Require(Mathf.Abs(bounds.min.y - instance.transform.position.y) < 0.01f, "Опора модели смещена от начала координат.");

            var hull = FindPart(instance, "Hull");
            var turret = FindPart(instance, "Turret_Yaw");
            var gun = FindPart(instance, "Gun_Pitch_SA18");
            var muzzle = FindPart(instance, "Muzzle");
            Require(turret.parent == hull && gun.parent == turret && muzzle.parent == gun, "Нарушена иерархия орудия.");
            Require(FindPart(instance, "Track_L").position.x < FindPart(instance, "Track_R").position.x &&
                muzzle.position.z > gun.position.z, "После импорта перепутаны стороны или направление движения.");
            var parts = instance.GetComponentsInChildren<Transform>(true);
            Require(parts.Count(t => t.name.StartsWith("Track_", StringComparison.Ordinal) && t.name.Contains("_Link_")) == 64 &&
                parts.Count(t => t.name.StartsWith("RoadWheel_", StringComparison.Ordinal)) == 18,
                "Повторяющиеся детали ходовой потерялись при импорте.");
            Require(instance.GetComponentsInChildren<Collider>().Length == 1 && FindPart(instance, "HullCollider").GetComponent<BoxCollider>() != null,
                "В префабе должен быть отдельный простой коллайдер корпуса.");

            var oldYaw = turret.localRotation;
            var oldPitch = gun.localRotation;
            var turretPosition = turret.position;
            var hullMatrix = hull.localToWorldMatrix;
            var startMuzzle = muzzle.position;
            try
            {
                turret.Rotate(Vector3.up, 30f, Space.World);
                var beforePitch = muzzle.position;
                gun.Rotate(instance.transform.right, 12f, Space.World);
                Require((beforePitch - startMuzzle).magnitude > 0.1f &&
                    Mathf.Abs(muzzle.position.y - beforePitch.y) > 0.01f && hull.localToWorldMatrix == hullMatrix &&
                    Vector3.Distance(turret.position, turretPosition) < 0.001f, "Независимое движение пивотов не подтверждено.");
            }
            finally
            {
                gun.localRotation = oldPitch;
                turret.localRotation = oldYaw;
            }
            Debug.Log($"RenaultFT: {renderers.Length} мешей, габариты {size.x:F3} x {size.y:F3} x {size.z:F3} м, пивоты проверены.");
        }

        private static Transform FindPart(GameObject root, string name) => root.GetComponentsInChildren<Transform>(true)
            .Single(part => part.name == name);

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var separator = path.LastIndexOf('/');
            var parent = path[..separator];
            EnsureFolder(parent);
            Require(!string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, path[(separator + 1)..])),
                $"Не удалось создать папку {path}.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        [Serializable]
        private sealed class Palette
        {
            public MaterialSpec[] materials;
        }

        [Serializable]
        private sealed class MaterialSpec
        {
            public string name;
            public int[] srgb;
            public float metallic;
            public float smoothness;
        }
    }
}
