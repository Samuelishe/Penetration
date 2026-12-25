using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Penetration.Tests
{
    public sealed class ArmorModelV2Tests
    {
        private CombatVehicle player, target;
        private CombatWorld world;
        private readonly List<BattleFeedback> feedback = new();

        [UnitySetUp]
        public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("ProvingGround", LoadSceneMode.Single);
            var driver = Object.FindAnyObjectByType<ProvingGroundDriver>();
            player = driver.Range.Player;
            target = driver.Range.Targets[0];
            world = driver.Range.World;
            feedback.Clear();
            world.Feedback += feedback.Add;
            driver.enabled = false;
            yield return null;
            driver.ResetToStart();
        }

        [TestCase(.33f, 1.31f, 3f, -1f, "Верхний лоб", 101f, HitOutcome.Blocked)]
        [TestCase(0f, .70f, 3f, -1f, "Нижний лоб", 98f, HitOutcome.Blocked)]
        [TestCase(.12f, .76f, -2f, 1f, "Моторный отсек", 21f, HitOutcome.Penetration)]
        public void VisibleHullPlates(float x, float y, float z, float sign, string label,
            float thickness, HitOutcome outcome)
        {
            var origin = At(x, y, z);
            var forward = target.transform.forward * sign;
            Assert.That(world.Trace(origin, forward, 3f, player, out var hit, out var plate), Is.True);
            Assert.That(hit.Owner, Is.SameAs(target));
            Assert.That(hit.Surface.Visual.name, Is.EqualTo("Hull"));
            Assert.That(plate.Label, Is.EqualTo(label));
            Assert.That(plate.Millimeters, Is.EqualTo(thickness));
            Fire(origin, forward);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(outcome));
            Assert.That(target.Damage.Health, Is.EqualTo(outcome == HitOutcome.Blocked ? 500 : 430));
            Assert.That(Vector3.Distance(world.RecentImpactPosition(target), hit.Point), Is.LessThan(.10f));
        }

        [TestCase(.58f, HitOutcome.Blocked)]
        [TestCase(.12f, HitOutcome.Ricochet)]
        public void ObliquityUsesTriangleNormal(float cosine, HitOutcome outcome)
        {
            Assert.That(world.Trace(At(0, .70f, 3), -target.transform.forward, 3f, player, out var hit, out _),
                Is.True);
            var tangent = Vector3.Cross(hit.Normal, target.transform.right).normalized;
            var direction = -cosine * hit.Normal + Mathf.Sqrt(1f - cosine * cosine) * tangent;
            Fire(hit.Point - direction * .03f, direction);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(outcome));
            Assert.That(feedback, Has.Count.EqualTo(1));
            Assert.That(feedback[0].Kind, Is.EqualTo(outcome == HitOutcome.Ricochet
                ? BattleFeedbackKind.Ricochet : BattleFeedbackKind.Blocked));
            Assert.That(feedback[0].Damage, Is.Zero);
            Assert.That(target.Damage.Health, Is.EqualTo(500));
            var result = world.LastArmorResults[0];
            Assert.That(result.Facing, Is.EqualTo(cosine).Within(.01f));
        }

        [Test]
        public void SlitAndHatchCoverTheirUnderlyingPlates()
        {
            var slit = FindMesh("Driver_Visor_Hinge");
            var materials = slit.GetComponent<MeshRenderer>().sharedMaterials;
            var recess = Array.FindIndex(materials, material => material.name == "Recesses");
            Assert.That(recess, Is.GreaterThanOrEqualTo(0));
            var vertices = slit.sharedMesh.vertices;
            var indices = slit.sharedMesh.GetTriangles(recess);
            var bounds = new Bounds(vertices[indices[0]], Vector3.zero);
            foreach (var index in indices) bounds.Encapsulate(vertices[index]);
            var point = slit.transform.TransformPoint(bounds.center);
            var front = target.transform.forward;

            Fire(point + front + target.transform.right * .15f, -front);
            Assert.That(player.LastZone, Is.EqualTo("Щиток мехвода"));
            Assert.That(world.LastArmorResults[0].Contact.Plate.Millimeters, Is.EqualTo(32f));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Fire(point + front, -front);
            Assert.That(player.LastZone, Is.EqualTo("Щиток мехвода"));
            Assert.That(world.LastArmorResults[0].Contact.Plate.Millimeters, Is.EqualTo(32f));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));

            var hatch = FindMesh("Cupola_Lid");
            var center = hatch.transform.TransformPoint(hatch.sharedMesh.bounds.center);
            target.Control(new WeaponCommand(target.transform.position + target.transform.right * 20f), .8f);
            var after = hatch.transform.TransformPoint(hatch.sharedMesh.bounds.center);
            Assert.That(Vector3.Distance(center, after), Is.GreaterThan(.02f));
            Fire(after + .055f * target.transform.right + .02f * front + target.transform.up,
                -target.transform.up);
            Assert.That(player.LastZone, Is.EqualTo("Верхний люк"));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Assert.That(target.Damage.Health, Is.EqualTo(290));
        }

        [TestCase(-.178f, "Driver_Hatch_L")]
        [TestCase(.178f, "Driver_Hatch_R")]
        public void LowerDriverDoorsAreThickerThanTheVisor(float x, string meshName)
        {
            var outward = target.transform.TransformDirection(new Vector3(0f, .919f, .394f).normalized);
            Fire(At(x, 1.064f, 1.232f) + outward, -outward);
            var hit = world.LastArmorResults[0].Contact;
            Assert.That(hit.Surface.Visual.name, Is.EqualTo(meshName));
            Assert.That(hit.Plate.Millimeters, Is.EqualTo(36f));
            AssertTriangleNormal(hit);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Assert.That(target.Damage.Health, Is.EqualTo(430));
        }

        [TestCase(-.178f)]
        [TestCase(.178f)]
        public void LowerDoorsResistGrazingFireAndExposeAWindowFor95Mm(float x)
        {
            var outward = target.transform.TransformDirection(new Vector3(0f, .919f, .394f).normalized);
            var point = At(x, 1.064f, 1.232f);
            Assert.That(world.Trace(point + outward, -outward, 2f, player, out var hit, out var plate), Is.True);
            Assert.That(plate.Label, Is.EqualTo("Нижняя дверца мехвода"));
            var tangent = Vector3.ProjectOnPlane(-target.transform.forward, hit.Normal).normalized;
            Check(.39f, 68f, HitOutcome.Blocked);
            Check(.39f, 95f, HitOutcome.Penetration);
            Check(.36f, 95f, HitOutcome.Blocked);
            Check(.56f, 68f, HitOutcome.Penetration);

            void Check(float facing, float penetration, HitOutcome outcome)
            {
                target.ResetCombat();
                var direction = -facing * hit.Normal + Mathf.Sqrt(1f - facing * facing) * tangent;
                Fire(hit.Point - direction * .02f, direction, penetration: penetration);
                AssertSamePoint(hit, world.LastArmorResults[0].Contact);
                Assert.That(player.LastImpact.Outcome, Is.EqualTo(outcome));
            }
        }

        [Test]
        public void SameDriverShieldPointRespondsToArrivalAngle()
        {
            Assert.That(world.Trace(At(.15f, 1.298f, 2f), -target.transform.forward, 2f, player,
                out var hit, out var plate), Is.True);
            Assert.That(plate.Label, Is.EqualTo("Щиток мехвода"));
            FireAtCosine(hit, .94f);
            var direct = world.LastArmorResults[0];
            AssertSamePoint(hit, direct.Contact);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            FireAtCosine(hit, .40f);
            var oblique = world.LastArmorResults[0];
            AssertSamePoint(hit, oblique.Contact);
            Assert.That(direct.Contact.Plate.Effective(direct.Facing), Is.EqualTo(32f / .94f).Within(.5f));
            Assert.That(oblique.Contact.Plate.Effective(oblique.Facing), Is.EqualTo(80f).Within(.5f));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Blocked));
            Assert.That(target.Damage.Health, Is.EqualTo(430));
        }

        [TestCase(-.39f, false)]
        [TestCase(.39f, true)]
        public void RoundedFrontCheeksHave104Mm(float x, bool rotateTurret)
        {
            var origin = At(x, 1.66f, 2f);
            var direction = -target.transform.forward;
            if (rotateTurret)
            {
                var turret = target.Mount.Turret;
                var rest = turret.rotation;
                target.Control(new WeaponCommand(target.transform.position + target.transform.right * 20f), .8f);
                var turn = turret.rotation * Quaternion.Inverse(rest);
                Assert.That(Quaternion.Angle(rest, turret.rotation), Is.GreaterThan(20f));
                origin = turret.position + turn * (origin - turret.position);
                direction = turn * direction;
            }

            Fire(origin, direction);
            var result = world.LastArmorResults[0];
            Assert.That(result.Contact.Surface.Visual.name, Is.EqualTo("Turret_Girod_Casting"));
            AssertTriangleNormal(result.Contact);
            Assert.That(result.Contact.Plate.Label, Is.EqualTo("Лоб башни"));
            Assert.That(result.Contact.Plate.Millimeters, Is.EqualTo(104f));
            Assert.That(result.Facing, Is.InRange(.49f, .64f));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Blocked));
            // Попадание по нормали отличает лобовую защиту от бортовой даже на скруглении.
            var contact = result.Contact;
            Fire(contact.Point + contact.Normal * .04f, -contact.Normal);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Blocked));
            Assert.That(target.Damage.Health, Is.EqualTo(500));
        }

        [TestCase(-1f)]
        [TestCase(1f)]
        public void TurretSidesPenetrateAt38MmAndRicochetAtGrazingAngles(float side)
        {
            var origin = At(side * 2f, 1.66f, .30f);
            var direction = -side * target.transform.right;
            Assert.That(world.Trace(origin, direction, 2f, player, out var hit, out var plate), Is.True);
            Assert.That(hit.Surface.Visual.name, Is.EqualTo("Turret_Girod_Casting"));
            Assert.That(plate.Millimeters, Is.EqualTo(38f));
            FireAtCosine(hit, .12f);
            var glancing = world.LastArmorResults[0];
            AssertSamePoint(hit, glancing.Contact);
            Assert.That(glancing.Facing, Is.EqualTo(.12f).Within(.01f));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Ricochet));
            Assert.That(target.Damage.Health, Is.EqualTo(500));
            Fire(origin, direction);
            AssertSamePoint(hit, world.LastArmorResults[0].Contact);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Assert.That(target.Damage.Health, Is.EqualTo(430));
        }

        [TestCase(.002f)]
        [TestCase(.02f)]
        public void TrackAndHullResolveExactlyOnce(float step)
        {
            var direction = -target.transform.right;
            var origin = SideOverlap(direction);
            Fire(origin, direction, step);
            Assert.That(target.Damage.Condition(ModuleId.RightTrack), Is.EqualTo(ModuleCondition.Damaged));
            Assert.That(target.Damage.Health, Is.EqualTo(430));
            Assert.That(player.LastImpact.Damage, Is.EqualTo(70));
            Assert.That(feedback, Has.Count.EqualTo(1));
            Assert.That(feedback[0].Kind, Is.EqualTo(BattleFeedbackKind.Damage));
            Assert.That(feedback[0].Damage, Is.EqualTo(70));
            var results = world.LastArmorResults;
            Assert.That(results.Count, Is.EqualTo(2));
            Assert.That(results[0].Impact.Outcome, Is.EqualTo(HitOutcome.ExternalModule));
            Assert.That(results[0].Remaining,
                Is.EqualTo(68f - results[0].Contact.Plate.Effective(results[0].Facing)).Within(.01f));
            Assert.That(results[1].Impact.Outcome, Is.EqualTo(HitOutcome.Penetration));
        }

        [Test]
        public void TrackOnlyPreservesHp()
        {
            Fire(At(2f, .27f, .64f), -target.transform.right);
            Assert.That(target.Damage.Condition(ModuleId.RightTrack), Is.EqualTo(ModuleCondition.Damaged));
            Assert.That(target.Damage.Health, Is.EqualTo(500));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.ExternalModule));
            Assert.That(player.LastImpact.Damage, Is.Zero);
            Assert.That(feedback, Has.Count.EqualTo(1));
            Assert.That(feedback[0].Kind, Is.EqualTo(BattleFeedbackKind.ExternalModule));
            Assert.That(feedback[0].Module, Is.EqualTo(ModuleId.RightTrack));
        }

        [Test]
        public void ResidualPenetrationCanStopAtTheHull()
        {
            var direction = -target.transform.right;
            Fire(SideOverlap(direction), direction, penetration: 43f);
            Assert.That(target.Damage.Condition(ModuleId.RightTrack), Is.EqualTo(ModuleCondition.Damaged));
            Assert.That(target.Damage.Health, Is.EqualTo(500));
            Assert.That(world.LastArmorResults.Count, Is.EqualTo(2));
            var results = world.LastArmorResults;
            Assert.That(results[0].Remaining, Is.LessThan(results[1].Contact.Plate.Effective(results[1].Facing)));
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Blocked));
        }

        [Test]
        public void SelectedSa18RoundChangesOutcomeOnTheSameLayeredPoint()
        {
            var direction = -target.transform.right;
            var origin = SideOverlap(direction);
            Assert.That(player.Weapon.SelectedAmmo.Penetration, Is.EqualTo(68f));
            Fire(origin, direction);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            var hull = world.LastArmorResults[1].Contact;

            Assert.That(player.Weapon.Select(1), Is.True);
            Assert.That(player.Weapon.SelectedAmmo.Penetration, Is.EqualTo(35f));
            Fire(origin, direction);
            var results = world.LastArmorResults;
            Assert.That(results.Count, Is.EqualTo(2));
            Assert.That(results[0].Impact.Outcome, Is.EqualTo(HitOutcome.ExternalModule));
            AssertSamePoint(hull, results[1].Contact);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Blocked));
            Assert.That(target.Damage.Health, Is.EqualTo(430));
        }

        [Test]
        public void MantletAndBarrelAreSeparateZones()
        {
            var front = target.transform.forward;
            Assert.That(world.Trace(At(.103f, 1.63f, 2f), -front, 2f, player, out var hit, out var plate), Is.True);
            Assert.That(hit.Owner, Is.SameAs(target));
            Assert.That(plate.Label, Is.EqualTo("Маска орудия"));
            Assert.That(plate.External, Is.False);
            Fire(hit.Point + front * .03f, -front);
            Assert.That(player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Blocked));
            Assert.That(world.Trace(At(-.033f, 1.694f, 2f), -front, 2f, player, out hit, out plate), Is.True);
            Assert.That(hit.Surface.Visual, Is.SameAs(target.Mount.RecoilSurface));
            Assert.That(plate.Label, Is.EqualTo("Орудие"));
            Assert.That(plate.External, Is.True);
        }

        [Test]
        public void EmptySpaceBesidePlateIsNotArmor()
        {
            Assert.That(world.Trace(At(.48f, 1.34f, 2f), -target.transform.forward, 1.15f, player,
                out var contact, out _), Is.False, contact.Plate?.Label);
        }

        private Vector3 At(float x, float y, float z) => target.transform.TransformPoint(new Vector3(x, y, z));

        private MeshFilter FindMesh(string part) =>
            Array.Find(target.GetComponentsInChildren<MeshFilter>(), mesh => mesh.name == part);

        private static void AssertSamePoint(CombatContact expected, CombatContact actual)
        {
            Assert.That(actual.Surface, Is.SameAs(expected.Surface));
            Assert.That(actual.Plate, Is.SameAs(expected.Plate));
            Assert.That(Vector3.Distance(expected.Point, actual.Point), Is.LessThan(.001f));
        }

        private static void AssertTriangleNormal(CombatContact hit)
        {
            hit.Surface.Read(hit.Triangle, out var a, out var b, out var c);
            var visual = hit.Surface.Visual.transform;
            var geometricNormal = Vector3.Cross(visual.TransformVector(b - a), visual.TransformVector(c - a)).normalized;
            Assert.That(Vector3.Dot(geometricNormal, hit.Normal), Is.GreaterThan(.999f));
        }

        private void FireAtCosine(CombatContact hit, float cosine)
        {
            var tangent = Vector3.Cross(hit.Normal, target.transform.up).normalized;
            var direction = -cosine * hit.Normal + Mathf.Sqrt(1f - cosine * cosine) * tangent;
            Fire(hit.Point - direction * .02f, direction);
        }

        private Vector3 SideOverlap(Vector3 direction)
        {
            // Ищем боковое перекрытие, где горизонтальный луч встречает и ходовую, и корпус под прямым углом.
            for (var height = .49f; height <= .72f; height += .03f)
            for (var z = -.55f; z <= 1.38f; z += .07f)
            {
                var origin = At(2f, height, z);
                if (!world.Trace(origin, direction, 2f, player, out var track, out var outer) ||
                    outer?.Module != ModuleId.RightTrack || ArmorPlate.Facing(direction, track.Normal) < .92f)
                    continue;
                if (!world.Trace(At(.51f, height, z), direction, .30f, player, out var hull, out var inner) ||
                    inner == null || inner.External || ArmorPlate.Facing(direction, hull.Normal) < .80f)
                    continue;
                return origin;
            }
            throw new AssertionException("No clear broadside overlap between right running gear and hull.");
        }

        private void Fire(Vector3 origin, Vector3 direction, float step = .02f, float? penetration = null)
        {
            world.ResetShots();
            var ammo = player.Weapon.SelectedAmmo;
            ammo.Drop = 0f;
            ammo.Penetration = penetration ?? ammo.Penetration;
            world.Launch(player, ammo, origin, direction);
            for (var index = 0; index < Mathf.CeilToInt(ammo.Lifetime / step) + 1 && world.ActiveShells > 0; index++)
                world.Step(step);
            Assert.That(world.ResolvedShots, Is.EqualTo(1));
        }
    }
}
