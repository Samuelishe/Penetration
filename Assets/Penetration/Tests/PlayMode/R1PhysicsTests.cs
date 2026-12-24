using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Penetration.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Penetration.Tests
{
    public sealed class R1PhysicsTests
    {
        private const float Dt = 0.02f;
        private static readonly TrackCommand Forward = new(1f, 1f);
        private static readonly TrackCommand Reverse = new(-1f, -1f);
        private ProvingGroundDriver driver;
        private TrackedVehicle vehicle;
        private Transform marks;
        private Transform farm;
        private ProvingGroundEnvironment countryside;
        private SimulationMode originalMode;
        private int originalFrameRate;
        private int originalVSync;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            originalMode = Physics.simulationMode;
            originalFrameRate = Application.targetFrameRate;
            originalVSync = QualitySettings.vSyncCount;
            yield return SceneManager.LoadSceneAsync("ProvingGround", LoadSceneMode.Single);
            driver = UnityEngine.Object.FindAnyObjectByType<ProvingGroundDriver>();
            Assert.That(driver, Is.Not.Null);
            driver.enabled = false;
            vehicle = driver.Vehicle;
            Assert.That(vehicle.Profile, Is.Not.Null);
            Assert.That(vehicle.Body.mass, Is.EqualTo(vehicle.Profile.Mass));
            marks = GameObject.Find("Course Marks").transform;
            countryside = UnityEngine.Object.FindAnyObjectByType<ProvingGroundEnvironment>();
            farm = countryside.transform.Find("Farm enclosure and obstacle lane");
            vehicle.enabled = false;
            vehicle.Body.interpolation = RigidbodyInterpolation.None;
            Physics.simulationMode = SimulationMode.Script;
        }

        [TearDown]
        public void TearDown()
        {
            Physics.simulationMode = originalMode;
            Application.targetFrameRate = originalFrameRate;
            QualitySettings.vSyncCount = originalVSync;
        }

        [Test]
        public void FlatRestIsStable()
        {
            Reset("Flat");
            var before = vehicle.Body.position;
            Drive(default, 3f);
            var drift = Vector3.Distance(before, vehicle.Body.position);
            Measure(FormattableString.Invariant($"rest: contacts={vehicle.ContactCount}, drift={drift:F4} m, speed={vehicle.Body.linearVelocity.magnitude:F4} m/s"));
            Assert.That(vehicle.ContactCount, Is.EqualTo(vehicle.SupportCount));
            Assert.That(drift, Is.LessThan(0.05f));
            Assert.That(vehicle.Body.linearVelocity.magnitude, Is.LessThan(0.08f));
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void AcceleratesInBothDirections(int direction)
        {
            Reset("Flat");
            var before = vehicle.Body.position;
            Drive(direction > 0 ? Forward : Reverse, 4f);
            var displacement = (vehicle.Body.position.z - before.z) * direction;
            var speed = vehicle.Body.linearVelocity.z * direction;
            Measure(FormattableString.Invariant($"drive {direction:+0;-0}: distance={displacement:F3} m, speed={speed:F3} m/s"));
            Assert.That(displacement, Is.GreaterThan(direction > 0 ? 7f : 4f));
            Assert.That(speed, Is.GreaterThan(1.2f));
            Assert.That(Mathf.Abs(vehicle.Body.position.x - before.x), Is.LessThan(0.35f));
        }

        [TestCase(1)]
        [TestCase(-1)]
        public void TurnsInBothDirections(int direction)
        {
            Reset("Flat");
            var before = vehicle.Body.position;
            Drive(TrackCommand.Mix(0f, direction), 2f);
            var yaw = Mathf.DeltaAngle(0f, vehicle.Body.rotation.eulerAngles.y) * direction;
            Measure(FormattableString.Invariant($"turn {direction:+0;-0}: yaw={yaw:F2}°, translation={Vector3.Distance(before, vehicle.Body.position):F3} m"));
            Assert.That(yaw, Is.GreaterThan(30f));
            Assert.That(Vector3.Distance(before, vehicle.Body.position), Is.LessThan(1.3f));
        }

        [Test]
        public void BrakesAndLowGripExtendsStoppingDistance()
        {
            var asphalt = BrakeAfterRun("Flat");
            var lowGrip = BrakeAfterRun("Grip");
            Measure(FormattableString.Invariant($"brake: asphalt={asphalt.distance:F3} m to {asphalt.speed:F3} m/s; low grip={lowGrip.distance:F3} m to {lowGrip.speed:F3} m/s"));
            Assert.That(asphalt.speed, Is.LessThan(0.1f));
            Assert.That(asphalt.distance, Is.InRange(0.15f, 1.6f));
            Assert.That(lowGrip.distance, Is.GreaterThan(asphalt.distance + 0.19f));
            Assert.That(lowGrip.speed, Is.LessThan(0.15f));
        }

        [Test]
        public void ClimbsAndDescendsRamp()
        {
            Reset("Ramp");
            var start = vehicle.Body.position;
            var highest = start.y;
            var maxPitch = 0f;
            var minPitch = 0f;
            Drive(Forward, 9.5f, () =>
            {
                highest = Mathf.Max(highest, vehicle.Body.position.y);
                var pitch = Mathf.Asin(Mathf.Clamp((vehicle.Body.rotation * Vector3.forward).y, -1f, 1f)) * Mathf.Rad2Deg;
                maxPitch = Mathf.Max(pitch, maxPitch);
                minPitch = Mathf.Min(pitch, minPitch);
            });
            Measure(FormattableString.Invariant($"ramp: distance={vehicle.Body.position.z - start.z:F2} m, gain={highest - start.y:F2} m, pitch={minPitch:F1}°..{maxPitch:F1}°"));
            Assert.That(vehicle.Body.position.z, Is.GreaterThan(16f));
            Assert.That(highest - start.y, Is.GreaterThan(1.35f));
            Assert.That(maxPitch, Is.GreaterThan(8f));
            Assert.That(minPitch, Is.LessThan(-8f));
        }

        [Test]
        public void TraversesBankWithPhysicalRoll()
        {
            Reset("Bank");
            var before = vehicle.Body.position;
            Drive(Forward, 2.8f);
            var up = vehicle.Body.rotation * Vector3.up;
            var roll = Mathf.Asin(Mathf.Clamp(Mathf.Abs(up.x), 0f, 1f)) * Mathf.Rad2Deg;
            Measure(FormattableString.Invariant($"bank: distance={vehicle.Body.position.z - before.z:F2} m, lateral={vehicle.Body.position.x - before.x:F2} m, roll={roll:F2}°"));
            Assert.That(vehicle.Body.position.z - before.z, Is.GreaterThan(5f));
            Assert.That(Mathf.Abs(vehicle.Body.position.x - before.x), Is.LessThan(2f));
            Assert.That(roll, Is.InRange(6f, 18f));
        }

        [Test]
        public void SuspensionRespondsToRoughSlabAndStep()
        {
            Reset("Rough");
            var ranges = SampleTravel(7.5f);
            var endRough = vehicle.Body.position.z;
            Reset("Step");
            var step = SampleTravel(3.5f);
            Measure(FormattableString.Invariant($"rough: end-z={endRough:F2} m, stroke spread={ranges.stroke:F3} m; step: end-z={vehicle.Body.position.z:F2} m, stroke spread={step.stroke:F3} m"));
            Assert.That(endRough, Is.GreaterThan(12f));
            Assert.That(ranges.stroke, Is.GreaterThan(0.08f));
            Assert.That(vehicle.Body.position.z, Is.GreaterThan(22f));
            Assert.That(step.stroke, Is.GreaterThan(0.06f));
        }

        [Test]
        public void LosesContactInTrenchAndRegainsTraction()
        {
            Reset("Trench Drop", false);
            var before = vehicle.Body.position;
            Drive(Forward, 0.15f);
            var airborneContacts = vehicle.ContactCount;
            var airDistance = Mathf.Abs(vehicle.Body.position.z - before.z);
            var airTraction = vehicle.LeftTrack.Traction + vehicle.RightTrack.Traction;
            Drive(default, 2.5f);
            var landed = vehicle.ContactCount;
            var recoveredY = vehicle.Body.position.y;
            var beforeDrive = vehicle.Body.position.z;
            Drive(Forward, 2.5f);
            Measure(FormattableString.Invariant($"trench: contacts={airborneContacts}->{landed}, air traction={airTraction:F0} N, air displacement={airDistance:F4} m, landing height={recoveredY:F2} m, recovered drive={vehicle.Body.position.z - beforeDrive:F2} m"));
            Assert.That(airborneContacts, Is.Zero);
            Assert.That(airDistance, Is.LessThan(0.02f));
            Assert.That(airTraction, Is.Zero);
            Assert.That(landed, Is.GreaterThanOrEqualTo(8));
            Assert.That(vehicle.Body.position.z - beforeDrive, Is.GreaterThan(2.2f));
        }

        [Test]
        public void CanRollOverWithoutAutoLeveling()
        {
            Reset("Roll", false);
            var peakAngle = 0f;
            Drive(default, 4f, () => peakAngle = Mathf.Max(peakAngle, Vector3.Angle(vehicle.Body.rotation * Vector3.up, Vector3.up)));
            var finishAngle = Vector3.Angle(vehicle.Body.rotation * Vector3.up, Vector3.up);
            Measure(FormattableString.Invariant($"rollover: start=80°, peak={peakAngle:F1}°, final={finishAngle:F1}°, contacts={vehicle.ContactCount}"));
            Assert.That(peakAngle, Is.GreaterThan(100f));
            Assert.That(finishAngle, Is.GreaterThan(85f));
            Assert.That(vehicle.ContactCount, Is.Zero);
        }

        [Test]
        public void SharedSolverRespondsToDifferentProfile()
        {
            var reference = vehicle.Profile;
            var alternate = ScriptableObject.CreateInstance<TrackedVehicleProfile>();
            try
            {
                Reset("Flat");
                Drive(Forward, 3.5f);
                var speed = vehicle.Body.linearVelocity.z;
                vehicle.Configure(alternate, Physics.DefaultRaycastLayers);
                Reset("Flat");
                Drive(Forward, 3.5f);
                var other = vehicle.Body.linearVelocity.z;
                Measure(FormattableString.Invariant($"profiles: {reference.Mass:F0} kg -> {speed:F2} m/s, {alternate.Mass:F0} kg -> {other:F2} m/s"));
                Assert.That(vehicle.Body.mass, Is.EqualTo(alternate.Mass));
                Assert.That(vehicle.ContactCount, Is.GreaterThanOrEqualTo(8));
                Assert.That(speed - other, Is.GreaterThan(0.5f));
            }
            finally
            {
                vehicle.Configure(reference, Physics.DefaultRaycastLayers);
                UnityEngine.Object.Destroy(alternate);
            }
        }

        [Test]
        public void DrivesHillTakesBypassAndCrossesNaturalRoughGround()
        {
            Reset("Hill run");
            var start = vehicle.Body.position;
            var highest = start.y;
            Drive(Forward, 10.4f, () => highest = Mathf.Max(highest, vehicle.Body.position.y));
            var climb = vehicle.Body.position - start;
            var gain = highest - start.y;
            Reset("Hill bypass");
            start = vehicle.Body.position;
            Drive(Forward, 10.4f);
            var bypass = vehicle.Body.position - start;
            Reset("Country rough");
            start = vehicle.Body.position;
            var sample = SampleTravel(6f);
            var rough = vehicle.Body.position - start;
            Measure(FormattableString.Invariant($"countryside: hill={climb.z:F2} m forward, peak climb={gain:F2} m; bypass={bypass.z:F2} m forward, Δy={bypass.y:F2} m; rough={rough.z:F2} m, stroke={sample.stroke:F3} m"));
            Assert.That(climb.z, Is.GreaterThan(19f));
            Assert.That(gain, Is.GreaterThan(3f));
            Assert.That(bypass.z, Is.GreaterThan(19f));
            Assert.That(bypass.y, Is.LessThan(gain - 1f));
            Assert.That(rough.z, Is.GreaterThan(11f));
            Assert.That(sample.stroke, Is.GreaterThan(.065f));
        }

        [TestCase("Fence run", "RailFence")]
        [TestCase("Gate run", "FieldGate")]
        [TestCase("Shed run", "FieldShed")]
        [TestCase("Birch run", "YoungBirch")]
        public void BreakableObjectGivesWayAndRestores(string marker, string prop)
        {
            var obstacle = farm.Find(prop).GetComponent<BreakableObstacle>();
            var piece = obstacle.GetFragment(0);
            var initialPosition = piece.transform.position;
            Reset(marker);
            Drive(Forward, 4.7f);
            var displacement = Vector3.Distance(initialPosition, piece.position);
            var angle = Vector3.Angle(piece.rotation * Vector3.up, Vector3.up);
            Measure(FormattableString.Invariant($"{prop}: impact={obstacle.LastImpactEnergy:F0} J, impulse={obstacle.LastImpulse:F0} N·s, fragments={obstacle.FragmentCount}, moved={displacement:F2} m, lean={angle:F1}°"));
            Assert.That(obstacle.IsBroken, Is.True);
            Assert.That(obstacle.IntactCollider.enabled, Is.False);
            Assert.That(piece.detectCollisions, Is.True);
            Assert.That(piece.isKinematic, Is.False);
            if (prop == "YoungBirch")
            {
                var capsule = piece.GetComponent<CapsuleCollider>();
                var size = capsule.bounds.size;
                Assert.That(angle, Is.GreaterThan(55f));
                Assert.That(Mathf.Max(size.x, size.z), Is.InRange(2.7f, 4.4f));
                Assert.That(size.y, Is.LessThan(2.4f));
            }
            else
            {
                Assert.That(displacement, Is.GreaterThan(.16f));
            }
            driver.ResetToStart();
            Assert.That(obstacle.IsBroken, Is.False);
            Assert.That(obstacle.IntactCollider.enabled, Is.True);
            Assert.That(piece.detectCollisions, Is.False);
            Assert.That(Vector3.Distance(initialPosition, piece.position), Is.LessThan(.03f));
        }

        [TestCase("Oak run", "OldOak")]
        [TestCase("Boulder run", "Boulder")]
        public void HeavyObstaclesStopTheTank(string marker, string prop)
        {
            Reset(marker);
            Drive(Forward, 4.5f);
            var obstacle = farm.Find(prop);
            var gap = obstacle.position.z - vehicle.Body.position.z;
            Measure(FormattableString.Invariant($"{prop}: gap={gap:F2} m, speed={vehicle.Body.linearVelocity.magnitude:F3} m/s"));
            Assert.That(gap, Is.GreaterThan(1.05f));
            Assert.That(vehicle.Body.linearVelocity.magnitude, Is.LessThan(.5f));
            if (obstacle.TryGetComponent<BreakableObstacle>(out var tree))
            {
                Assert.That(tree.LastImpactEnergy, Is.GreaterThan(1000f));
                Assert.That(tree.IsBroken, Is.False);
            }
        }

        [Test]
        public void CameraShortensAgainstOakAndClearsOpenSide()
        {
            var oak = farm.Find("OldOak");
            vehicle.ResetAt(oak.position + Vector3.forward * 2.4f + Vector3.up * .1f, Quaternion.identity);
            vehicle.transform.SetPositionAndRotation(vehicle.Body.position, vehicle.Body.rotation);
            Physics.SyncTransforms();
            driver.Orbit.Recenter(0f, 9f, 6f);
            var obstructed = driver.Orbit.ActualDistance;
            driver.Orbit.Recenter(180f, 23f, 6f);
            var clear = driver.Orbit.ActualDistance;
            Measure(FormattableString.Invariant($"camera oak: blocked={obstructed:F2} m, clear side={clear:F2} m"));
            Assert.That(obstructed, Is.InRange(.2f, 3f));
            Assert.That(clear, Is.EqualTo(6f).Within(.05f));
        }

        [UnityTest]
        public IEnumerator FixedUpdateIsStableAtTwoRenderCadences()
        {
            Physics.simulationMode = SimulationMode.FixedUpdate;
            QualitySettings.vSyncCount = 0;
            vehicle.enabled = true;
            var distances = new float[2];
            var measured = new float[2];
            for (var index = 0; index < distances.Length; index++)
            {
                Application.targetFrameRate = index == 0 ? 24 : 75;
                Reset("Flat", false);
                for (var i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
                var start = vehicle.Body.position.z;
                var frames = Time.frameCount;
                var time = Time.realtimeSinceStartupAsDouble;
                vehicle.SetCommand(Forward);
                for (var step = 0; step < 120; step++) yield return new WaitForFixedUpdate();
                vehicle.SetCommand(default);
                distances[index] = vehicle.Body.position.z - start;
                measured[index] = (float)((Time.frameCount - frames) / (Time.realtimeSinceStartupAsDouble - time));
            }
            Measure(FormattableString.Invariant($"render cadence: observed={measured[0]:F1}/{measured[1]:F1} FPS, distance={distances[0]:F3}/{distances[1]:F3} m"));
            Assert.That(measured[1] - measured[0], Is.GreaterThan(6f));
            Assert.That(distances[0], Is.GreaterThan(4f));
            Assert.That(distances[1], Is.EqualTo(distances[0]).Within(0.18f));
        }

        [TestCase(1, -1)]
        [TestCase(1, 1)]
        [TestCase(-1, -1)]
        [TestCase(-1, 1)]
        public void PlayerCombinationsMoveOnExpectedSide(int direction, int turn)
        {
            const float duration = 3f;
            Reset("Flat");
            Drive(direction > 0 ? Forward : Reverse, duration);
            var straightSpeed = SpeedAlongHull();

            Reset("Flat");
            var start = vehicle.Body.position;
            Drive(TrackCommand.FromPlayerInput(direction, turn), duration);
            var delta = vehicle.Body.position - start;
            var turningSpeed = SpeedAlongHull();
            Measure(FormattableString.Invariant(
                $"player axes ({direction},{turn}): x={delta.x:F3} m, z={delta.z:F3} m, turning={turningSpeed:F3} m/s, straight={straightSpeed:F3} m/s, belts={vehicle.LeftTrack.BeltSpeed:F3}/{vehicle.RightTrack.BeltSpeed:F3} m/s"));
            Assert.That(delta.z * direction, Is.GreaterThan(.6f));
            Assert.That(delta.x * turn, Is.GreaterThan(.18f));
            Assert.That(turningSpeed, Is.InRange(.4f * straightSpeed, .90f * straightSpeed));
            Assert.That(direction * vehicle.LeftTrack.BeltSpeed, Is.GreaterThan(.15f));
            Assert.That(direction * vehicle.RightTrack.BeltSpeed, Is.GreaterThan(.15f));

            float SpeedAlongHull() =>
                direction * Vector3.Dot(vehicle.Body.linearVelocity, vehicle.Body.rotation * Vector3.forward);
        }

        [TestCase("Low step 0.18 m", 0.76f, 0f)]
        [TestCase("Tall step 0.38 m", 1.0f, 0f)]
        [TestCase("Tall step 0.38 m", 1.0f, -12f)]
        public void R2CrossesControlSteps(string obstacleName, float throttle, float yaw)
        {
            var box = GameObject.Find(obstacleName).GetComponent<BoxCollider>();
            var crossing = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var start = new Vector3(box.bounds.center.x, .07f, box.bounds.center.z) - crossing * 3.6f;
            Place(start, Quaternion.Euler(0, yaw, 0));
            var max = vehicle.Body.position.y;
            Drive(new TrackCommand(throttle, throttle), 7f, () => max = Mathf.Max(max, vehicle.Body.position.y));
            var passed = Vector3.Dot(vehicle.Body.position - box.bounds.center, crossing);
            Measure(FormattableString.Invariant(
                $"{obstacleName}: height={box.bounds.size.y:F2} m, yaw={yaw:F0}°, advance={passed:F2} m past center, peak Y={max:F3} m"));
            Assert.That(passed, Is.GreaterThan(1.3f));
            Assert.That(max, Is.GreaterThan(box.bounds.size.y * .35f));
        }

        [TestCase(0f, .72f)]
        [TestCase(24f, 1f)]
        public void R2CrossesSmallStone(float yaw, float throttle)
        {
            var rock = UnityEngine.Object.Instantiate(countryside.GetComponentsInChildren<MeshCollider>()
                .First(collider => collider.transform.parent.name == "Flint").transform.parent.gameObject);
            try
            {
                rock.transform.SetPositionAndRotation(new Vector3(-2.70f, 0, -17f), Quaternion.Euler(0, 16f, 0));
                rock.transform.localScale = Vector3.one;
                var col = rock.GetComponentInChildren<MeshCollider>();
                var forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                Place(new Vector3(-2, .07f, -17f) - forward * 3.7f, Quaternion.Euler(0, yaw, 0));
                var max = vehicle.Body.position.y;
                Drive(new TrackCommand(throttle, throttle), 6.1f, () => max = Mathf.Max(max, vehicle.Body.position.y));
                var advance = Vector3.Dot(vehicle.Body.position - rock.transform.position, forward);
                Measure(FormattableString.Invariant(
                    $"small stone: height={col.bounds.max.y:F3} m, yaw={yaw:F0}°, advance={advance:F2} m, peak Y={max:F2} m"));
                Assert.That(advance, Is.GreaterThan(1.7f));
                Assert.That(max, Is.GreaterThan(.04f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rock);
            }
        }

        [Test]
        public void R2LeavesTrenchAndRecoversLevelTravel()
        {
            Reset("Trench");
            var lowest = vehicle.Body.position.y;
            Drive(Forward, 8.2f, () => lowest = Mathf.Min(lowest, vehicle.Body.position.y));
            Measure(FormattableString.Invariant($"trench crossing: low={lowest:F2} m, end={vehicle.Body.position:F2}"));
            Assert.That(lowest, Is.LessThan(-.85f));
            Assert.That(vehicle.Body.position.z, Is.GreaterThan(25.5f));
            Assert.That(vehicle.Body.position.y, Is.GreaterThan(-.2f));
        }

        [Test]
        public void R2BeltWheelsTurretGunAndPaintAreIndependent()
        {
            Reset("Flat");
            var visuals = vehicle.GetComponent<RenaultFTVisuals>();
            Assert.That(visuals, Is.Not.Null);
            var nodes = vehicle.GetComponentsInChildren<Transform>();
            var l = nodes.Single(node => node.name == "Track_L_Link_01");
            var r = nodes.Single(node => node.name == "Track_R_Link_01");
            var wheel = nodes.Single(node => node.name == "RoadWheel_L_01");
            var gun = nodes.Single(node => node.name == "Gun_Pitch_SA18");
            var turret = nodes.Single(node => node.name == "Turret_Yaw");
            var beforeLeft = l.localPosition;
            var beforeRight = r.localPosition;
            var wheelRest = wheel.localRotation;
            var gunRest = gun.localRotation;
            var turretRest = turret.localRotation;
            Drive(new TrackCommand(1f, -1f), .65f, () => visuals.Animate(Dt));
            Assert.That(visuals.LeftPhase, Is.InRange(.15f, 3f));
            Assert.That(visuals.RightPhase, Is.InRange(6f, 9.1f));
            Assert.That(Vector3.Distance(l.localPosition, beforeLeft), Is.GreaterThan(.1f));
            Assert.That(Vector3.Distance(r.localPosition, beforeRight), Is.GreaterThan(.1f));
            Assert.That(Quaternion.Angle(wheelRest, wheel.localRotation), Is.GreaterThan(8f));
            var aim = vehicle.transform.TransformDirection(Quaternion.Euler(-40f, 100f, 0f) * Vector3.forward);
            var combat = driver.Combat;
            var mount = combat.Mount;
            mount.Aim(combat.Profile.MainWeapon, mount.Muzzle.position + aim * 180f, 1f, 2f);
            Assert.That(mount.Yaw, Is.EqualTo(76f).Within(.01f));
            Assert.That(mount.Elevation, Is.EqualTo(28f));
            Assert.That(Quaternion.Angle(gunRest, gun.localRotation), Is.EqualTo(28f).Within(.01f));
            Assert.That(Quaternion.Angle(turretRest, turret.localRotation), Is.EqualTo(76f).Within(.01f));
            driver.Orbit.Recenter(21f, 13f);
            var independent = driver.Orbit.ViewDirection;
            vehicle.Body.rotation *= Quaternion.Euler(0f, 90f, 0f);
            Assert.That(driver.Orbit.ViewDirection, Is.EqualTo(independent));
            for (var index = 1; index <= 3; index++)
            {
                visuals.CyclePaint();
                Assert.That(visuals.PaintIndex, Is.EqualTo(index % 3));
            }

            driver.ResetToStart();
            Assert.That(mount.Yaw, Is.Zero);
            Assert.That(mount.Elevation, Is.Zero);
            Assert.That(visuals.LeftPhase, Is.Zero);
        }

        [TestCase("Birch run", "YoungBirch")]
        [TestCase("Shed run", "FieldShed")]
        public void R2GroundedDebrisSettlesAndResetRestoresIt(string marker, string name)
        {
            var obstacle = farm.Find(name).GetComponent<BreakableObstacle>();
            var piece = obstacle.GetFragment(0);
            var initialPosition = piece.position;
            Reset(marker);
            Drive(Forward, 4.2f);
            Assert.That(obstacle.IsBroken, Is.True);
            Assert.That(piece.detectCollisions, Is.True);
            Reset("Flat");
            Drive(default, 10f, () => obstacle.UpdateFragments(Dt));
            Measure(FormattableString.Invariant($"{name} after settling: pos={piece.position:F2}, lean={Vector3.Angle(Vector3.up, piece.rotation * Vector3.up):F1}°, linear={piece.linearVelocity.magnitude:F3}, angular={piece.angularVelocity.magnitude:F3}, settled={obstacle.IsFragmentSettled(0)}"));
            Assert.That(obstacle.IsFragmentSettled(0), Is.True);
            Assert.That(piece.detectCollisions, Is.False);
            driver.ResetToStart();
            Assert.That(obstacle.IsBroken, Is.False);
            Assert.That(obstacle.IsFragmentSettled(0), Is.False);
            Assert.That(Vector3.Distance(initialPosition, piece.position), Is.LessThan(.03f));
        }

        [Test]
        public void CourseLabelsUseDepthTestedWorldMaterial()
        {
            var labels = UnityEngine.Object.FindObjectsByType<TextMesh>();
            Assert.That(labels.Length, Is.GreaterThanOrEqualTo(7));
            foreach (var label in labels)
            {
                var rendered = label.GetComponent<MeshRenderer>();
                Assert.That(rendered.sharedMaterial.shader.name, Is.EqualTo("Penetration/World Sign Text"));
                Assert.That(label.font, Is.Not.Null);
            }
        }

        private void Place(Vector3 position, Quaternion rotation)
        {
            vehicle.ResetAt(position, rotation);
            Physics.SyncTransforms();
            Drive(default, 1.6f);
        }

        [Test]
        public void R2RockingKeepsVisualShoesNearTheSupportPlane()
        {
            Reset("Flat");
            var visuals = vehicle.GetComponent<RenaultFTVisuals>();
            var shoes = vehicle.GetComponentsInChildren<Transform>().Where(node =>
                node.name.StartsWith("Track_", StringComparison.Ordinal) && node.name.Contains("_Link_")).ToArray();
            Assert.That(shoes.Length, Is.EqualTo(64));
            var lowest = 0f;
            var pitch = 0f;
            Action sample = () =>
            {
                visuals.Animate(Dt);
                foreach (var shoe in shoes)
                    lowest = Mathf.Min(lowest, shoe.position.y - .04f);
                pitch = Mathf.Max(pitch, Vector3.Angle(vehicle.Body.rotation * Vector3.up, Vector3.up));
            };
            for (var index = 0; index < 3; index++)
            {
                Drive(Forward, .85f, sample);
                Drive(Reverse, .85f, sample);
            }
            Measure(FormattableString.Invariant($"rocking: worst shoe-to-floor clearance={lowest:F3} m, peak tilt={pitch:F1}°"));
            Assert.That(lowest, Is.GreaterThan(-.10f));
            Assert.That(pitch, Is.GreaterThan(.25f));
        }

        private void Reset(string marker, bool settle = true)
        {
            var mark = marks.Find(marker);
            vehicle.ResetAt(mark.position, mark.rotation);
            Physics.SyncTransforms();
            if (settle) Drive(default, 2f);
        }

        private void Drive(TrackCommand command, float seconds, Action sample = null)
        {
            vehicle.SetCommand(command);
            for (var step = 0; step < Mathf.RoundToInt(seconds / Dt); step++)
            {
                vehicle.Step(Dt);
                Physics.Simulate(Dt);
                sample?.Invoke();
            }
        }

        private (float distance, float speed) BrakeAfterRun(string marker)
        {
            Reset(marker);
            Drive(Forward, 3f);
            var before = vehicle.Body.position.z;
            Drive(new TrackCommand(0f, 0f, true), 2f);
            return (vehicle.Body.position.z - before, vehicle.Body.linearVelocity.magnitude);
        }

        private (float stroke, int contacts) SampleTravel(float time)
        {
            var max = 0f;
            var min = vehicle.Profile.Travel;
            var contacts = vehicle.SupportCount;
            Drive(Forward, time, () =>
            {
                contacts = Mathf.Min(contacts, vehicle.ContactCount);
                for (var index = 0; index < vehicle.SupportCount; index++)
                {
                    var support = vehicle.GetSupport(index);
                    if (!support.Grounded) continue;
                    max = Mathf.Max(max, support.Compression);
                    min = Mathf.Min(min, support.Compression);
                }
            });
            return (max - min, contacts);
        }

        private static void Measure(string result) => Debug.Log($"R1 physics | {result}");
    }
}
