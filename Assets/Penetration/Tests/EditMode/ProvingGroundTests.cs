using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Penetration.Tests
{
    public sealed class ProvingGroundTests
    {
        private const string ScenePath = "Assets/Penetration/Scenes/ProvingGround.unity";

        [Test]
        public void WindowsPlayerStartsInMainMenuWithUrpProvingGroundAvailable()
        {
            var startupScene = EditorBuildSettings.scenes.FirstOrDefault(scene => scene.enabled);
            Assert.That(startupScene, Is.Not.Null, "В списке сборки нет включённых сцен.");
            Assert.That(startupScene.path, Is.EqualTo("Assets/Penetration/Scenes/MainMenu.unity"));
            Assert.That(EditorBuildSettings.scenes.Any(scene => scene.enabled && scene.path == ScenePath), Is.True);

            var pipeline = QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline;
            Assert.That(pipeline, Is.InstanceOf<UniversalRenderPipelineAsset>());

            var scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var roots = scene.GetRootGameObjects();
                Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<Camera>())
                    .Any(camera => camera.enabled && camera.CompareTag("MainCamera")), Is.True);
                Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<Light>())
                    .Any(light => light.enabled && light.type == LightType.Directional), Is.True);

                var ground = roots.SingleOrDefault(root => root.name == "Ground");
                Assert.That(ground, Is.Not.Null);
                var collider = ground.GetComponent<BoxCollider>();
                Assert.That(collider, Is.Not.Null);
                Assert.That(collider.enabled && !collider.isTrigger, Is.True);
                Assert.That(Vector3.Dot(ground.transform.up, Vector3.up), Is.EqualTo(1f).Within(0.001f));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
