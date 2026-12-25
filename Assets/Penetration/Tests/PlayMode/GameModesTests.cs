using System.Collections;
using System.Linq;
using NUnit.Framework;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Penetration.Tests
{
    public sealed class GameModesTests
    {
        [UnityTest]
        public IEnumerator MenuLoadsOnlyArmorViewerAndReturns()
        {
            yield return SceneManager.LoadSceneAsync(GameModes.Menu);
            var menu = Object.FindAnyObjectByType<GameMenu>();
            Assert.That(menu, Is.Not.Null);
            Assert.That(Object.FindAnyObjectByType<CombatVehicle>(), Is.Null);
            menu.Open(GameModes.Armor);
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == GameModes.Armor);
            yield return null;

            var viewer = Object.FindAnyObjectByType<ArmorViewer>();
            Assert.That(viewer.Target.Profile.Id, Is.EqualTo(RenaultFTArmor.ProfileId));
            Assert.That(viewer.Target.GetComponentsInChildren<Collider>().Any(item => item.enabled), Is.False);
            Assert.That(SceneManager.sceneCount, Is.EqualTo(1));
            Assert.That(Object.FindAnyObjectByType<Terrain>(), Is.Null);
            Assert.That(Object.FindAnyObjectByType<GameMenu>(), Is.Null);

            viewer.Rotate(-27f, -17f);
            yield return new WaitForSecondsRealtime(.15f);
            var front = viewer.CollisionImage.GetPixels32();
            Assert.That(front.Count(pixel => pixel.a != 0), Is.GreaterThan(1000));
            var point = FindCheckPoint(viewer);
            var solid = viewer.Inspect(point);
            Assert.That(solid.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Assert.That(solid.Plate.Label, Is.EqualTo("Щиток мехвода"));
            Assert.That(solid.Margin, Is.GreaterThan(10f));
            viewer.SelectRound(1);
            yield return null;
            var explosive = viewer.Inspect(point);
            Assert.That(explosive.Plate, Is.SameAs(solid.Plate));
            Assert.That(explosive.Outcome, Is.EqualTo(HitOutcome.Blocked));
            Assert.That(explosive.Margin, Is.LessThan(-10f));
            var changed = viewer.CollisionImage.GetPixels32();
            Assert.That(changed.SequenceEqual(front), Is.False);
            viewer.Rotate(94f, 8f);
            yield return new WaitForSecondsRealtime(.15f);
            Assert.That(viewer.CollisionImage.GetPixels32().SequenceEqual(changed), Is.False);

            viewer.SelectRound(0);
            viewer.SelectView(ArmorViewMode.Modules);
            yield return null;
            var modules = viewer.CollisionImage.GetPixels32();
            Assert.That(modules.Count(pixel => pixel.a == 255), Is.GreaterThan(1000));
            viewer.SelectView(ArmorViewMode.Crew);
            yield return null;
            var crew = viewer.CollisionImage.GetPixels32();
            Assert.That(crew.Count(pixel => pixel.a == 255), Is.GreaterThan(1000));
            Assert.That(crew.SequenceEqual(modules), Is.False);
            var reachesCrew = false;
            for (var y = .35f; y <= .7f && !reachesCrew; y += .025f)
            for (var x = .3f; x <= .7f && !reachesCrew; x += .025f)
            {
                var sample = viewer.Inspect(new Vector2(x, y));
                reachesCrew = sample.Outcome == HitOutcome.Penetration &&
                              viewer.ShotComponents.Any(component => component.Crew);
            }
            Assert.That(reachesCrew, Is.True, "The shot preview must trace beyond penetrated armor into the crew.");

            viewer.OpenMenu();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == GameModes.Menu);
            yield return null;
            Assert.That(SceneManager.sceneCount, Is.EqualTo(1));
            Assert.That(Object.FindAnyObjectByType<ArmorViewer>(), Is.Null);
            Assert.That(Object.FindAnyObjectByType<CombatVehicle>(), Is.Null);
        }

        [UnityTest]
        public IEnumerator BothBattlefieldsHaveSolidBoundaries()
        {
            foreach (var scene in new[] { DuelMatch.RangeScene, DuelMatch.BattleScene })
            {
                yield return SceneManager.LoadSceneAsync(GameModes.Menu);
                Object.FindAnyObjectByType<GameMenu>().Open(scene);
                yield return new WaitUntil(() => SceneManager.GetActiveScene().name == scene);
                yield return null;
                Assert.That(SceneManager.sceneCount, Is.EqualTo(1));
                var terrain = Object.FindAnyObjectByType<Terrain>();
                var border = terrain.transform.Find(MapBoundary.Name);
                Assert.That(border, Is.Not.Null, scene);
                Assert.That(border.GetComponents<BoxCollider>().Length, Is.EqualTo(4));
                var whole = terrain.transform.position;
                var size = terrain.terrainData.size;
                var height = size.y + 1f;
                CheckEdge(new Vector3(2f, height, size.z * .5f), Vector3.left);
                CheckEdge(new Vector3(size.x - 2f, height, size.z * .5f), Vector3.right);
                CheckEdge(new Vector3(size.x * .5f, height, 2f), Vector3.back);
                CheckEdge(new Vector3(size.x * .5f, height, size.z - 2f), Vector3.forward);

                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                probe.transform.position = whole + new Vector3(2f, height, size.z * .5f);
                var body = probe.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.linearVelocity = Vector3.left * 12f;
                for (var step = 0; step < 16; step++) yield return new WaitForFixedUpdate();
                Assert.That(body.position.x, Is.GreaterThan(whole.x + .70f), scene);
                Object.Destroy(probe);

                void CheckEdge(Vector3 from, Vector3 outward)
                {
                    var ray = new Ray(whole + from, outward);
                    Assert.That(Physics.Raycast(ray, out var hit, 3f, 1 << border.gameObject.layer), Is.True, scene);
                    Assert.That(hit.collider.transform, Is.SameAs(border));
                    Assert.That(Physics.Raycast(ray, 3f, Physics.DefaultRaycastLayers), Is.False, scene);
                }
            }
        }

        private static Vector2 FindCheckPoint(ArmorViewer viewer)
        {
            for (var y = .32f; y <= .65f; y += .015f)
            for (var x = .42f; x <= .58f; x += .015f)
            {
                var position = new Vector2(x, y);
                var hit = viewer.Inspect(position);
                if (hit.Plate?.Label == "Щиток мехвода" && hit.Margin > 10f &&
                    hit.Plate.Effective(hit.Facing) > 45f)
                    return position;
            }
            throw new AssertionException("Driver visor point that distinguishes AP and HE was not found.");
        }
    }
}
