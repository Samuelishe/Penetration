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
            var visor = System.Array.Find(target.GetComponentsInChildren<MeshFilter>(),
                mesh => mesh.name == "Driver_Visor_Hinge");
            var aim = visor.transform.TransformPoint(visor.sharedMesh.bounds.center);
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
            var damage = player.Weapon.SelectedAmmo.Damage;
            var shotsToDestroy = Mathf.CeilToInt((float)target.Damage.Maximum / damage);
            for (var shot = 0; shot < shotsToDestroy; shot++)
            {
                world.Launch(player, player.Weapon.SelectedAmmo, muzzle, player.Mount.Direction);
                for (var step = 0; step < 120 && world.ActiveShells > 0; step++) world.Step(.02f);
                Assert.That(world.ActiveShells, Is.Zero);
                Assert.That(target.Damage.Health, Is.EqualTo(Mathf.Max(0, target.Damage.Maximum - (shot + 1) * damage)));
                Assert.That(world.ImpactCount(target), Is.EqualTo(shot + 1));
            }

            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Destroyed));
            Assert.That(target.IsDestroyed, Is.True);
            Assert.That(target.CanFire, Is.False);
            Assert.That(target.GetComponent<Rigidbody>(), Is.Not.Null);
            driver.ResetToStart();
            Assert.That(world.ActiveShells, Is.Zero);
            Assert.That(target.Damage.Health, Is.EqualTo(target.Damage.Maximum));
            Assert.That(world.ImpactCount(target), Is.Zero);
            Assert.That(player.Weapon.Remaining, Is.EqualTo(24));
            driver.ResetToStart();
            Assert.That(target.Damage.Health, Is.EqualTo(target.Damage.Maximum));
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
                Assert.That(target.Damage.Health, Is.EqualTo(target.Damage.Maximum));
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

            player.Damage.DamageModule(ModuleId.Gun, 100f);
            player.Control(new WeaponCommand(aim, true), .02f);
            Assert.That(player.Shots, Is.Zero);
            Assert.That(player.Weapon.Remaining, Is.EqualTo(24));
        }

        [Test]
        public void TrainingDamageChangesDriveAndKitRepairsCriticalTrack()
        {
            Assert.That(range.ServiceExercise(), Is.True);
            Assert.That(player.Damage.Health, Is.EqualTo(player.Damage.Maximum - 54));
            Assert.That(player.Damage.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Critical));
            driver.Vehicle.SetCommand(new TrackCommand(1f, 1f));
            driver.Vehicle.Step(.02f);
            Assert.That(driver.Vehicle.LeftTrack.Command, Is.Zero);
            Assert.That(driver.Vehicle.RightTrack.Command, Is.EqualTo(1f));
            Assert.That(player.Repair(), Is.True);
            Assert.That(player.Damage.Condition(ModuleId.Gun), Is.EqualTo(ModuleCondition.Sound));
            Assert.That(player.Damage.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Sound));
            Assert.That(player.Repair(), Is.False);
            Assert.That(player.DriveFactor(ModuleId.LeftTrack), Is.EqualTo(1f));
            driver.ResetToStart();
            Assert.That(range.ExerciseUsed, Is.False);
            Assert.That(player.Damage.Health, Is.EqualTo(player.Damage.Maximum));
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
            var hullStart = new Vector3(0f, .88f, -2.7f);
            var turretStart = new Vector3(2.7f, 1.72f, .29f);
            FireLocal(player, hullStart, Vector3.forward, ammo);
            Assert.That(target.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Assert.That(player.Damage.Condition(ModuleId.Engine), Is.EqualTo(ModuleCondition.Damaged));
            FireLocal(player, turretStart, Vector3.left, ammo);
            Assert.That(target.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Assert.That(world.ImpactCount(player), Is.EqualTo(2));

            var turret = player.Mount.Turret;
            var mark = System.Array.Find(turret.GetComponentsInChildren<MeshFilter>(),
                mesh => mesh.name == "Impact decal");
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
            Assert.That(player.Damage.Condition(ModuleId.Engine), Is.EqualTo(ModuleCondition.Sound));
            Assert.That(world.ImpactCount(player), Is.EqualTo(2));
            driver.ResetToStart();
            Assert.That(world.ImpactCount(player), Is.Zero);
            Assert.That(mark.GetComponent<MeshRenderer>().enabled, Is.False);
        }

        [Test]
        public void DetachedTurretFallsWithItsCastingAndResetRestoresBothShapes()
        {
            var turret = target.Mount.Turret;
            var wreck = target.transform.Find("R2 physical outline");
            var casting = wreck.Find("Girod casting").GetComponent<MeshCollider>();
            var cupola = wreck.Find("Cupola").GetComponent<SphereCollider>();
            var attached = turret.parent;
            var castingPosition = casting.transform.localPosition;
            var simulation = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                target.Damage.DamageModule(ModuleId.AmmoRack, 200f);
                target.Damage.DamageModule(ModuleId.AmmoRack, 200f);
                Assert.That(target.Damage.Cause, Is.EqualTo(DestructionCause.Ammunition));
                var debris = turret.parent.GetComponent<Rigidbody>();
                Assert.That(debris.useGravity, Is.True);
                Assert.That(casting.attachedRigidbody, Is.SameAs(debris));
                Assert.That(cupola.attachedRigidbody, Is.SameAs(debris));
                Assert.That(wreck.Find("Girod casting"), Is.Null);
                var start = debris.position;
                var highest = start.y;
                for (var tick = 0; tick < 225; tick++)
                {
                    Physics.Simulate(.02f);
                    highest = Mathf.Max(highest, debris.position.y);
                }

                TestContext.WriteLine($"Turret launch {start.y:F2}, apex {highest:F2}, rest {debris.position.y:F2} m.");
                Assert.That(highest - start.y, Is.GreaterThan(.35f));
                Assert.That(highest - debris.position.y, Is.GreaterThan(.7f));
                Assert.That(debris.linearVelocity.magnitude, Is.LessThan(.18f));
                var nearTurret = casting.bounds.center + Vector3.up * .7f;
                var support = Physics.RaycastAll(nearTurret, Vector3.down, 3f, Physics.AllLayers,
                        QueryTriggerInteraction.Ignore);
                Assert.That(System.Array.Exists(support, hit => hit.rigidbody != debris &&
                    hit.point.y <= casting.bounds.center.y &&
                    hit.point.y >= casting.bounds.min.y - .16f), Is.True);
                target.ResetCombat();
                Assert.That(turret.parent, Is.SameAs(attached));
                Assert.That(casting.transform.parent, Is.SameAs(wreck));
                Assert.That(cupola.transform.parent, Is.SameAs(wreck));
                Assert.That(casting.transform.localPosition, Is.EqualTo(castingPosition));
                Assert.That(debris.gameObject.activeSelf, Is.False);
            }
            finally { Physics.simulationMode = simulation; }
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
            Assert.That(target.Damage.Health, Is.EqualTo(target.Damage.Maximum));

            var grazing = new Vector3(.9928f, 0f, -.12f).normalized;
            FireLocal(target, new Vector3(0f, .70f, 1.67f) - grazing * .06f, grazing, player.Weapon.SelectedAmmo);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Ricochet));
            Assert.That(world.ImpactCount(target), Is.EqualTo(ImpactDecals.VehicleLimit));
            Assert.That(target.Damage.Health, Is.EqualTo(target.Damage.Maximum));
        }

        [Test]
        public void AimDistanceIgnoresBriefSilhouetteAndProtrusionChanges()
        {
            driver.Vehicle.Body.interpolation = RigidbodyInterpolation.None;
            player.transform.SetPositionAndRotation(new Vector3(110f, 50f, 100f), Quaternion.identity);
            var origin = new Vector3(110f, 51.74f, 100f);
            var onTarget = new Ray(origin, Vector3.forward);
            var offTarget = new Ray(origin, new Vector3(.12f, 0f, 1f).normalized);
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var protrusion = GameObject.CreatePrimitive(PrimitiveType.Cube);

            try
            {
                plate.transform.position = origin + Vector3.forward * 24f;
                plate.transform.localScale = new Vector3(2f, 2f, .1f);
                protrusion.transform.position = origin + Vector3.forward * 7f;
                protrusion.transform.localScale = new Vector3(.5f, .9f, .12f);
                protrusion.SetActive(false);
                Physics.SyncTransforms();

                for (var index = 0; index < 18; index++) driver.UpdateWeaponAim(onTarget, .02f);
                var settledTravel = driver.MarkerTravel;
                var settledMarker = driver.ActualMarker;
                var settledElevation = player.Mount.Elevation;
                Assert.That(settledTravel, Is.InRange(20f, 24f));
                Assert.That(driver.CoverBetweenGunAndTarget, Is.False);

                protrusion.SetActive(true);
                Physics.SyncTransforms();
                for (var index = 0; index < 2; index++) driver.UpdateWeaponAim(onTarget, .02f);
                Assert.That(driver.CoverBetweenGunAndTarget, Is.True);
                Assert.That(driver.MarkerTravel, Is.EqualTo(settledTravel).Within(.02f));
                Assert.That(Vector3.Distance(driver.ActualMarker, settledMarker), Is.LessThan(.02f));
                Assert.That(player.Mount.Elevation, Is.EqualTo(settledElevation).Within(.04f));

                protrusion.SetActive(false);
                Physics.SyncTransforms();
                for (var index = 0; index < 4; index++)
                {
                    driver.UpdateWeaponAim(offTarget, .02f);
                    driver.UpdateWeaponAim(onTarget, .02f);
                }

                Assert.That(driver.MarkerTravel, Is.EqualTo(settledTravel).Within(.08f));

                for (var index = 0; index < 25; index++)
                {
                    var previousTravel = driver.MarkerTravel;
                    driver.UpdateWeaponAim(offTarget, .02f);
                    Assert.That(driver.MarkerTravel, Is.LessThan(previousTravel * 1.17f));
                }

                Assert.That(driver.MarkerTravel, Is.GreaterThan(150f));

                driver.UpdateWeaponAim(onTarget, .02f);
                Assert.That(driver.MarkerTravel, Is.GreaterThan(140f));
                for (var index = 0; index < 25; index++) driver.UpdateWeaponAim(onTarget, .02f);
                Assert.That(driver.MarkerTravel, Is.EqualTo(settledTravel).Within(.1f));
            }
            finally
            {
                Object.DestroyImmediate(plate);
                Object.DestroyImmediate(protrusion);
            }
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
            // Изолированная линия огня над рельефом полигона.
            distant.transform.SetPositionAndRotation(new Vector3(0f, 50f, 90f), Quaternion.Euler(0f, 90f, 0f));
            Physics.SyncTransforms();
            var aim = distant.transform.position + Vector3.up * .98f;
            var muzzle = aim + new Vector3(0f, .45f, -100f);
            var weapon = player.Profile.MainWeapon;
            var fullSpread = new WeaponState(weapon, 13);
            var direction = (ProjectileTrajectory.Elevate(muzzle, aim, fullSpread.SelectedAmmo) - muzzle).normalized;
            var hits = 0;
            const int sample = 256;
            for (var shot = 0; shot < sample; shot++)
            {
                fullSpread.Reset();
                var spread = new ShotSpread(muzzle, direction, aim, Vector3.forward, fullSpread.SelectedAmmo,
                    fullSpread.Spread);
                Assert.That(fullSpread.TryFire(spread, true, false, out var scattered), Is.True);
                world.Launch(player, fullSpread.SelectedAmmo, muzzle, scattered);
                for (var step = 0; step < 120 && world.ActiveShells > 0; step++) world.Step(.02f);
                if (player.LastImpact.Victim == distant) hits++;
                distant.ResetCombat();
                world.ResetShots();
            }

            TestContext.WriteLine(System.FormattableString.Invariant(
                $"SA18: {hits}/{sample} hits at {Vector3.Distance(muzzle, aim):F1} m; settled angle {weapon.MinimumSpread:F2} degrees"));
            Assert.That(hits, Is.InRange(128, 235));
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
            Assert.That(ImpactAt(1003, turret, turret.transform.forward, -turret.transform.forward),
                Is.EqualTo(HitOutcome.Blocked));
            Assert.That(ImpactAt(1004, lower, front, -.58f * front + .8146f * side), Is.EqualTo(HitOutcome.Blocked));
            Assert.That(ImpactAt(1005, lower, front, -.12f * front + .9928f * side), Is.EqualTo(HitOutcome.Ricochet));
            Assert.That(ImpactAt(1006, turret, turret.transform.right, -turret.transform.right),
                Is.EqualTo(HitOutcome.Penetration));
            Assert.That(ImpactAt(1007, rear, -front, front), Is.EqualTo(HitOutcome.Penetration));
            Assert.That(target.Damage.Health, Is.EqualTo(target.Damage.Maximum - 210));

            HitOutcome ImpactAt(int id, CombatHitZone zone, Vector3 normal, Vector3 direction) =>
                target.Receive(new Shot(id, ammo, zone.transform.position, direction.normalized), zone, normal).Outcome;
        }

        [TestCase(.004f)]
        [TestCase(.02f)]
        public void RenaultWeakSpotsPenetrateWithoutWeakeningAdjacentArmor(float physicsStep)
        {
            var meshes = target.GetComponentsInChildren<MeshFilter>();
            var visor = System.Array.Find(meshes, mesh => mesh.name == "Driver_Visor_Hinge");
            var hatch = System.Array.Find(meshes, mesh => mesh.name == "Cupola_Lid");
            var front = target.transform.forward;
            var materials = visor.GetComponent<MeshRenderer>().sharedMaterials;
            var recess = System.Array.FindIndex(materials, material => material.name == "Recesses");
            var vertices = visor.sharedMesh.vertices;
            var indices = visor.sharedMesh.GetTriangles(recess);
            var slit = new Bounds(vertices[indices[0]], Vector3.zero);
            foreach (var index in indices) slit.Encapsulate(vertices[index]);
            var center = visor.transform.TransformPoint(slit.center);

            Shoot(center + target.transform.right * .15f, front);
            Assert.That(player.LastZone, Is.EqualTo("Щиток мехвода"));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));

            Shoot(center, front);
            Assert.That(player.LastZone, Is.EqualTo("Щиток мехвода"));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));

            var initialPosition = hatch.transform.TransformPoint(hatch.sharedMesh.bounds.center);
            target.Control(new WeaponCommand(target.transform.position + target.transform.right * 20f), .8f);
            Physics.SyncTransforms();
            var hatchCenter = hatch.transform.TransformPoint(hatch.sharedMesh.bounds.center);
            Assert.That(Vector3.Distance(hatchCenter, initialPosition), Is.GreaterThan(.02f));
            Shoot(hatchCenter + .055f * target.transform.right + .02f * front, target.transform.up);
            Assert.That(player.LastZone, Is.EqualTo("Верхний люк"));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Assert.That(target.Damage.Health, Is.EqualTo(target.Damage.Maximum - 210));

            void Shoot(Vector3 point, Vector3 outward)
            {
                var ammo = player.Weapon.SelectedAmmo;
                ammo.Drop = 0f;
                world.Launch(player, ammo, point + outward * 2f, -outward);
                for (var index = 0; index < 32 && world.ActiveShells > 0; index++) world.Step(physicsStep);
                Assert.That(world.ActiveShells, Is.Zero);
            }
        }

        [TestCase(0, 8f)]
        [TestCase(1, 75f)]
        public void OpticsShotUsesTheDisplayedBallisticDiskBeforeBloom(int slot, float distance)
        {
            var ammo = player.Profile.MainWeapon.Slot(slot);
            player.Weapon.Select(slot);
            player.Advance(6f);
            var aim = player.Mount.Muzzle.position + new Vector3(.37f, -.28f, distance);
            SettleAim(aim);
            var viewNormal = new Vector3(-.08f, -.12f, 1).normalized;
            var spread = player.Control(new WeaponCommand(aim, true), .02f, viewNormal);
            Assert.That(player.Shots, Is.EqualTo(1));
            Assert.That(spread.Normal, Is.EqualTo(viewNormal));
            Assert.That(spread.Radius / spread.Travel, Is.EqualTo(Mathf.Tan(
                player.Profile.MainWeapon.MinimumSpread * Mathf.Deg2Rad)).Within(.001f));
            Assert.That(player.Weapon.Spread, Is.GreaterThan(player.Profile.MainWeapon.MinimumSpread));
            var velocity = player.LastShotDirection * ammo.Speed;
            Assert.That(ProjectileTrajectory.TryGetPlaneTime(player.LastShotPosition, velocity, ammo.Drop,
                spread.Center, spread.Normal, out var time), Is.True);
            var crossing = player.LastShotPosition + ProjectileTrajectory.Displacement(velocity, ammo.Drop, time);
            Assert.That(Vector3.Distance(crossing, spread.Center), Is.LessThanOrEqualTo(spread.Radius));
            Assert.That(Mathf.Abs(Vector3.Dot(crossing - spread.Center, viewNormal)), Is.LessThan(.001f));
        }

        [TestCase("Щиток мехвода", "Driver_Visor_Hinge")]
        [TestCase("Верхний люк", "Cupola_Lid")]
        public void SettledShotsHitTheVisibleWeakSpotAt22Metres(string zoneLabel, string surfaceName)
        {
            const int samples = 256;
            var parts = target.GetComponentsInChildren<MeshFilter>();
            var surface = System.Array.Find(parts, part => part.name == surfaceName);
            Assert.That(surface, Is.Not.Null);
            var aim = surface.transform.TransformPoint(surface.sharedMesh.bounds.center);
            if (surfaceName == "Driver_Visor_Hinge")
            {
                var materials = surface.GetComponent<MeshRenderer>().sharedMaterials;
                var recess = System.Array.FindIndex(materials, material => material.name == "Recesses");
                Assert.That(recess, Is.GreaterThanOrEqualTo(0));
                var mesh = surface.sharedMesh;
                var vertices = mesh.vertices;
                var indices = mesh.GetTriangles(recess);
                Assert.That(indices.Length, Is.GreaterThan(0));
                var visibleSlit = new Bounds(vertices[indices[0]], Vector3.zero);
                foreach (var index in indices) visibleSlit.Encapsulate(vertices[index]);
                aim = surface.transform.TransformPoint(visibleSlit.center);
            }

            var front = target.transform.forward;
            var tankPosition = aim + front * 23.1f;
            tankPosition.y = target.transform.position.y;
            driver.Vehicle.Body.interpolation = RigidbodyInterpolation.None;
            player.transform.SetPositionAndRotation(tankPosition, Quaternion.LookRotation(-front));
            Physics.SyncTransforms();
            var eye = tankPosition + Vector3.up * 2.44f - front * .38f;
            var ray = new Ray(eye, (aim - eye).normalized);
            for (var index = 0; index < 240; index++) driver.UpdateWeaponAim(ray, .02f);
            var spread = driver.AimSpread;
            Assert.That(spread.Travel, Is.EqualTo(22f).Within(.3f));
            var ammo = player.Weapon.SelectedAmmo;
            var state = new WeaponState(player.Profile.MainWeapon, 1831);
            TestContext.WriteLine(
                $"Visible aim offset: {target.transform.InverseTransformVector(spread.Center - aim):F4}");
            TestContext.WriteLine($"Bore range: {spread.Travel:F2} m, elevation: {player.Mount.Elevation:F2} degrees");
            Fire(spread.LaunchDirection(Vector2.zero, ammo));
            Assert.That(player.LastZone, Is.EqualTo(zoneLabel));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            var penetrations = 0;
            var outcomes = new System.Collections.Generic.Dictionary<string, int>();
            for (var index = 0; index < samples; index++)
            {
                state.Reset();
                Assert.That(state.TryFire(spread, true, false, out var direction), Is.True);
                Fire(direction);
                if (player.LastZone == zoneLabel && player.LastImpact.Outcome == HitOutcome.Penetration)
                    penetrations++;
                if (player.LastZone == "Корпус" && player.LastImpact.Outcome == HitOutcome.Penetration)
                {
                    var mark = target.transform.InverseTransformPoint(world.RecentImpactPosition(target));
                    TestContext.WriteLine($"Hull impact mark: {mark:F3}");
                }

                var key = $"{player.LastZone} [{player.LastImpact.Outcome}]";
                outcomes.TryGetValue(key, out var total);
                outcomes[key] = total + 1;
            }

            TestContext.WriteLine($"{zoneLabel} at {spread.Travel:F2} m: {penetrations}/{samples} AP penetrations");
            foreach (var outcome in outcomes) TestContext.WriteLine($"{outcome.Key}: {outcome.Value}");
            Assert.That(penetrations, Is.InRange((int)(.75f * samples), samples - 1));

            void Fire(Vector3 direction)
            {
                target.ResetCombat();
                world.ResetShots();
                world.Launch(player, ammo, spread.Muzzle, direction);
                for (var step = 0; step < 120 && world.ActiveShells > 0; step++) world.Step(.02f);
                Assert.That(world.ResolvedShots, Is.EqualTo(1));
            }
        }

        [Test]
        public void FrontalShotsOnTheUpperPlateDoNotPenetrate()
        {
            var front = target.transform.forward;
            var origin = target.transform.TransformPoint(new Vector3(0f, 1.57f, 23f));
            var surfaces = new ImpactSurfaces();
            var penetrations = 0;
            var samples = 0;
            foreach (var side in new[] { -1f, 1f })
                for (var x = .17f; x <= .43f; x += .02f)
                for (var height = 1.19f; height <= 1.39f; height += .02f)
                {
                    var aim = target.transform.TransformPoint(new Vector3(side * x, height, .92f));
                    var direction = (aim - origin).normalized;
                    if (!world.Trace(origin, direction, 24f, player, out var contact, out var zone) ||
                        zone == null || contact.Owner != target ||
                        !surfaces.Fit(contact, direction, out var surface))
                        continue;
                    var point = target.transform.InverseTransformPoint(surface.Point);
                    if (zone.Label != "Верхний лоб" || Mathf.Abs(point.x) < .15f || point.y < 1.20f || point.y > 1.40f ||
                        Vector3.Dot(surface.Normal, front) < .55f)
                        continue;

                    samples++;
                    target.ResetCombat();
                    var impact = target.Receive(new Shot(samples, player.Weapon.SelectedAmmo, origin, direction), zone,
                        ArmorPlate.Facing(direction, contact.Normal), zone.Module);
                    if (impact.Outcome != HitOutcome.Penetration) continue;
                    if (++penetrations <= 14)
                        TestContext.WriteLine(
                            $"{zone.Label}: {surface.Visual.name} {point:F3} normal {target.transform.InverseTransformDirection(contact.Normal):F3}");
                }

            TestContext.WriteLine($"Frontal penetrations on the upper plate: {penetrations}/{samples}");
            Assert.That(samples, Is.GreaterThan(100));
            Assert.That(penetrations, Is.Zero);
        }

        private void FireLocal(CombatVehicle receiver, Vector3 origin, Vector3 direction, Ammunition ammo)
        {
            var shooter = receiver == player ? target : player;
            world.Launch(shooter, ammo, receiver.transform.TransformPoint(origin),
                receiver.transform.TransformDirection(direction));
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
