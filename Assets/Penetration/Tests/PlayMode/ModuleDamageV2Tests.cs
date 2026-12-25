using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Penetration.Tests
{
    public sealed class ModuleDamageV2Tests
    {
        [UnityTest]
        public IEnumerator ShotsAndCoverQueriesUseActualCarOpenings()
        {
            yield return SceneManager.LoadSceneAsync(DuelMatch.BattleScene);
            yield return null;
            var duel = Object.FindAnyObjectByType<DuelMatch>();
            var world = duel.World;
            var scene = duel.gameObject.scene.GetPhysicsScene();
            var buffer = new RaycastHit[16];
            var foundGap = false;
            var foundSolid = false;
            foreach (var car in Object.FindObjectsByType<CombatCover>(FindObjectsSortMode.None))
            {
                if (!car.name.StartsWith("Motor", System.StringComparison.Ordinal)) continue;
                var proxy = car.GetComponentsInChildren<BoxCollider>().Single();
                var pose = proxy.transform;
                var width = proxy.size.x + .25f;
                var direction = pose.right;
                for (var row = 1; row < 12; row++)
                for (var column = 1; column < 20; column++)
                {
                    var location = proxy.center + new Vector3(-width * .5f,
                        (row / 12f - .5f) * proxy.size.y, (column / 20f - .5f) * proxy.size.z);
                    var start = pose.TransformPoint(location);
                    var end = start + direction * width;
                    var ray = new Ray(start, direction);
                    if (!proxy.Raycast(ray, out _, width)) continue;
                    var hit = world.Trace(start, direction, width, duel.Player, out var contact, out _);
                    if (!hit && !foundGap)
                    {
                        Assert.That(CombatCover.Occludes(scene, start, end, ref buffer), Is.False);
                        var round = duel.Player.Weapon.SelectedAmmo;
                        round.Drop = 0f;
                        round.Lifetime = width / round.Speed;
                        world.ResetShots();
                        world.Launch(duel.Player, round, start, direction);
                        world.Step(.1f);
                        Assert.That(duel.Player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Miss));
                        foundGap = true;
                    }
                    if (hit && contact.Collider is MeshCollider && contact.Transform.IsChildOf(car.transform))
                    {
                        Assert.That(CombatCover.Occludes(scene, start, end, ref buffer), Is.True);
                        foundSolid = true;
                    }
                    if (foundGap && foundSolid) break;
                }
                if (foundGap && foundSolid) break;
            }
            Assert.That(foundGap && foundSolid, Is.True, "The same car geometry must have both openings and cover.");
        }

        [UnityTest]
        public IEnumerator ShellCrossesRunningGearAndHitsInternalVolumesOnce()
        {
            yield return SceneManager.LoadSceneAsync(DuelMatch.RangeScene);
            yield return null;
            var range = Object.FindAnyObjectByType<ProvingGroundRange>();
            var world = range.World;
            var target = range.Targets[0];
            var round = range.Player.Profile.MainWeapon.Slot(0);
            round.Drop = 0f;
            var direction = -target.transform.right;
            var contacts = new List<DamageContact>();
            var crossed = new HashSet<(CombatVehicle, ArmorPlate)>();
            var origin = Vector3.zero;
            var found = false;
            for (var height = .57f; height <= 1.08f && !found; height += .025f)
            for (var z = -.88f; z <= 1.2f && !found; z += .045f)
            {
                origin = target.transform.TransformPoint(new Vector3(2f, height, z));
                if (!world.Trace(origin, direction, 3f, range.Player, out var outer, out var plate) ||
                    outer.Owner != target || plate?.Module != ModuleId.RightTrack) continue;
                var screen = new ArmorResistance(plate.Millimeters, ArmorPlate.Facing(direction, outer.Normal), round.Penetration);
                if (screen.Outcome != HitOutcome.Penetration) continue;
                crossed.Clear();
                crossed.Add((target, plate));
                var inner = default(CombatContact);
                var hasInner = false;
                target.Armor.Trace(new Ray(origin, direction), 3f, crossed, ref inner, ref hasInner);
                if (!hasInner || inner.Plate.External) continue;
                var result = new ArmorResistance(inner.Plate.Millimeters, ArmorPlate.Facing(direction, inner.Normal), screen.Margin);
                if (result.Outcome != HitOutcome.Penetration) continue;
                var remaining = round;
                remaining.Penetration = screen.Margin;
                target.Layout.Collect(inner.Point + direction * .001f, direction, target.Layout.Reach(remaining, result), contacts);
                found = contacts.Any(item => !item.Crew);
            }
            Assert.That(found, Is.True, "No real right-track to hull to component trajectory.");
            world.Launch(range.Player, round, origin, direction);
            world.Step(.04f);
            Assert.That(range.Player.LastImpact.Outcome, Is.EqualTo(HitOutcome.Penetration));
            Assert.That(target.Damage.Health, Is.EqualTo(430));
            Assert.That(target.Damage.Integrity(ModuleId.RightTrack),
                Is.EqualTo(target.Profile.Modules.Single(item => item.Id == ModuleId.RightTrack).Integrity - round.ModuleDamage));
            foreach (var hit in contacts.Where(item => !item.Crew))
            {
                var spec = target.Profile.Modules[hit.Index];
                Assert.That(target.Damage.Integrity(spec.Id), Is.EqualTo(spec.Integrity - round.ModuleDamage), spec.Label);
            }
            Assert.That(world.LastArmorResults.Count, Is.EqualTo(2));
            Assert.That(range.Player.LastImpact.Components, Does.Contain("Правая гусеница"));
        }

        [UnityTest]
        public IEnumerator CrewHitChangesOnlyTheInjuredRole()
        {
            yield return SceneManager.LoadSceneAsync(DuelMatch.RangeScene);
            yield return null;
            var range = Object.FindAnyObjectByType<ProvingGroundRange>();
            var target = range.Targets[0];
            var direction = -target.transform.right;
            var contacts = new List<DamageContact>();
            var origin = Vector3.zero;
            var ap = range.Player.Profile.MainWeapon.Slot(0);
            ap.Drop = 0f;
            var found = false;
            for (var y = .94f; y <= 1.30f && !found; y += .03f)
            for (var z = .46f; z <= .89f && !found; z += .045f)
            {
                origin = target.transform.TransformPoint(new Vector3(2f, y, z));
                if (!range.World.Trace(origin, direction, 2f, range.Player, out var hit, out var plate) ||
                    hit.Owner != target || plate == null || plate.External) continue;
                var resistance = new ArmorResistance(plate.Millimeters, ArmorPlate.Facing(direction, hit.Normal), ap.Penetration);
                if (resistance.Outcome != HitOutcome.Penetration) continue;
                target.Layout.Collect(hit.Point + direction * .001f, direction, target.Layout.Reach(ap, resistance), contacts);
                found = contacts.Any(contact => contact.Crew && contact.Index == 0);
            }
            Assert.That(found, Is.True);
            range.World.Launch(range.Player, ap, origin, direction);
            range.World.Step(.04f);
            Assert.That(target.Damage.CrewIntegrity(0), Is.EqualTo(target.Profile.Crew[0].Integrity - ap.CrewDamage));
            Assert.That(target.Damage.CrewIntegrity(1), Is.EqualTo(target.Profile.Crew[1].Integrity));
            Assert.That(target.DriveFactor(ModuleId.LeftTrack), Is.LessThan(1f));
            Assert.That(target.Damage.CrewEfficiency(CrewRole.Loader), Is.EqualTo(1f));
            Assert.That(target.CanFire, Is.True);
            Assert.That(target.Damage.Health, Is.EqualTo(430));
        }

        [UnityTest]
        public IEnumerator PlayerAndBotCanExtinguishRepairAndResetAfterDetonation()
        {
            yield return SceneManager.LoadSceneAsync(DuelMatch.BattleScene);
            yield return null;
            var duel = Object.FindAnyObjectByType<DuelMatch>();
            var turret = duel.Player.Mount.Turret;
            var original = turret.parent;
            foreach (var actor in new[] { duel.Player, duel.Opponent })
            {
                var modules = actor.Damage;
                var positions = new List<DamageContact>();
                var gun = actor.Profile.Modules.Single(item => item.Id == ModuleId.Gun);
                var localBox = gun.Volumes[0];
                actor.Layout.Collect(actor.Layout.Matrix(localBox).MultiplyPoint3x4(localBox.Center),
                    -actor.transform.forward, 1f, positions);
                Assert.That(positions.Count(item => !item.Crew && actor.Profile.Modules[item.Index].Id == ModuleId.Gun),
                    Is.EqualTo(1), "Overlapping gun hit volumes may only register the gun once.");

                modules.DamageModule(ModuleId.FuelTank, 84f);
                Assert.That(modules.FireRemaining, Is.GreaterThan(0f));
                actor.Advance(1f);
                Assert.That(modules.Health, Is.EqualTo(492));
                Assert.That(actor.Extinguish(), Is.True);
                actor.Advance(1f);
                Assert.That(modules.Health, Is.EqualTo(492));

                modules.DamageModule(ModuleId.LeftTrack, 110f);
                Assert.That(actor.DriveFactor(ModuleId.LeftTrack), Is.Zero);
                Assert.That(actor.Repair(), Is.True);
                Assert.That(actor.DriveFactor(ModuleId.LeftTrack), Is.EqualTo(1f));
                modules.DamageCrew(1, 55f);
                Assert.That(modules.CrewEfficiency(CrewRole.Gunner), Is.LessThan(1f));
                Assert.That(modules.CrewEfficiency(CrewRole.Loader), Is.LessThan(1f));

                for (var index = 0; index < 3; index++) modules.DamageModule(ModuleId.AmmoRack, 34f);
                Assert.That(actor.IsDestroyed, Is.False);
                modules.DamageModule(ModuleId.AmmoRack, 34f);
                Assert.That(modules.Cause, Is.EqualTo(DestructionCause.Ammunition));
                Assert.That(actor.Mount.Turret.parent.GetComponent<Rigidbody>(), Is.Not.Null);
            }
            Assert.That(turret.parent, Is.Not.SameAs(original));
            duel.Restart(42);
            Assert.That(turret.parent, Is.SameAs(original));
            foreach (var actor in new[] { duel.Player, duel.Opponent })
            {
                Assert.That(actor.Damage.Health, Is.EqualTo(500));
                Assert.That(actor.Damage.Cause, Is.EqualTo(DestructionCause.None));
                Assert.That(actor.Damage.RepairRemaining + actor.Damage.ExtinguisherRemaining + actor.Damage.FireRemaining,
                    Is.Zero);
                Assert.That(actor.Damage.CrewIntegrity(1), Is.EqualTo(actor.Profile.Crew[1].Integrity));
                Assert.That(actor.Damage.Integrity(ModuleId.AmmoRack),
                    Is.EqualTo(actor.Profile.Modules.Single(item => item.Id == ModuleId.AmmoRack).Integrity));
            }
        }
    }
}
