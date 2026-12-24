using System.Collections;
using NUnit.Framework;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Penetration.Tests
{
    public sealed class R3CombatTests
    {
        private ProvingGroundDriver driver;
        private ProvingGroundRange range;
        private CombatVehicle player, target;
        private CombatWorld world;

        [UnitySetUp]
        public IEnumerator LoadRange()
        {
            yield return SceneManager.LoadSceneAsync("ProvingGround", LoadSceneMode.Single);
            driver = Object.FindAnyObjectByType<ProvingGroundDriver>();
            range = driver.Range;
            player = range.Player;
            target = range.Targets[0];
            world = range.World;
            driver.enabled = false;
            yield return null;
            driver.ResetToStart();
        }

        [Test]
        public void MountLimitsAndMovesItsHitZoneWithTheGun()
        {
            var mount = player.Mount;
            var muzzle = mount.Muzzle.position;
            var zone = mount.ElevatingPart.GetComponentInChildren<CombatHitZone>();
            var center = mount.ElevatingPart.InverseTransformPoint(zone.transform.position);
            var point = muzzle + player.transform.TransformDirection(new Vector3(1f, 2f, .15f)) * 90f;
            player.Control(new WeaponCommand(point), .25f);
            Assert.That(mount.Yaw, Is.EqualTo(player.Profile.MainWeapon.YawSpeed * .25f).Within(.05f));
            Assert.That(mount.AtLimit, Is.True);
            Assert.That(mount.Elevation, Is.EqualTo(6f).Within(.05f));
            Assert.That(Vector3.Distance(mount.Muzzle.position, muzzle), Is.GreaterThan(.09f));
            Assert.That(Vector3.Distance(mount.ElevatingPart.TransformPoint(center), zone.transform.position),
                Is.LessThan(.005f));
            Assert.That(Vector3.Angle(mount.Direction, point - mount.Muzzle.position), Is.GreaterThan(35f));
        }

        [Test]
        public void ShotUsesMuzzleAndCanDestroyTargetFromSeveralHits()
        {
            var aim = target.transform.TransformPoint(new Vector3(-.20f, .79f, 1.31f));
            SettleAim(aim);
            var muzzle = player.Mount.Muzzle.position;
            var spread = player.Weapon.Spread;
            player.Control(new WeaponCommand(aim, true), .02f);
            Assert.That(Vector3.Distance(player.LastShotPosition, muzzle), Is.LessThan(.012f));
            Assert.That(Vector3.Angle(player.LastShotDirection, player.Mount.Direction), Is.LessThan(spread + .03f));
            Assert.That(world.ActiveShells, Is.EqualTo(1));
            Assert.That(player.Weapon.Remaining, Is.EqualTo(23));
            world.ResetShots();

            // Изолируем правила урона от случайности разброса, сохраняя реальный полёт и зоны.
            for (var shot = 0; shot < 4; shot++)
            {
                world.Launch(player, player.Weapon.SelectedAmmo, muzzle, player.Mount.Direction);
                for (var step = 0; step < 120 && world.ActiveShells > 0; step++) world.Step(.02f);
                Assert.That(world.ActiveShells, Is.Zero);
                Assert.That(target.Damage.Health, Is.EqualTo(280 - (shot + 1) * 70));
                Assert.That(world.ImpactCount(target), Is.EqualTo(shot + 1));
            }
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Destroyed));
            Assert.That(target.IsDestroyed, Is.True);
            Assert.That(target.CanFire, Is.False);
            Assert.That(target.GetComponent<Rigidbody>(), Is.Not.Null);
            driver.ResetToStart();
            Assert.That(world.ActiveShells, Is.Zero);
            Assert.That(target.Damage.Health, Is.EqualTo(280));
            Assert.That(world.ImpactCount(target), Is.Zero);
            Assert.That(player.Weapon.Remaining, Is.EqualTo(24));
            driver.ResetToStart();
            Assert.That(target.Damage.Health, Is.EqualTo(280));
        }

        [TestCase(.02f)]
        [TestCase(.32f)]
        public void FastShotNeverSkipsThinCoverAtDifferentSteps(float seconds)
        {
            var aim = target.transform.TransformPoint(new Vector3(0, .90f, 1.30f));
            var sheet = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                sheet.transform.position = new Vector3(-2f, 1.2f, -13f);
                sheet.transform.localScale = new Vector3(4, 3, .025f);
                Physics.SyncTransforms();
                SettleAim(aim);
                player.Control(new WeaponCommand(aim, true), .02f);
                for (var iteration = 0; iteration < 20 && world.ActiveShells > 0; iteration++)
                    world.Step(seconds);
                Assert.That(world.ActiveShells, Is.Zero);
                Assert.That(target.Damage.Health, Is.EqualTo(280));
                Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Terrain));
                Assert.That(world.ResolvedShots, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(sheet);
            }
        }

        [Test]
        public void OwnObstructionAndDisabledGunBlockShotsWithoutSpendingRounds()
        {
            var aim = target.transform.position + Vector3.up * .9f;
            SettleAim(aim);
            var shield = new GameObject("Temporary own collider");
            shield.transform.SetParent(player.transform, true);
            shield.transform.position = player.Mount.Muzzle.position + player.Mount.Direction * .16f;
            shield.AddComponent<BoxCollider>().size = new Vector3(.45f, .55f, .04f);
            Physics.SyncTransforms();
            player.Control(new WeaponCommand(aim, true), .02f);
            Assert.That(player.Shots, Is.Zero);
            Assert.That(player.Weapon.Remaining, Is.EqualTo(24));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.OwnObstruction));
            Object.DestroyImmediate(shield);
            var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                cover.transform.position = player.Mount.Muzzle.position;
                cover.transform.localScale = Vector3.one * .2f;
                Physics.SyncTransforms();
                player.Control(new WeaponCommand(aim, true), .02f);
                Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.MuzzleInCover));
                Assert.That(player.Weapon.Remaining, Is.EqualTo(24));
                var basePoint = player.Mount.ElevatingPart.position;
                var tip = player.Mount.Muzzle.position;
                cover.transform.position = Vector3.Lerp(basePoint, tip, .56f);
                cover.transform.rotation = Quaternion.LookRotation(tip - basePoint);
                cover.transform.localScale = new Vector3(.45f, .45f, .018f);
                Physics.SyncTransforms();
                player.Control(new WeaponCommand(aim, true), .02f);
                Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.MuzzleInCover));
                Assert.That(world.ActiveShells, Is.Zero);
                Assert.That(player.Weapon.Remaining, Is.EqualTo(24));
            }
            finally
            {
                Object.DestroyImmediate(cover);
            }

            player.Damage.DamageModule(ModuleId.Gun);
            player.Damage.DamageModule(ModuleId.Gun);
            player.Control(new WeaponCommand(aim, true), .02f);
            Assert.That(player.Shots, Is.Zero);
            Assert.That(player.Weapon.Remaining, Is.EqualTo(24));
        }

        [Test]
        public void TrainingDamageChangesDriveAndRepairsInTwoStages()
        {
            Assert.That(range.ServiceExercise(), Is.True);
            Assert.That(player.Damage.Health, Is.EqualTo(226));
            Assert.That(player.Damage.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Disabled));
            driver.Vehicle.SetCommand(new TrackCommand(1f, 1f));
            driver.Vehicle.Step(.02f);
            Assert.That(driver.Vehicle.LeftTrack.Command, Is.Zero);
            Assert.That(driver.Vehicle.RightTrack.Command, Is.EqualTo(1f));
            Assert.That(player.Repair(), Is.True);
            Assert.That(player.Damage.Condition(ModuleId.Gun), Is.EqualTo(ModuleCondition.Sound));
            Assert.That(player.Damage.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Disabled));
            player.Advance(player.Profile.AutomaticRepair);
            Assert.That(player.Damage.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Damaged));
            Assert.That(player.Repair(), Is.False);
            player.Advance(player.Profile.RepairCooldown);
            Assert.That(player.Repair(), Is.True);
            Assert.That(player.DriveFactor(ModuleId.LeftTrack), Is.EqualTo(1f));
            driver.ResetToStart();
            Assert.That(range.ExerciseUsed, Is.False);
            Assert.That(player.Damage.Health, Is.EqualTo(280));
        }

        [UnityTest]
        public IEnumerator ZoomUsesAllOpticsOnInclineAndReturnsWithoutChangingView()
        {
            var camera = driver.Orbit;
            var before = camera.ViewDirection;
            yield return null;
            Assert.That(camera.Lens.WorldToViewportPoint(player.Mount.Turret.position).y, Is.LessThan(.41f));
            var body = driver.Vehicle.Body;
            body.isKinematic = true;
            body.rotation = Quaternion.Euler(11f, 18f, 9f);
            Physics.SyncTransforms();
            for (var index = 0; index < 6; index++) camera.Look(Vector2.zero, 1f);
            var restoreRenderer = player.Mount.Turret.GetComponentInChildren<MeshRenderer>();
            var shadow = restoreRenderer.shadowCastingMode;
            foreach (var field in new[] { 30f, 18f, 10f })
            {
                yield return new WaitForSecondsRealtime(.52f);
                Assert.That(camera.OpticsSettled, Is.True);
                Assert.That(camera.Lens.fieldOfView, Is.EqualTo(field).Within(.15f));
                Assert.That(camera.ViewDirection, Is.EqualTo(before));
                Assert.That(camera.Lens.transform.position.y - body.position.y, Is.GreaterThan(2.15f));
                Assert.That(restoreRenderer.shadowCastingMode,
                    Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly));
                camera.Look(Vector2.zero, 1f);
            }

            for (var index = 0; index < 4; index++) camera.Look(Vector2.zero, -1f);
            yield return new WaitForSecondsRealtime(.52f);
            Assert.That(camera.IsScoped, Is.False);
            Assert.That(camera.ViewDirection, Is.EqualTo(before));
            Assert.That(restoreRenderer.shadowCastingMode, Is.EqualTo(shadow));

            for (var step = 0; step < 6; step++) camera.Look(Vector2.zero, 1f);
            yield return new WaitForSecondsRealtime(.52f);
            Assert.That(camera.OpticsSettled, Is.True);
            driver.GetComponent<CombatHud>().enabled = false;
            Object.Destroy(player.gameObject);
            yield return null;
            camera.enabled = false;
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ImpactMarksFollowRenderingPartsAndSurviveRepair()
        {
            var ammo = target.Weapon.SelectedAmmo;
            ammo.Damage = 12;
            var hullStart = new Vector3(-.18f, .79f, 2.7f);
            var turretStart = new Vector3(2.7f, 1.72f, .29f);
            FireLocal(player, hullStart, Vector3.back, ammo);
            Assert.That(target.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            FireLocal(player, turretStart, Vector3.left, ammo);
            Assert.That(target.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Assert.That(world.ImpactCount(player), Is.EqualTo(2));

            var turret = player.Mount.Turret;
            var mark = System.Array.Find(turret.GetComponentsInChildren<MeshFilter>(), mesh => mesh.name == "Impact decal");
            Assert.That(mark, Is.Not.Null);
            Assert.That(mark.transform.parent.TryGetComponent<MeshRenderer>(out _), Is.True);
            var local = mark.transform.localPosition;
            var start = mark.transform.parent.position;
            player.Control(new WeaponCommand(player.transform.position + Vector3.right * 25f + Vector3.up * 1.4f), .7f);
            var turned = mark.transform.parent.rotation;
            var vehiclePosition = player.transform.position;
            player.transform.position = vehiclePosition + Vector3.forward * 3f;
            Physics.SyncTransforms();
            Assert.That(Vector3.Distance(mark.transform.parent.position, start), Is.GreaterThan(2.5f));
            Assert.That(Quaternion.Angle(turned, mark.transform.parent.rotation), Is.LessThan(.02f));
            Assert.That(mark.transform.localPosition, Is.EqualTo(local));
            Assert.That(player.Repair(), Is.True);
            Assert.That(world.ImpactCount(player), Is.EqualTo(2));
            driver.ResetToStart();
            Assert.That(world.ImpactCount(player), Is.Zero);
            Assert.That(mark.GetComponent<MeshRenderer>().enabled, Is.False);
        }

        [Test]
        public void MarkBudgetIncludesNonPenetrationsAndRicochets()
        {
            var ammo = player.Weapon.SelectedAmmo;
            ammo.Penetration = 7;
            for (var index = 0; index < ImpactDecals.VehicleLimit + 4; index++)
                FireLocal(target, new Vector3(.05f, 1.03f, 2.7f), Vector3.back, ammo);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Blocked));
            Assert.That(world.ImpactCount(target), Is.EqualTo(ImpactDecals.VehicleLimit));
            Assert.That(target.Damage.Health, Is.EqualTo(280));

            var grazing = new Vector3(.985f, 0f, -.174f).normalized;
            FireLocal(target, new Vector3(-.84f, 1.10f, 1.80f), grazing, player.Weapon.SelectedAmmo);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Ricochet));
            Assert.That(world.ImpactCount(target), Is.EqualTo(ImpactDecals.VehicleLimit));
            Assert.That(target.Damage.Health, Is.EqualTo(280));
        }

        [TestCase(4f)]
        [TestCase(75f)]
        public void BallisticMarkerMatchesMuzzleParallaxAndTrajectory(float distance)
        {
            driver.Vehicle.Body.interpolation = RigidbodyInterpolation.None;
            player.transform.SetPositionAndRotation(new Vector3(110f, 50f, 100f), Quaternion.identity);
            Physics.SyncTransforms();
            var aim = player.Mount.Muzzle.position + new Vector3(.38f, -.23f, distance);
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                plate.transform.position = aim + Vector3.forward * .01f;
                plate.transform.localScale = new Vector3(1.1f, 1.1f, .02f);
                Physics.SyncTransforms();
                SettleAim(aim);
                var muzzle = player.Mount.Muzzle.position;
                var rounds = player.Weapon.SelectedAmmo;
                Assert.That(world.Predict(player, muzzle, player.Mount.Direction, (distance + .4f) / rounds.Speed,
                    out var marker, out _, out _), Is.True);
                Assert.That(Vector3.Distance(aim, marker), Is.LessThan(.055f));
                world.Launch(player, rounds, muzzle, player.Mount.Direction);
                for (var step = 0; step < 45 && world.ActiveShells > 0; step++) world.Step(.02f);
                Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Terrain));
            }
            finally
            {
                Object.DestroyImmediate(plate);
            }
        }

        [Test]
        public void InformationBoardsStayOutsideTheFiringFan()
        {
            var origin = range.Pad;
            foreach (var sign in Object.FindObjectsByType<TextMesh>())
            {
                var bounds = sign.GetComponent<MeshRenderer>().bounds;
                foreach (var opponent in range.Targets)
                {
                    var center = opponent.transform.position;
                    var progress = (bounds.center.z - origin.z) / (center.z - origin.z);
                    if (progress <= 0f || progress >= 1f) continue;
                    var corridor = Mathf.Lerp(origin.x, center.x, progress);
                    var margin = 1.9f;
                    Assert.That(bounds.min.x > corridor + margin || bounds.max.x < corridor - margin,
                        $"{sign.text} crosses the firing lane for {opponent.Label}.");
                }
            }
        }

        [Test]
        public void SettledSa18HitsAndMissesABroadsideTargetAtRange()
        {
            var distant = range.Targets[1];
            var aim = distant.transform.position + Vector3.up * .98f;
            SettleAim(aim);
            var muzzle = player.Mount.Muzzle.position;
            var direction = player.Mount.Direction;
            var weapon = player.Profile.MainWeapon;
            var fullSpread = new WeaponState(weapon, 13);
            var hits = 0;
            const int sample = 96;
            for (var shot = 0; shot < sample; shot++)
            {
                fullSpread.Reset();
                Assert.That(fullSpread.TryFire(direction, true, false, out var scattered), Is.True);
                world.Launch(player, fullSpread.SelectedAmmo, muzzle, scattered);
                for (var step = 0; step < 120 && world.ActiveShells > 0; step++) world.Step(.02f);
                if (player.LastImpact.Victim == distant) hits++;
                distant.ResetCombat();
                world.ResetShots();
            }
            TestContext.WriteLine(System.FormattableString.Invariant(
                $"SA18: {hits}/{sample} hits at {Vector3.Distance(muzzle, aim):F1} m; settled angle {weapon.MinimumSpread:F2} degrees"));
            Assert.That(hits, Is.InRange(35, 95));
        }

        [Test]
        public void SA18ArmorDistinguishesFrontalPlatesFlanksAndIncidence()
        {
            var zones = target.GetComponentsInChildren<CombatHitZone>();
            var upper = System.Array.Find(zones, value => value.Label == "Верхний лоб");
            var lower = System.Array.Find(zones, value => value.Label == "Нижний лоб");
            var turret = System.Array.Find(zones, value => value.Label == "Башня");
            var rear = System.Array.Find(zones, value => value.Label == "Моторный отсек");
            var ammo = player.Weapon.SelectedAmmo;
            var front = target.transform.forward;
            var side = target.transform.right;

            Assert.That(upper.ProtectionAt(front), Is.EqualTo(75f));
            Assert.That(lower.ProtectionAt(front), Is.EqualTo(49f));
            Assert.That(ImpactAt(1001, lower, front, -front), Is.EqualTo(HitOutcome.Penetration));
            Assert.That(ImpactAt(1002, upper, front, -front), Is.EqualTo(HitOutcome.Blocked));
            Assert.That(ImpactAt(1003, turret, turret.transform.forward, -turret.transform.forward), Is.EqualTo(HitOutcome.Blocked));
            Assert.That(ImpactAt(1004, lower, front, -.58f * front + .8146f * side), Is.EqualTo(HitOutcome.Blocked));
            Assert.That(ImpactAt(1005, lower, front, -.12f * front + .9928f * side), Is.EqualTo(HitOutcome.Ricochet));
            Assert.That(ImpactAt(1006, turret, turret.transform.right, -turret.transform.right), Is.EqualTo(HitOutcome.Penetration));
            Assert.That(ImpactAt(1007, rear, -front, front), Is.EqualTo(HitOutcome.Penetration));
            Assert.That(target.Damage.Health, Is.EqualTo(70));

            HitOutcome ImpactAt(int id, CombatHitZone zone, Vector3 normal, Vector3 direction) =>
                target.Receive(new Shot(id, ammo, zone.transform.position, direction.normalized), zone, normal).Outcome;
        }

        private void FireLocal(CombatVehicle receiver, Vector3 origin, Vector3 direction, Ammunition ammo)
        {
            var shooter = receiver == player ? target : player;
            world.Launch(shooter, ammo, receiver.transform.TransformPoint(origin), receiver.transform.TransformDirection(direction));
            world.Step(.022f);
        }

        private void SettleAim(Vector3 desired)
        {
            for (var index = 0; index < 80; index++)
                player.Control(new WeaponCommand(desired), .02f);
            Physics.SyncTransforms();
        }
    }
}
