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
            Assert.That(left.State.Reload, Is.EqualTo(6.4f).Within(.001f));
            Assert.That(left.State.Remaining, Is.EqualTo(21));
            Assert.That(actor.Concealment, Is.EqualTo(.01f));

            var rightAim = AimAt(actor, right, 24f);
            AimAndFire(actor, rightAim);
            Assert.That(actor.Shots, Is.EqualTo(2), $"Left {left.Readiness} / right {right.Readiness}");
            Assert.That(Vector3.Distance(actor.LastShotPosition, right.Muzzle.position), Is.LessThan(.001f));
            Assert.That(right.State.Remaining, Is.EqualTo(21));
            actor.Advance(6.5f);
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
                VerifyRestarts(duel, selection);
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

        private static void VerifyRestarts(DuelMatch duel, (bool, bool) selection)
        {
            var player = duel.Player.GetComponent<TrackedVehicle>();
            var opponent = duel.Opponent.GetComponent<TrackedVehicle>();
            var simulation = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                for (var opening = 0; opening < duel.OpeningCount; opening++)
                {
                    player.Body.angularVelocity = opponent.Body.angularVelocity = Vector3.right;
                    player.Body.linearVelocity = opponent.Body.linearVelocity = Vector3.forward;
                    duel.Restart(1921, opening);
                    var playerStart = player.Body.position;
                    var opponentStart = opponent.Body.position;
                    foreach (var track in new[] { player, opponent })
                    {
                        Assert.That(track.Body.linearVelocity, Is.EqualTo(Vector3.zero));
                        Assert.That(track.Body.angularVelocity, Is.EqualTo(Vector3.zero));
                    }

                    for (var tick = 0; tick < 125; tick++)
                    {
                        player.Step(.02f);
                        opponent.Step(.02f);
                        Physics.Simulate(.02f);
                        Assert.That((player.Body.rotation * Vector3.up).y, Is.GreaterThan(.9f), duel.OpeningName);
                        Assert.That((opponent.Body.rotation * Vector3.up).y, Is.GreaterThan(.9f), duel.OpeningName);
                    }
                    foreach (var track in new[] { player, opponent })
                    {
                        Assert.That(track.LeftTrack.Contacts, Is.GreaterThanOrEqualTo(2), duel.OpeningName);
                        Assert.That(track.RightTrack.Contacts, Is.GreaterThanOrEqualTo(2), duel.OpeningName);
                        Assert.That(track.Body.linearVelocity.magnitude, Is.LessThan(.18f), duel.OpeningName);
                    }
                    TestContext.WriteLine($"{selection}, {duel.OpeningName}: {playerStart:F2} / {opponentStart:F2}, " +
                        $"drift {Vector3.Distance(playerStart, player.Body.position):F3} / " +
                        $"{Vector3.Distance(opponentStart, opponent.Body.position):F3} m");
                }
            }
            finally { Physics.simulationMode = simulation; }
        }

        [UnityTest]
        public IEnumerator ClinchLaunchResolvesTheFirstArmorContactAndStillBlocksCover()
        {
            yield return LoadMarkIRange();
            var range = Object.FindAnyObjectByType<ProvingGroundRange>();
            var mark = range.Player;
            var light = range.Targets[0];
            var world = range.World;
            var heading = Vector3.left;
            var rotation = Quaternion.LookRotation(heading);
            var start = new Vector3(6f, 9.43f, -.58f);
            Assert.That(world.Trace(start, heading, 6f, light, out var surface, out _), Is.True);
            Assert.That(surface.Owner, Is.SameAs(mark));
            world.SetArmorObserver(light);

            foreach (var gap in new[] { .075f, -.055f })
            {
                mark.ResetCombat();
                light.ResetCombat();
                world.ResetShots();
                Freeze(light, start, rotation);
                var desiredMuzzle = surface.Point - heading * gap;
                Freeze(light, start + desiredMuzzle - light.Mount.Muzzle.position, rotation);
                AimAndFire(light, surface.Point);
                Assert.That(light.Shots, Is.EqualTo(1), $"Gap {gap:F3}, {light.Mount.Readiness}");
                Assert.That(Vector3.Dot(surface.Point - light.LastShotPosition, heading), Is.GreaterThan(0f));
                world.Step(.02f);
                Assert.That(world.LastArmorResults[0].Contact.Plate, Is.SameAs(surface.Plate));
                Assert.That(mark.Damage.Health, Is.EqualTo(580));
            }

            light.ResetCombat();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = light.Mount.Muzzle.position - heading * .18f;
            wall.transform.localScale = Vector3.one * .12f;
            Physics.SyncTransforms();
            AimAndFire(light, surface.Point);
            Assert.That(light.Shots, Is.Zero);
            Assert.That(light.Mount.Readiness, Is.EqualTo(GunReadiness.Obstructed));
            Assert.That(light.LastImpact.Outcome, Is.EqualTo(HitOutcome.MuzzleInCover));
            Object.Destroy(wall);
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
        public IEnumerator RealArmorStopsFrontalFireAndExposesTheFlanks()
        {
            yield return LoadMarkIRange();
            var range = Object.FindAnyObjectByType<ProvingGroundRange>();
            var mark = range.Player;
            var light = range.Targets[0];
            var world = range.World;
            Freeze(light, new Vector3(0, 8, 45));
            var rounds = new[] { light.Weapon.SelectedAmmo, mark.Weapon.SelectedAmmo };
            foreach (var target in new[] { mark, light })
            foreach (var ammo in rounds)
                foreach (var yaw in new[] { 0, 15, 20, 45, 90, 180 })
                {
                    var shooter = target == mark ? light : mark;
                    world.SetArmorObserver(shooter);
                    var outward = Quaternion.Euler(0f, yaw, 0f) * target.transform.forward;
                    var right = Vector3.Cross(Vector3.up, outward);
                    var directHits = 0;
                    var directPenetrations = 0;
                    var layeredHits = 0;
                    var layeredPenetrations = 0;
                    var zones = new System.Collections.Generic.SortedDictionary<string, int>();
                    for (var row = 0; row < 10; row++)
                        for (var column = -16; column <= 16; column++)
                        {
                            var grid = target == mark ? new Vector2(.235f, .205f) : new Vector2(.13f, .175f);
                            var origin = target.transform.position + right * (column * grid.x + .067f) +
                                         Vector3.up * (.46f + row * grid.y) + outward * 8f;
                            if (!world.Trace(origin, -outward, 13f, shooter, out var hit, out _) ||
                                hit.Owner != target) continue;
                            target.ResetCombat();
                            world.ResetShots();
                            var launch = ProjectileTrajectory.Elevate(origin, hit.Point, ammo) - origin;
                            world.Launch(shooter, ammo, origin, launch.normalized);
                            for (var tick = 0; tick < 120 && world.ActiveShells != 0; tick++) world.Step(.02f);
                            var first = world.LastArmorResults;
                            Assert.That(first, Is.Not.Null, $"{yaw}°, {row}/{column}");
                            Assert.That(first[0].Contact.Owner, Is.SameAs(target));
                            var hull = first.FirstOrDefault(result => !result.Contact.Plate.External);
                            if (hull.Contact.Owner == null) continue;
                            var penetrated = target.Damage.Health < target.Damage.Maximum;
                            if (first[0].Contact.Plate.External)
                            {
                                layeredHits++;
                                if (penetrated) layeredPenetrations++;
                            }
                            else
                            {
                                directHits++;
                                if (penetrated) directPenetrations++;
                            }

                            if (!penetrated) continue;
                            var label = hull.Contact.Plate.Label;
                            zones.TryGetValue(label, out var zoneHits);
                            zones[label] = zoneHits + 1;
                        }

                    var fraction = (float)directPenetrations / directHits;
                    TestContext.WriteLine($"{target.ModelName}, {ammo.Penetration:F0} mm, {yaw}°: " +
                        $"{directPenetrations}/{directHits} direct, {layeredPenetrations}/{layeredHits} layered. " +
                        string.Join(", ", zones.Select(pair => $"{pair.Key}: {pair.Value}")));
                    Assert.That(directHits, Is.GreaterThan(24));
                    if (target == mark && yaw == 0)
                        Assert.That(fraction, ammo.Penetration < 90f
                            ? Is.LessThan(.05f) : Is.InRange(.16f, .35f));
                    if (yaw == 90)
                        Assert.That(fraction, Is.GreaterThan(.58f));
                    if (target == mark && yaw == 20 && ammo.Penetration > 90f)
                        Assert.That(directPenetrations + layeredPenetrations, Is.GreaterThan(10));
                    if (target == light && yaw == 0)
                    {
                        Assert.That(zones.Keys, Does.Contain("Щиток мехвода"));
                        Assert.That(zones.Keys, Does.Contain("Верхний люк"));
                        Assert.That(zones.Keys, Does.Not.Contain("Лоб башни"));
                        Assert.That(zones.Keys, Does.Not.Contain("Маска орудия"));
                        Assert.That(zones.Keys, Does.Not.Contain("Верхний лоб"));
                        Assert.That(zones.Keys, Does.Not.Contain("Нижний лоб"));
                    }
                }
        }

        [UnityTest]
        public IEnumerator EachBarrelTakesExternalDamageWithoutHullHpLoss()
        {
            yield return LoadMarkIRange();
            var range = Object.FindAnyObjectByType<ProvingGroundRange>();
            var mark = range.Player;
            var light = range.Targets[0];
            var world = range.World;
            world.SetArmorObserver(light);
            foreach (var gun in mark.Installations)
            {
                mark.ResetCombat();
                world.ResetShots();
                var bore = gun.Muzzle.position - gun.Direction * .20f;
                world.Launch(light, light.Weapon.SelectedAmmo, bore + Vector3.up * .60f, Vector3.down);
                for (var tick = 0; tick < 120 && world.ActiveShells != 0; tick++) world.Step(.02f);
                var contacts = world.LastArmorResults;
                Assert.That(contacts, Has.Count.EqualTo(1));
                Assert.That(contacts[0].Impact.Outcome, Is.EqualTo(HitOutcome.ExternalModule));
                Assert.That(contacts[0].Contact.Plate.Module, Is.EqualTo(gun.GunModule));
                Assert.That(mark.Damage.Health, Is.EqualTo(650));
                Assert.That(mark.Damage.Condition(gun.GunModule), Is.EqualTo(ModuleCondition.Damaged));
                Assert.That(mark.Installations.Where(other => other != gun)
                    .All(other => mark.Damage.Condition(other.GunModule) == ModuleCondition.Sound), Is.True);
            }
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
        public IEnumerator ContactUsesVehicleMassAndDamageReducedTraction()
        {
            yield return LoadMarkIRange();
            var range = Object.FindAnyObjectByType<ProvingGroundRange>();
            var mark = range.Player;
            var ft = range.Targets[0];
            var heavy = mark.GetComponent<TrackedVehicle>();
            var light = ft.GetComponent<TrackedVehicle>();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetPositionAndRotation(new Vector3(110f, 49.5f, 100f), Quaternion.identity);
            floor.transform.localScale = new Vector3(28f, 1f, 38f);
            var simulation = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                Assert.That(heavy.Body.mass, Is.EqualTo(28000f));
                Assert.That(light.Body.mass, Is.EqualTo(6700f));
                Assert.That(heavy.Profile.TrackForce, Is.GreaterThan(light.Profile.TrackForce * 3f));
                var healthy = Push(false);
                var damaged = Push(true);
                TestContext.WriteLine($"Mark I net push: {healthy:F2} m healthy, {damaged:F2} m with critical engine.");
                Assert.That(healthy, Is.GreaterThan(.6f));
                Assert.That(damaged, Is.LessThan(healthy - .45f));
            }
            finally
            {
                Physics.simulationMode = simulation;
                Object.Destroy(floor);
            }

            float Push(bool damage)
            {
                mark.ResetCombat();
                ft.ResetCombat();
                foreach (var track in new[] { heavy, light })
                {
                    track.Body.isKinematic = false;
                    track.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                }
                var start = new Vector3(110f, 50.04f, 100f);
                heavy.ResetAt(start, Quaternion.identity);
                light.ResetAt(start + Vector3.forward * 6.1f, Quaternion.Euler(0f, 180f, 0f));
                Physics.SyncTransforms();
                if (damage)
                {
                    mark.Damage.DamageModule(ModuleId.Engine, 300f);
                    Assert.That(mark.Damage.Condition(ModuleId.Engine), Is.EqualTo(ModuleCondition.Critical));
                }

                for (var tick = 0; tick < 220; tick++)
                {
                    if (tick == 30)
                    {
                        var drive = TrackCommand.Mix(1f, 0f);
                        heavy.SetCommand(drive);
                        light.SetCommand(drive);
                    }
                    heavy.Step(.02f);
                    light.Step(.02f);
                    Physics.Simulate(.02f);
                }
                Assert.That((heavy.Body.rotation * Vector3.up).y, Is.GreaterThan(.95f));
                Assert.That((light.Body.rotation * Vector3.up).y, Is.GreaterThan(.95f));
                Assert.That(mark.Damage.Health, Is.EqualTo(650));
                Assert.That(ft.Damage.Health, Is.EqualTo(500));
                return heavy.Body.position.z - start.z;
            }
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

        private static void Freeze(CombatVehicle actor, Vector3 position, Quaternion? facing = null)
        {
            var track = actor.GetComponent<TrackedVehicle>();
            var rotation = facing ?? Quaternion.identity;
            track.ResetAt(position, rotation);
            track.enabled = false;
            track.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            track.Body.isKinematic = true;
            actor.transform.SetPositionAndRotation(position, rotation);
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
