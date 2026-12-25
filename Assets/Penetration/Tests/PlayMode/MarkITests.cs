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
    public sealed class MarkITests
    {
        [TearDown]
        public void RestoreSelection()
        {
            VehicleSelection.PlayerMarkI = VehicleSelection.OpponentMarkI = false;
            VehicleSelection.PlayerPaint = VehicleSelection.OpponentPaint = 0;
        }

        [UnityTest]
        public IEnumerator IndependentGunSectorsReloadDamageAndCrews()
        {
            yield return LoadMarkIRange();
            var range = Object.FindAnyObjectByType<ProvingGroundRange>();
            var actor = range.Player;
            var left = actor.Installations[0];
            var right = actor.Installations[1];
            Assert.That(actor.MassClass, Is.EqualTo(VehicleMassClass.Heavy));
            Assert.That(actor.Profile.Crew, Has.Length.EqualTo(8));
            Assert.That(left.Muzzle.position.x, Is.LessThan(right.Muzzle.position.x));
            Assert.That(actor.Mount, Is.SameAs(left));
            actor.CycleOptics();
            Assert.That(actor.Mount, Is.SameAs(right));
            Assert.That(right.Optics.position.x, Is.GreaterThan(left.Optics.position.x));

            var behind = actor.transform.position - actor.transform.forward * 35f + Vector3.up * 1.45f;
            actor.Control(new WeaponCommand(behind, true), 1f);
            Assert.That(actor.Shots, Is.Zero);
            Assert.That(left.Readiness, Is.EqualTo(GunReadiness.OutsideSector));
            Assert.That(right.Readiness, Is.EqualTo(GunReadiness.OutsideSector));

            var leftAim = AimAt(actor, left, 17f);
            actor.Control(new WeaponCommand(leftAim, true), .02f);
            Assert.That(actor.Shots, Is.Zero);
            Assert.That(left.State.Remaining, Is.EqualTo(22));
            Assert.That(left.State.Reload, Is.Zero);
            AimAndFire(actor, leftAim);
            Assert.That(actor.Shots, Is.EqualTo(1), $"Left {left.Readiness} / right {right.Readiness}");
            Assert.That(Vector3.Distance(actor.LastShotPosition, left.Muzzle.position), Is.LessThan(.001f));
            Assert.That(left.State.Reload, Is.EqualTo(5.6f).Within(.001f));
            Assert.That(left.State.Remaining, Is.EqualTo(21));
            Assert.That(actor.Concealment, Is.EqualTo(.01f));

            var rightAim = AimAt(actor, right, 24f);
            AimAndFire(actor, rightAim);
            Assert.That(actor.Shots, Is.EqualTo(2), $"Left {left.Readiness} / right {right.Readiness}");
            Assert.That(Vector3.Distance(actor.LastShotPosition, right.Muzzle.position), Is.LessThan(.001f));
            Assert.That(right.State.Remaining, Is.EqualTo(21));
            actor.Advance(5.7f);
            Assert.That(actor.Concealment, Is.EqualTo(.18f));
            actor.Damage.DamageModule(left.GunModule, 200);
            actor.Control(new WeaponCommand(leftAim, true), 8f);
            Assert.That(left.Readiness, Is.EqualTo(GunReadiness.Disabled));
            Assert.That(actor.Shots, Is.EqualTo(2));
            AimAndFire(actor, rightAim);
            Assert.That(actor.Shots, Is.EqualTo(3));
            var rightLoader = System.Array.FindIndex(actor.Profile.Crew,
                member => member.InstallationId == right.Id && member.Roles == CrewRole.Loader);
            actor.Damage.DamageCrew(rightLoader, 200);
            Assert.That(actor.CanOperate(right), Is.False);
            actor.Repair();
            Assert.That(actor.CanOperate(left), Is.True);
            actor.Damage.DamageModule(ModuleId.AmmoRack, 200);
            actor.Damage.DamageModule(ModuleId.AmmoRack, 200);
            Assert.That(actor.Damage.Cause, Is.EqualTo(DestructionCause.Ammunition));
            Assert.That(actor.Installations.All(gun => gun.Turret.IsChildOf(actor.transform)), Is.True);
        }

        [UnityTest]
        public IEnumerator FourDuelSelectionsAndArmorViewer()
        {
            foreach (var selection in new[] { (false, false), (false, true), (true, false), (true, true) })
            {
                VehicleSelection.PlayerMarkI = selection.Item1;
                VehicleSelection.OpponentMarkI = selection.Item2;
                VehicleSelection.PlayerPaint = 2;
                yield return SceneManager.LoadSceneAsync(DuelMatch.BattleScene);
                yield return null;
                var duel = Object.FindAnyObjectByType<DuelMatch>();
                var driver = Object.FindAnyObjectByType<ProvingGroundDriver>();
                Assert.That(duel.Player.Installations.Count, Is.EqualTo(selection.Item1 ? 2 : 1));
                Assert.That(duel.Opponent.Installations.Count, Is.EqualTo(selection.Item2 ? 2 : 1));
                Assert.That(driver.Vehicle.gameObject, Is.SameAs(duel.Player.gameObject));
                Assert.That(duel.World.Roster.Participants.Count, Is.EqualTo(2));
                Assert.That(SceneManager.sceneCount, Is.EqualTo(1));
                if (selection.Item1)
                    Assert.That(duel.Player.GetComponent<TrackedVehicleVisuals>().PaintIndex, Is.EqualTo(2));
            }

            yield return SceneManager.LoadSceneAsync(GameModes.Armor);
            yield return null;
            var viewer = Object.FindAnyObjectByType<ArmorViewer>();
            Assert.That(viewer.Target.Profile.Id, Is.EqualTo("mark-i.male.1916"));
            viewer.SelectWeapon(1);
            Assert.That(viewer.Round.Penetration, Is.EqualTo(95));
            viewer.SelectRound(1);
            Assert.That(viewer.Round.Penetration, Is.EqualTo(38));
            viewer.SetTarget(0);
            Assert.That(viewer.Round.Penetration, Is.EqualTo(38));
            Assert.That(viewer.Target.Label, Is.EqualTo("Renault FT"));
        }

        [UnityTest]
        public IEnumerator DuelGunnerRespectsMarkISectors()
        {
            VehicleSelection.OpponentMarkI = true;
            yield return SceneManager.LoadSceneAsync(DuelMatch.BattleScene);
            yield return null;
            var duel = Object.FindAnyObjectByType<DuelMatch>();
            duel.enabled = false;
            var mark = duel.Opponent;
            Freeze(mark, new Vector3(0, 8, 0));
            Freeze(duel.Player, new Vector3(0, 8, -25));
            var privateProfile = ScriptableObject.CreateInstance<BotBehaviorProfile>();
            privateProfile.ReactionDelay = .08f;
            privateProfile.ReadyDelay = .08f;
            privateProfile.ReadyJitter = 0f;
            privateProfile.AimErrorDegrees = 0f;
            var gunner = new DuelGunner(mark, privateProfile, new System.Random(6));
            var contact = new BattleContact();
            contact.Update(true, duel.Player.transform.position, Vector3.forward, 0f, 10f);
            for (var step = 0; step < 100; step++) gunner.Tick(contact, true, .02f);
            Assert.That(mark.Shots, Is.Zero);

            var right = mark.Installations[1];
            var target = AimAt(mark, right, 0f) - Vector3.up * 1.22f;
            Freeze(duel.Player, target);
            contact.Update(true, target, Vector3.forward, 2f, 10f);
            for (var step = 0; step < 140; step++) gunner.Tick(contact, true, .02f);
            Assert.That(mark.Shots, Is.EqualTo(1));
            Assert.That(Vector3.Distance(mark.LastShotPosition, right.Muzzle.position), Is.LessThan(.02f));
            Object.Destroy(privateProfile);
        }

        [UnityTest]
        public IEnumerator TrackHitDealsNoHullDamageAndDecorationsAreTransparent()
        {
            yield return LoadMarkIRange();
            var range = Object.FindAnyObjectByType<ProvingGroundRange>();
            var actor = range.Player;
            var world = range.World;
            var gun = actor.Installations[0];
            var position = actor.transform.position;
            var trackOnly = position + new Vector3(-5, .32f, -3.45f);
            var shell = gun.State.SelectedAmmo;
            world.SetArmorObserver(actor);
            world.Launch(null, shell, trackOnly, Vector3.right);
            world.Step(.10f);
            Assert.That(actor.Damage.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Damaged));
            Assert.That(actor.Damage.Health, Is.EqualTo(650));
            var from = position + new Vector3(.60f, 5, .21f);
            Assert.That(world.Trace(from, Vector3.down, 5f, null, out var contact, out var plate), Is.True);
            Assert.That(contact.Owner, Is.SameAs(actor));
            Assert.That(plate.Label, Does.Contain("Крыш"));
            Assert.That(contact.Point.y - position.y, Is.LessThan(2.25f));

            var throughTrack = position + new Vector3(-5, .75f, -1.83f);
            world.Launch(null, shell, throughTrack, Vector3.right);
            world.Step(.10f);
            Assert.That(actor.Damage.Health, Is.EqualTo(530));
        }

        [UnityTest]
        public IEnumerator VisibilityUsesMarkIConcealmentAndBothBeltsUseTheSolver()
        {
            VehicleSelection.PlayerMarkI = true;
            yield return SceneManager.LoadSceneAsync(DuelMatch.RangeScene);
            yield return null;
            var driver = Object.FindAnyObjectByType<ProvingGroundDriver>();
            driver.enabled = false;
            var actor = driver.Combat;
            var track = driver.Vehicle;
            var visuals = actor.GetComponent<TrackedVehicleVisuals>();
            var pose = new Pose(track.Body.position, track.Body.rotation);
            for (var step = 0; step < 110; step++)
            {
                track.SetCommand(TrackCommand.Mix(1f, 0f));
                yield return new WaitForFixedUpdate();
            }
            Assert.That(track.Body.linearVelocity.magnitude, Is.GreaterThan(1.9f));
            Assert.That(Vector3.Distance(track.Body.position, pose.position), Is.GreaterThan(2f));
            Assert.That(visuals.LeftPhase, Is.GreaterThan(.1f));
            Assert.That(visuals.RightPhase, Is.GreaterThan(.1f));
            actor.Damage.DamageModule(ModuleId.LeftTrack, 250);
            var phase = visuals.LeftPhase;
            var other = visuals.RightPhase;
            for (var step = 0; step < 20; step++) yield return new WaitForFixedUpdate();
            Assert.That(visuals.LeftPhase, Is.EqualTo(phase));
            Assert.That(visuals.RightPhase, Is.Not.EqualTo(other));

            var observer = driver.Range.Targets.First(candidate => candidate.Label.Contains("FT"));
            Freeze(observer, new Vector3(0, 8, 0));
            Freeze(actor, new Vector3(0, 8, 105));
            Assert.That(BattleVision.CanSee(driver.Range.World, observer, actor, 120), Is.False);
            var right = actor.Installations[1];
            actor.Control(new WeaponCommand(AimAt(actor, right, 0), true), 10f);
            Assert.That(actor.Shots, Is.EqualTo(1));
            Assert.That(BattleVision.CanSee(driver.Range.World, observer, actor, 120), Is.True);
        }

        [UnityTest]
        public IEnumerator CompareTurnRatesOnTheRange()
        {
            VehicleSelection.PlayerMarkI = true;
            yield return SceneManager.LoadSceneAsync(DuelMatch.RangeScene);
            yield return null;
            var driver = Object.FindAnyObjectByType<ProvingGroundDriver>();
            driver.enabled = false;
            var heavy = driver.Vehicle;
            var light = driver.Range.Targets[0].GetComponent<TrackedVehicle>();
            var pose = new Pose(heavy.Body.position, heavy.Body.rotation);
            light.Body.isKinematic = false;
            light.enabled = true;
            var terrain = Terrain.activeTerrain;
            var point = pose.position + Vector3.right * 12f;
            point.y = terrain.SampleHeight(point) + terrain.transform.position.y + .05f;
            light.ResetAt(point, pose.rotation);
            for (var step = 0; step < 24; step++) yield return new WaitForFixedUpdate();
            heavy.SetCommand(TrackCommand.Mix(0f, 1f));
            light.SetCommand(TrackCommand.Mix(0f, 1f));
            var heavyRate = 0f;
            var lightRate = 0f;
            for (var step = 0; step < 130; step++)
            {
                yield return new WaitForFixedUpdate();
                if (step < 65) continue;
                heavyRate += Mathf.Abs(heavy.Body.angularVelocity.y) * Mathf.Rad2Deg / 65;
                lightRate += Mathf.Abs(light.Body.angularVelocity.y) * Mathf.Rad2Deg / 65;
            }
            Debug.Log($"Range turn rates: Renault FT {lightRate:F2} deg/s, Mark I {heavyRate:F2} deg/s.");
            Assert.That(lightRate, Is.GreaterThan(10f));
            Assert.That(heavyRate, Is.LessThan(lightRate));
            Assert.That(heavyRate, Is.GreaterThan(lightRate * .55f));
        }

        [UnityTest]
        public IEnumerator ShoesAndGuideWheelsMoveThroughForwardReverseAndPivotTurns()
        {
            VehicleSelection.PlayerMarkI = true;
            yield return SceneManager.LoadSceneAsync(DuelMatch.RangeScene);
            yield return null;
            var driver = Object.FindAnyObjectByType<ProvingGroundDriver>();
            driver.enabled = false;
            var actor = driver.Combat;
            var visuals = actor.GetComponent<TrackedVehicleVisuals>();
            var parts = actor.GetComponentsInChildren<Transform>();
            var left = parts.Where(part => part.name.StartsWith("Track_L_Link_", System.StringComparison.Ordinal))
                .OrderBy(part => part.name, System.StringComparer.Ordinal).ToArray();
            var right = parts.Where(part => part.name.StartsWith("Track_R_Link_", System.StringComparison.Ordinal))
                .OrderBy(part => part.name, System.StringComparer.Ordinal).ToArray();
            Assert.That(left.Length, Is.EqualTo(88));
            Assert.That(right.Length, Is.EqualTo(left.Length));
            var length = left.Select((shoe, index) =>
                Vector3.Distance(shoe.position, left[(index + 1) % left.Length].position)).Sum();
            var pitch = length / left.Length;
            var idler = parts.Single(part => part.name == "TrackWheel_Idler_L");
            var original = idler.localRotation;
            yield return Move(TrackCommand.Mix(1f, 0f), 140, 1f, 1f);
            yield return Move(TrackCommand.Mix(-1f, 0f), 110, -1f, -1f);
            yield return Move(TrackCommand.Mix(0f, 1f), 85, 1f, -1f);
            Assert.That(Quaternion.Angle(original, idler.localRotation), Is.GreaterThan(2f));

            IEnumerator Move(TrackCommand command, int steps, float leftSign, float rightSign)
            {
                driver.Vehicle.SetCommand(command);
                for (var i = 0; i < steps; i++)
                {
                    yield return new WaitForFixedUpdate();
                    if (i % 7 != 0) continue;
                    CheckSpacing(left);
                    CheckSpacing(right);
                }
                var beforeLeft = visuals.LeftPhase;
                var beforeRight = visuals.RightPhase;
                for (var i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
                Assert.That(Delta(beforeLeft, visuals.LeftPhase) * leftSign, Is.GreaterThan(.015f));
                Assert.That(Delta(beforeRight, visuals.RightPhase) * rightSign, Is.GreaterThan(.015f));
            }

            float Delta(float before, float after) => Mathf.Repeat(after - before + length * .5f, length) - length * .5f;

            void CheckSpacing(Transform[] shoes)
            {
                for (var i = 0; i < shoes.Length; i++)
                {
                    var gap = Vector3.Distance(shoes[i].position, shoes[(i + 1) % shoes.Length].position);
                    Assert.That(gap, Is.InRange(pitch * .73f, pitch * 1.21f), shoes[i].name);
                }
            }
        }

        private static IEnumerator LoadMarkIRange()
        {
            VehicleSelection.PlayerMarkI = true;
            yield return SceneManager.LoadSceneAsync(DuelMatch.RangeScene);
            yield return null;
            var driver = Object.FindAnyObjectByType<ProvingGroundDriver>();
            driver.enabled = false;
            Freeze(driver.Combat, new Vector3(0, 8, 0));
        }

        private static void Freeze(CombatVehicle actor, Vector3 position)
        {
            var track = actor.GetComponent<TrackedVehicle>();
            track.ResetAt(position, Quaternion.identity);
            track.enabled = false;
            track.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            track.Body.isKinematic = true;
            actor.transform.SetPositionAndRotation(position, Quaternion.identity);
            Physics.SyncTransforms();
        }

        private static Vector3 AimAt(CombatVehicle actor, GunMount gun, float angle) =>
            gun.Turret.position + Quaternion.AngleAxis(angle, actor.transform.up) * gun.NeutralDirection * 38f;

        private static void AimAndFire(CombatVehicle actor, Vector3 point)
        {
            for (var step = 0; step < 100; step++) actor.Control(new WeaponCommand(point), .05f);
            actor.Control(new WeaponCommand(point, true), .02f);
        }
    }
}
