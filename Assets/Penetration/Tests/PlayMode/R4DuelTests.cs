using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Penetration.Tests
{
    public sealed class R4DuelTests
    {
        private const float Dt = .02f;
        private DuelMatch duel;
        private TrackedVehicle playerTracks, botTracks;
        private SimulationMode originalMode;

        [UnitySetUp]
        public IEnumerator LoadDuel()
        {
            originalMode = Physics.simulationMode;
            yield return SceneManager.LoadSceneAsync(DuelMatch.BattleScene);
            duel = Object.FindAnyObjectByType<DuelMatch>();
            Assert.That(duel, Is.Not.Null);
            duel.enabled = false;
            duel.World.enabled = false;
            Object.FindAnyObjectByType<ProvingGroundDriver>().enabled = false;
            playerTracks = duel.Player.GetComponent<TrackedVehicle>();
            botTracks = duel.Opponent.GetComponent<TrackedVehicle>();
            playerTracks.enabled = botTracks.enabled = false;
            playerTracks.Body.interpolation = botTracks.Body.interpolation = RigidbodyInterpolation.None;
            Physics.simulationMode = SimulationMode.Script;
            duel.Restart(1727);
        }

        [TearDown]
        public void RestoreSimulation() => Physics.simulationMode = originalMode;

        [Test]
        public void BotFindsContactMovesAndFiresWithSharedCombatRules()
        {
            Assert.That(duel.Player.Profile, Is.SameAs(duel.Opponent.Profile));
            Assert.That(duel.Player.Damage.Health, Is.EqualTo(500));
            Assert.That(duel.Opponent.Damage.Health, Is.EqualTo(500));
            var start = botTracks.Body.position;
            var firstContact = -1f;
            var firstShot = -1f;
            var laterShot = -1f;
            var maxLateral = 0f;
            var actions = new System.Collections.Generic.HashSet<BotAction>();
            for (var index = 1; index <= 2400 && duel.Opponent.Shots < 2; index++)
            {
                Step();
                var time = index * Dt;
                actions.Add(duel.Bot.Plan.Action);
                maxLateral = Mathf.Max(maxLateral, Mathf.Abs(botTracks.Body.position.x - start.x));
                if (duel.BotSight.Visible && firstContact < 0f) firstContact = time;
                if (duel.Opponent.Shots == 1 && firstShot < 0f) firstShot = time;
                if (duel.Opponent.Shots == 2) laterShot = time;
            }

            TestContext.WriteLine($"contact={firstContact:F2}s, first={firstShot:F2}s, next={laterShot:F2}s, " +
                                  $"position={botTracks.Body.position:F2}, lateral={maxLateral:F2}m, recoveries={duel.Bot.Recoveries}, " +
                                  $"route={duel.Bot.RouteLegs}, plan={duel.Bot.Plan.Point:F2}, changes={duel.Bot.PlanChanges}, actions={string.Join(", ", actions)}");
            Assert.That(firstContact, Is.InRange(0f, 32f));
            Assert.That(firstShot, Is.GreaterThanOrEqualTo(firstContact + 1.35f));
            Assert.That(laterShot - firstShot, Is.GreaterThan(duel.Opponent.Profile.MainWeapon.ReloadSeconds + .8f));
            Assert.That(duel.Opponent.Weapon.Remaining, Is.EqualTo(22));
            Assert.That(FlatDistance(start, botTracks.Body.position), Is.GreaterThan(5f));
            Assert.That(duel.Bot.PlanChanges, Is.LessThan(10));
            Assert.That(botTracks.ContactCount, Is.GreaterThan(0));
        }

        [Test]
        public void GunnerKeepsAReadyShotAcrossTemporaryCoverButCannotFireThroughIt()
        {
            Elevated(botTracks, 0f, 7f, 180f);
            Elevated(playerTracks, 0f, -7f, 0f);
            var screen = Screen(new Vector3(0f, 32.5f, 0f), new Vector3(7f, 5f, .4f));
            var behavior = ScriptableObject.CreateInstance<BotBehaviorProfile>();
            try
            {
                var gunner = new DuelGunner(duel.Opponent, behavior, new System.Random(3301));
                var contact = new BattleContact();
                for (var index = 0; index < 175; index++)
                {
                    contact.Update(true, playerTracks.Body.position, Vector3.forward, index * Dt, 10f);
                    gunner.Tick(contact, true, Dt);
                }

                Assert.That(gunner.HasShotLane, Is.False);
                Assert.That(duel.Opponent.Shots, Is.Zero);
                contact.Update(false, default, default, 3.5f, 10f);
                for (var index = 0; index < 30; index++) gunner.Tick(contact, true, Dt);
                screen.SetActive(false);
                Physics.SyncTransforms();
                contact.Update(true, playerTracks.Body.position, Vector3.forward, 4.1f, 10f);
                for (var index = 0; index < 20 && duel.Opponent.Shots == 0; index++) gunner.Tick(contact, true, Dt);
                Assert.That(duel.Opponent.Shots, Is.EqualTo(1));
                Assert.That(duel.Opponent.Weapon.Reload, Is.GreaterThan(0f));
                for (var index = 0; index < 20; index++) gunner.Tick(contact, true, Dt);
                Assert.That(duel.Opponent.Shots, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(behavior);
            }
        }

        [Test]
        public void MatchCyclesOpeningPairsAndTheCameraFacesTheNextBattle()
        {
            Assert.That(duel.OpeningCount, Is.EqualTo(3));
            var driver = Object.FindAnyObjectByType<ProvingGroundDriver>();
            for (var index = 0; index < 6; index++)
            {
                var old = duel.OpeningIndex;
                driver.ResetToStart();
                Assert.That(duel.OpeningIndex, Is.Not.EqualTo(old));
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(driver.Orbit.Yaw, duel.PlayerOpeningYaw)), Is.LessThan(.1f));
                Assert.That(duel.Opponent.Shots, Is.Zero);
            }
        }

        [Test]
        public void ParkedCarsClearTheHouseMeshes()
        {
            var houses = Enumerable.Range(0, duel.transform.childCount).Select(duel.transform.GetChild)
                .Where(node => node.name.StartsWith("House", StringComparison.Ordinal))
                .Select(node => (node.name, Bounds: RenderBounds(node))).ToArray();
            Assert.That(houses.Length, Is.GreaterThan(3));
            foreach (var name in new[] { "MotorTourer", "MotorDelivery", "MotorRunabout" })
            {
                var car = duel.transform.Find(name);
                Assert.That(car, Is.Not.Null);
                var bounds = RenderBounds(car);
                bounds.Expand(new Vector3(.45f, 0f, .45f));
                foreach (var house in houses)
                    Assert.That(bounds.Intersects(house.Bounds), Is.False, $"{name} lacks clearance at {house.name}");
            }

            static Bounds RenderBounds(Transform node)
            {
                var renderers = node.GetComponentsInChildren<MeshRenderer>();
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                return bounds;
            }
        }

        [TestCase(0, 9f, -9f)]
        [TestCase(1, 47f, -6f)]
        [TestCase(2, -39f, -6f)]
        public void SustainedBattleUsesInitiativeAndRepeatedFire(int opening, float playerX, float playerZ)
        {
            duel.Restart(19731 + opening, opening);
            var navigation = new DuelNavigation(duel.gameObject.scene.GetPhysicsScene(), duel.Positions, duel.Ground,
                duel.Passages);
            var destination = Point(playerX, playerZ);
            var start = botTracks.Body.position;
            var actions = new System.Collections.Generic.HashSet<BotAction>();
            var shotOrigins = new System.Collections.Generic.List<Vector3>();
            var travelingShots = 0;
            var firstShot = -1f;
            var previousShots = 0;
            var elapsed = 0f;
            var waypoint = playerTracks.Body.position;
            var flankChanged = false;
            for (var tick = 1; tick <= 5200 && duel.Outcome == DuelMatch.Result.Active; tick++)
            {
                elapsed = tick * Dt;
                var position = playerTracks.Body.position;
                var forward = playerTracks.Body.rotation * Vector3.forward;
                if (opening == 1 && !flankChanged && previousShots >= 2)
                {
                    destination = Point(36f, -14f);
                    waypoint = position;
                    flankChanged = true;
                }

                if (elapsed > 7f && FlatDistance(position, destination) > 2.3f)
                {
                    if (tick % 35 == 0 || FlatDistance(position, waypoint) < 1.4f)
                        if (!navigation.TryRoute(position, destination, out waypoint, out _))
                            waypoint = position;
                    playerTracks.SetCommand(DuelTrackDriver.Drive(position, forward, waypoint, .72f));
                }
                else playerTracks.SetCommand(default);

                var contact = duel.PlayerSight;
                var aim = contact.Visible
                    ? contact.Position + Vector3.up * .76f
                    : position + forward * 24f + Vector3.up;
                var muzzle = duel.Player.Mount.Muzzle.position;
                if (contact.Visible && !OpenLane(aim)) aim = contact.Position + Vector3.up * 1.49f;
                var compensated = ProjectileTrajectory.Elevate(muzzle, aim, duel.Player.Weapon.SelectedAmmo);
                var fire = elapsed > 12f && contact.Visible && duel.Player.Weapon.Loaded &&
                           Vector3.Angle(duel.Player.Mount.Direction, compensated - muzzle) < .95f && OpenLane(aim);
                duel.Player.Control(new WeaponCommand(aim, fire), Dt);
                var speed = botTracks.Body.linearVelocity.magnitude;
                Step();
                actions.Add(duel.Bot.Plan.Action);
                if (duel.Opponent.Shots == previousShots) continue;
                previousShots = duel.Opponent.Shots;
                shotOrigins.Add(duel.Opponent.LastShotPosition);
                if (firstShot < 0f) firstShot = elapsed;
                if (speed > .45f) travelingShots++;

                bool OpenLane(Vector3 point)
                {
                    var segment = point - muzzle;
                    return !duel.World.Trace(muzzle, segment.normalized, segment.magnitude, duel.Player,
                        out var hit, out _) || hit.Transform.IsChildOf(duel.Opponent.transform);
                }
            }

            var separation = shotOrigins.Count > 0
                ? shotOrigins.Max(point => FlatDistance(point, shotOrigins[0]))
                : 0f;
            TestContext.WriteLine($"opening={duel.OpeningName}, t={elapsed:F1}s, first={firstShot:F1}s, " +
                                  $"shots={previousShots}/{duel.Player.Shots}, moving={travelingShots}, shot relocation={separation:F1}m, " +
                                  $"HP={duel.Opponent.Damage.Health}/{duel.Player.Damage.Health}, result={duel.Outcome}, " +
                                  $"decisions={duel.Bot.PlanChanges}, recoveries={duel.Bot.Recoveries}, actions={string.Join(", ", actions)}");
            Assert.That(firstShot, Is.InRange(1.35f, 35f));
            Assert.That(previousShots, Is.GreaterThanOrEqualTo(4));
            Assert.That(duel.Player.Shots, Is.GreaterThan(0));
            Assert.That(separation, Is.GreaterThan(4f));
            Assert.That(actions.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(FlatDistance(botTracks.Body.position, start), Is.GreaterThan(4f));
            Assert.That(duel.Player.Damage.Health + duel.Opponent.Damage.Health, Is.LessThan(1000));
            if (opening == 0) Assert.That(travelingShots, Is.GreaterThan(0));
        }

        [Test]
        public void ContactUsesExposedTurretAndHoldsTheLastObservationForTenSeconds()
        {
            Elevated(botTracks, 0f, 10f, 180f);
            Elevated(playerTracks, 0f, -10f, 0f);
            Assert.That(duel.Opponent.SightingMeshes.Sum(part => BattleVision.Samples(part.sharedMesh).Length),
                Is.GreaterThan(40));
            var screen = Screen(new Vector3(0f, 30.93f, 0f), new Vector3(5f, 1.88f, .4f));
            duel.Observe();
            Assert.That(duel.BotSight.Visible, Is.True, "The cupola is exposed above the screen.");
            Assert.That(duel.PlayerSight.Visible, Is.True);
            var observed = duel.BotSight;
            screen.transform.position = new Vector3(0f, 32.5f, 0f);
            screen.transform.localScale = new Vector3(7f, 5f, .4f);
            Elevated(playerTracks, 1f, -10f, 73f);
            duel.Observe();
            Assert.That(duel.BotSight.Visible, Is.False);
            Assert.That(duel.BotSight.Spotted, Is.True);
            Assert.That(duel.BotSight.Position, Is.EqualTo(observed.Position));
            Assert.That(duel.BotSight.Forward, Is.EqualTo(observed.Forward));
            for (var step = 0; step < 490; step++) Step(move: false);
            Assert.That(duel.Bot.AimPoint, Is.EqualTo(observed.Position + Vector3.up * .91f));
            Assert.That(duel.Opponent.Shots, Is.Zero);
            Assert.That(duel.Opponent.BattleVisible, Is.True);
            for (var step = 0; step < 24; step++) Step(move: false);
            Assert.That(duel.Bot.AimPoint, Is.Null);
            Assert.That(duel.Opponent.GetComponentsInChildren<Renderer>().All(r => r.forceRenderingOff), Is.True);
            Assert.That(duel.Opponent.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger), Is.True);
            screen.SetActive(false);
            Physics.SyncTransforms();
            duel.Observe();
            Assert.That(duel.Opponent.BattleVisible, Is.True);
        }

        [Test]
        public void ProximitySpotsBothWaysWithoutOpeningThePhysicalLineOfFire()
        {
            Elevated(botTracks, 0f, 7.4f, 180f);
            Elevated(playerTracks, 0f, -7.4f, 0f);
            var wall = Screen(new Vector3(0f, 32f, 0f), new Vector3(9f, 6f, 1f));
            Assert.That(BattleVision.CanSee(duel.World, duel.Player, duel.Opponent, 120f), Is.False);
            Assert.That(BattleVision.CanSee(duel.World, duel.Opponent, duel.Player, 120f), Is.False);
            duel.Observe();
            Assert.That(duel.PlayerSight.Visible && duel.BotSight.Visible, Is.True);
            Assert.That(duel.World.Trace(new Vector3(0f, 31.3f, -7f), Vector3.forward, 15f, duel.Player,
                out var contact, out _, true), Is.True);
            Assert.That(contact.Collider.gameObject, Is.EqualTo(wall));
            Elevated(playerTracks, 0f, -7.8f, 0f);
            duel.Observe();
            Assert.That(duel.PlayerSight.Visible || duel.BotSight.Visible, Is.False);
            Assert.That(duel.PlayerSight.Spotted && duel.BotSight.Spotted, Is.True);
        }

        [Test]
        public void HiddenTargetCanBeHitPhysicallyWithoutSnappingPlayerAimOrShowingMarks()
        {
            Elevated(botTracks, 0f, 10f, 180f);
            Elevated(playerTracks, 0f, -10f, 0f);
            Screen(new Vector3(0f, 32.5f, 0f), new Vector3(9f, 6f, 1f));
            duel.Restart(1727);
            Elevated(botTracks, 0f, 10f, 180f);
            Elevated(playerTracks, 0f, -10f, 0f);
            duel.Observe();
            for (var step = 0; step < 510; step++) Step(move: false);
            Assert.That(duel.Opponent.BattleVisible, Is.False);
            var opponent = duel.Opponent;
            var point = opponent.transform.TransformPoint(new Vector3(0f, .88f, -1.05f));
            var direction = opponent.transform.forward;
            var origin = point - direction * 4f;
            var trace = duel.World.Trace(origin, direction, 6f, duel.Player, out var selected, out _, true);
            Assert.That(trace && selected.Transform.IsChildOf(opponent.transform), Is.False);
            duel.World.ResetShots();
            duel.World.SetArmorObserver(duel.Player);
            duel.World.Launch(duel.Player, duel.Player.Weapon.SelectedAmmo, origin, direction);
            for (var step = 0; step < 16 && duel.World.ActiveShells > 0; step++) duel.World.Step(Dt);
            Assert.That(opponent.Damage.Health, Is.EqualTo(430));
            var marks = opponent.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Impact decal").ToArray();
            var contacts = duel.World.LastArmorResults;
            TestContext.WriteLine(string.Join(", ", contacts.Select(hit => hit.Contact.Plate.Label)));
            Assert.That(marks, Has.Length.EqualTo(contacts.Count));
            Assert.That(marks.Any(mark => mark.transform.parent.name == "Hull"), Is.True);
            Assert.That(marks.All(mark => !mark.enabled), Is.True);
            opponent.SetBattleVisible(true);
            Assert.That(marks.All(mark => mark.enabled), Is.True);
        }

        [Test]
        public void VisionRangeAndDisabledGunLimitTheBot()
        {
            Elevated(playerTracks, 0f, -76f, 0f);
            Elevated(botTracks, 0f, 76f, 180f);
            Assert.That(BattleVision.CanSee(duel.World, duel.Opponent, duel.Player, 160f), Is.True);
            duel.Observe();
            Assert.That(duel.BotSight.Visible, Is.False);

            Place(botTracks, 0f, -46f, 180f);
            Place(playerTracks, 0f, -65f, 0f);
            duel.Observe();
            Assert.That(duel.BotSight.Visible, Is.True);
            duel.Opponent.Damage.DamageModule(ModuleId.Gun, 100f);
            Assert.That(duel.Opponent.Damage.Condition(ModuleId.Gun), Is.EqualTo(ModuleCondition.Critical));
            Assert.That(duel.Opponent.CanFire, Is.False);
            for (var index = 0; index < 210; index++) Step(move: false);
            Assert.That(duel.Opponent.Damage.Condition(ModuleId.Gun), Is.EqualTo(ModuleCondition.Sound));
            Assert.That(duel.Opponent.Damage.RepairRemaining, Is.GreaterThan(0f));
        }

        [Test]
        public void WestRidgeCanHideTheHullWhileLeavingTheTurretExposed()
        {
            var terrain = duel.Ground.GetComponent<TerrainCollider>();
            var observer = Point(-73f, 0f) + Vector3.up * 1.95f;
            var protectedPosition = Point(-28f, 0f);
            Assert.That(RidgeBetween(protectedPosition + Vector3.up * .74f), Is.True);
            Assert.That(RidgeBetween(protectedPosition + Vector3.up * 1.74f), Is.False);

            bool RidgeBetween(Vector3 target)
            {
                var segment = target - observer;
                return terrain.Raycast(new Ray(observer, segment.normalized), out _, segment.magnitude);
            }
        }

        [UnityTest]
        public IEnumerator BarnCameraShortensBesideTheWallAndSupportsOptics()
        {
            var orbit = Object.FindAnyObjectByType<OrbitCamera>();
            Place(playerTracks, 4.21f, 0f, -90f);
            orbit.Recenter(-90f, 10f, 7.6f);
            yield return null;
            var constrained = orbit.ActualDistance;
            Assert.That(constrained, Is.InRange(.15f, 1.8f));
            Assert.That(orbit.transform.position.x, Is.LessThan(5.07f));
            for (var index = 0; index < 7; index++) orbit.Look(Vector2.zero, 1f);
            yield return new WaitForSecondsRealtime(.52f);
            Assert.That(orbit.IsScoped, Is.True);
            Assert.That(orbit.Lens.fieldOfView, Is.LessThan(31f));
            Assert.That(orbit.transform.position.y - duel.Ground.SampleHeight(playerTracks.transform.position) -
                        duel.Ground.transform.position.y, Is.InRange(1.8f, 3.2f));

            Place(playerTracks, 4.21f, 0f, -90f);
            orbit.Recenter(-90f, 10f, 7.6f);
            Place(playerTracks, 0f, -18f, 0f);
            orbit.Look(new Vector2(562.5f, 0f), 0f);
            yield return null;
            Assert.That(orbit.ActualDistance, Is.LessThan(7.5f));
            yield return new WaitForSecondsRealtime(.78f);
            Assert.That(orbit.ActualDistance, Is.GreaterThan(6.9f));
        }

        [TestCase("HayStack")]
        [TestCase("WoodCrate")]
        public void FarmPropsBreakUnderThePhysicalTankAndRecoverOnReset(string name)
        {
            var original = duel.GetComponentsInChildren<BreakableObstacle>().First(prop => prop.name == name);
            var prop = Object.Instantiate(original);
            try
            {
                prop.transform.SetPositionAndRotation(Point(4f, -57f), Quaternion.identity);
                Place(playerTracks, 4f, -62f, 0f);
                Place(botTracks, -9f, -55f, 180f);
                playerTracks.SetCommand(new TrackCommand(1f, 1f));
                for (var index = 0; index < 190 && !prop.IsBroken; index++)
                {
                    playerTracks.Step(Dt);
                    botTracks.Step(Dt);
                    Physics.Simulate(Dt);
                }

                Assert.That(prop.IsBroken, Is.True);
                Assert.That(prop.IntactCollider.enabled, Is.False);
                Assert.That(prop.FragmentCount, Is.EqualTo(2));
                prop.Restore();
                Assert.That(prop.IntactCollider.enabled, Is.True);
                Assert.That(prop.IsBroken, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(prop.gameObject);
            }
        }

        [TestCase(0f, -12f, 0f, 12f, 0f)]
        [TestCase(0f, 12f, 0f, -12f, 0f)]
        [TestCase(9f, -20f, 10f, 14f, .10f)]
        [TestCase(-9f, -19f, -9f, 15f, .10f)]
        [TestCase(-27f, -23f, -39f, -5f, 1.8f)]
        public void TankDrivesAnAlternativeFarmRouteThroughRealContacts(float startX, float startZ, float endX,
            float endZ, float minimumClimb)
        {
            var navigation = new DuelNavigation(duel.gameObject.scene.GetPhysicsScene(), duel.Positions, duel.Ground,
                duel.Passages);
            Place(botTracks, startX, startZ, endZ > startZ ? 0f : 180f);
            Place(playerTracks, 0f, -43f, 0f);
            var start = botTracks.Body.position;
            var end = Point(endX, endZ);
            var waypoint = start;
            var contactTime = 0;
            var height = start.y;
            for (var index = 0; index < 2100 && FlatDistance(botTracks.Body.position, end) > 1.8f; index++)
            {
                var position = botTracks.Body.position;
                if (index % 30 == 0 || FlatDistance(waypoint, position) < 1.4f)
                    Assert.That(navigation.TryRoute(position, end, out waypoint, out _), Is.True,
                        $"Path failed at {position:F2} to {end:F2}, step {index}");
                botTracks.SetCommand(DuelTrackDriver.Drive(position, botTracks.Body.rotation * Vector3.forward,
                    waypoint, .85f));
                botTracks.Step(Dt);
                playerTracks.Step(Dt);
                Physics.Simulate(Dt);
                height = Mathf.Max(height, botTracks.Body.position.y);
                if (botTracks.ContactCount >= 4) contactTime++;
            }

            TestContext.WriteLine($"route start={start:F2}, end={botTracks.Body.position:F2}, " +
                                  $"distance={FlatDistance(botTracks.Body.position, end):F2}m, climb={height - start.y:F2}m, support ticks={contactTime}");
            Assert.That(FlatDistance(botTracks.Body.position, end), Is.LessThan(1.8f));
            Assert.That(contactTime, Is.GreaterThan(350));
            if (minimumClimb > 0f) Assert.That(height - start.y, Is.GreaterThan(minimumClimb));
        }

        [Test]
        public void CoveredRetreatGainsPriorityWhenTheBotIsAlmostDestroyed()
        {
            Elevated(playerTracks, 8f, -10f, 0f);
            Elevated(botTracks, 8f, 4f, 180f);
            Screen(new Vector3(0f, 31.4f, 0f), new Vector3(10f, 2.8f, 1.1f));
            var positions = new[] { new Vector3(-1f, 30f, 7f), new Vector3(8f, 30f, 4f) };
            var physics = duel.gameObject.scene.GetPhysicsScene();
            var behavior = ScriptableObject.CreateInstance<BotBehaviorProfile>();
            try
            {
                behavior.DecisionQuality = 1f;
                var tactics = new DuelTactics(physics, positions, behavior, new System.Random(12));
                var navigator = new DuelNavigation(physics, positions);
                var contact = new BattleContact();
                contact.Update(true, playerTracks.Body.position, Vector3.forward, 0f, 7f);
                var current = botTracks.Body.position;
                Assert.That(tactics.Choose(duel.Opponent, current, contact, true, 0, default, navigator,
                    out var healthy, out _, out _), Is.True);
                Assert.That(healthy.Action, Is.EqualTo(BotAction.Hold).Or.EqualTo(BotAction.Armor));
                var ammo = duel.Player.Weapon.SelectedAmmo;
                for (var index = 1; index <= 7; index++)
                    duel.Opponent.Damage.Apply(new Shot(index, ammo, current, Vector3.forward), 1f, 1f, ModuleId.None);

                Assert.That(tactics.Choose(duel.Opponent, current, contact, true, 0, healthy, navigator,
                    out var lowHealth, out _, out _), Is.True);
                TestContext.WriteLine(
                    $"health={duel.Opponent.Damage.Health} action={lowHealth.Action} at {lowHealth.Point:F2}");
                Assert.That(lowHealth.Action, Is.EqualTo(BotAction.Retreat));
                Assert.That(tactics.Occluded(contact.Position + Vector3.up * 1.45f,
                    lowHealth.Point + Vector3.up * .88f), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(behavior);
            }
        }

        [Test]
        public void UtilityChoosesAnExposedFlankOnlyWhenItImprovesTheAngle()
        {
            Place(playerTracks, 0f, -57f, 0f);
            Place(botTracks, 0f, -51f, 180f);
            var flank = Point(-6f, -57f);
            var options = new[] { flank };
            var physics = duel.gameObject.scene.GetPhysicsScene();
            var behavior = ScriptableObject.CreateInstance<BotBehaviorProfile>();
            try
            {
                behavior.DecisionQuality = 1f;
                var tactics = new DuelTactics(physics, options, behavior, new System.Random(11));
                var navigator = new DuelNavigation(physics, options, duel.Ground);
                var contact = new BattleContact();
                contact.Update(true, playerTracks.Body.position, Vector3.forward, 0f, 7f);
                Assert.That(tactics.Choose(duel.Opponent, botTracks.Body.position, contact, true, 0, default,
                    navigator, out var plan, out _, out _), Is.True);
                TestContext.WriteLine($"from frontal contact chose {plan.Action} at {plan.Point:F2}");
                Assert.That(plan.Action, Is.EqualTo(BotAction.Flank));
                Assert.That(FlatDistance(plan.Point, flank), Is.LessThan(.1f));

                contact.Update(true, playerTracks.Body.position, Vector3.back, 0f, 7f);
                Assert.That(tactics.Choose(duel.Opponent, botTracks.Body.position, contact, true, 0, default,
                    navigator, out plan, out _, out _), Is.True);
                Assert.That(plan.Action, Is.EqualTo(BotAction.Hold));
                Assert.That(FlatDistance(plan.Point, botTracks.Body.position), Is.LessThan(.1f));
            }
            finally
            {
                Object.DestroyImmediate(behavior);
            }
        }

        [Test]
        public void UtilityUsesCoverWhileReloadingAndPeeksWhenReady()
        {
            Elevated(playerTracks, 0f, -14f, 0f);
            Elevated(botTracks, 3.1f, 3.4f, 180f);
            Screen(new Vector3(0f, 31.4f, 0f), new Vector3(10f, 2.8f, 1.1f));
            var points = new[] { new Vector3(3.1f, 30f, 3.4f), new Vector3(7.7f, 30f, 3.3f), new Vector3(9f, 30f, 7f) };
            var physics = duel.gameObject.scene.GetPhysicsScene();
            var profile = ScriptableObject.CreateInstance<BotBehaviorProfile>();
            try
            {
                profile.DecisionQuality = 1f;
                var tactics = new DuelTactics(physics, points, profile, new System.Random(41));
                var navigator = new DuelNavigation(physics, points);
                var contact = new BattleContact();
                contact.Update(true, playerTracks.Body.position, Vector3.forward, 0f, 7f);
                contact.Update(false, default, default, 1f, 7f);
                var from = botTracks.Body.position;
                Assert.That(duel.Opponent.Weapon.Select(1), Is.True);
                Assert.That(tactics.Choose(duel.Opponent, from, contact, true, 0, default, navigator,
                    out var shelter, out _, out _), Is.True);
                TestContext.WriteLine($"reload={shelter.Action} at {shelter.Point:F2}, score={shelter.Score:F2}");
                Assert.That(shelter.Action, Is.EqualTo(BotAction.ReloadCover));
                Assert.That(FlatDistance(from, shelter.Point), Is.LessThan(1f));

                duel.Opponent.Advance(3f);
                Assert.That(tactics.Choose(duel.Opponent, from, contact, true, 0, shelter, navigator,
                    out var peek, out _, out _), Is.True);
                TestContext.WriteLine($"ready={peek.Action} at {peek.Point:F2}, score={peek.Score:F2}");
                Assert.That(peek.Action,
                    Is.EqualTo(BotAction.Attack).Or.EqualTo(BotAction.Flank).Or.EqualTo(BotAction.Armor));
                Assert.That(FlatDistance(from, peek.Point), Is.GreaterThan(2f));
                var angle = Vector3.Angle(Vector3.forward,
                    DuelTactics.HullFacing(Vector3.forward, Vector3.forward, duel.Opponent.Profile.TacticalHullArmor));
                Assert.That(angle, Is.InRange(18f, 40f));
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void BotRecoversWhenControlsCannotMoveItsHull()
        {
            botTracks.Body.constraints = RigidbodyConstraints.FreezeAll;
            for (var index = 0; index < 240 && duel.Bot.Recoveries == 0; index++) Step();
            Assert.That(duel.Bot.Recoveries, Is.EqualTo(1));
            var start = botTracks.Body.position;
            botTracks.Body.constraints = RigidbodyConstraints.None;
            for (var index = 0; index < 75; index++) Step();
            Assert.That(duel.Bot.State, Is.EqualTo(BotState.Recover));
            Assert.That(duel.Bot.Command.Left + duel.Bot.Command.Right, Is.LessThan(0f));
            Assert.That(FlatDistance(botTracks.Body.position, start), Is.GreaterThan(.5f));
        }

        [TestCase(false, true, DuelMatch.Result.Victory)]
        [TestCase(true, false, DuelMatch.Result.Defeat)]
        [TestCase(true, true, DuelMatch.Result.Draw)]
        public void BattleResultIsFinalUntilRestart(bool playerDies, bool opponentDies, DuelMatch.Result result)
        {
            var start = botTracks.Body.position;
            if (playerDies) DestroyTank(duel.Player);
            if (opponentDies) DestroyTank(duel.Opponent);
            Step();
            Assert.That(duel.Outcome, Is.EqualTo(result));
            Assert.That(duel.World.ActiveShells, Is.Zero);
            for (var index = 0; index < 10; index++) Step();
            Assert.That(duel.Outcome, Is.EqualTo(result));
            duel.Restart(1727);
            Assert.That(duel.Outcome, Is.EqualTo(DuelMatch.Result.Active));
            Assert.That(duel.Player.Damage.Health, Is.EqualTo(500));
            Assert.That(duel.Opponent.Damage.Health, Is.EqualTo(500));
            Assert.That(duel.Opponent.Weapon.Remaining, Is.EqualTo(24));
            Assert.That(Vector3.Distance(botTracks.Body.position, start), Is.LessThan(.001f));
        }

        private void DestroyTank(CombatVehicle actor)
        {
            var zone = actor.GetComponentsInChildren<CombatHitZone>().Single(z => z.Label == "Моторный отсек");
            var ammo = actor.Weapon.SelectedAmmo;
            for (var shot = 1; shot <= 8; shot++)
                actor.Receive(new Shot(shot, ammo, actor.transform.position, actor.transform.forward), zone,
                    -actor.transform.forward);
            Assert.That(actor.IsDestroyed, Is.True);
        }

        private static GameObject Screen(Vector3 position, Vector3 size)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetPositionAndRotation(position, Quaternion.identity);
            wall.transform.localScale = size;
            Physics.SyncTransforms();
            return wall;
        }

        private static void Elevated(TrackedVehicle tank, float x, float z, float yaw)
        {
            Put(tank, new Vector3(x, 30f, z), yaw);
        }

        private void Place(TrackedVehicle tank, float x, float z, float yaw) =>
            Put(tank, Point(x, z) + Vector3.up * .045f, yaw);

        private static void Put(TrackedVehicle tank, Vector3 position, float yaw)
        {
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            tank.transform.SetPositionAndRotation(position, rotation);
            tank.ResetAt(position, rotation);
            Physics.SyncTransforms();
        }

        private Vector3 Point(float x, float z) => new(x,
            duel.Ground.SampleHeight(new Vector3(x, 0f, z)) + duel.Ground.transform.position.y, z);

        private static float FlatDistance(Vector3 first, Vector3 second) =>
            Vector3.ProjectOnPlane(first - second, Vector3.up).magnitude;

        private void Step(bool move = true)
        {
            duel.Player.Advance(Dt);
            duel.Opponent.Advance(Dt);
            duel.World.Step(Dt);
            duel.Step(Dt);
            if (!move) return;
            playerTracks.Step(Dt);
            botTracks.Step(Dt);
            Physics.Simulate(Dt);
        }
    }
}
