using NUnit.Framework;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEngine;

namespace Penetration.Tests
{
    public sealed class CombatRulesTests
    {
        private WeaponDefinition weapon;
        private TankCombatProfile vehicle;
        private Ammunition ap, he;

        [SetUp]
        public void SetUp()
        {
            ap = new Ammunition
            {
                Id = "ap", Label = "ББ", Capacity = 2, Damage = 70, Penetration = 68,
                Speed = 126, Drop = 6, Lifetime = 2.3f
            };
            he = ap;
            he.Id = "he";
            he.Label = "ОФ";
            he.Damage = 90;
            he.Penetration = 25;
            weapon = ScriptableObject.CreateInstance<WeaponDefinition>();
            weapon.Id = "test";
            weapon.SetSlots(ap, he);
            vehicle = ScriptableObject.CreateInstance<TankCombatProfile>();
            vehicle.Id = "test";
            vehicle.MainWeapon = weapon;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(vehicle);
            Object.DestroyImmediate(weapon);
        }

        [TestCase(.14f, 20f, HitOutcome.Ricochet)]
        [TestCase(.67f, 50f, HitOutcome.Blocked)]
        [TestCase(1f, 68f, HitOutcome.Penetration)]
        public void ArmorResolutionUsesIncidenceAndProtection(float facing, float armor, HitOutcome expected)
        {
            var state = new VehicleDamageState(vehicle);
            var hit = state.Apply(Shot(1, ap), armor, facing, ModuleId.Traverse);
            Assert.That(hit.Outcome, Is.EqualTo(expected));
            Assert.That(state.Health, Is.EqualTo(vehicle.Health - (expected == HitOutcome.Penetration ? ap.Damage : 0)));
        }

        [Test]
        public void HealthClampsAndRepeatedShotOrDestructionIsConsumedOnce()
        {
            vehicle.Health = 105;
            var state = new VehicleDamageState(vehicle);
            var deaths = 0;
            state.Destroyed += () => deaths++;
            Assert.That(state.Apply(Shot(1, ap), 10, 1, ModuleId.Engine).Damage, Is.EqualTo(70));
            Assert.That(state.Apply(Shot(1, ap), 10, 1, ModuleId.Engine).Damage, Is.Zero);
            Assert.That(state.Condition(ModuleId.Engine), Is.EqualTo(ModuleCondition.Damaged));
            Assert.That(state.Health, Is.EqualTo(35));
            Assert.That(state.Apply(Shot(2, ap), 10, 1, ModuleId.Engine).Damage, Is.EqualTo(35));
            Assert.That(state.Apply(Shot(3, ap), 10, 1, ModuleId.Engine).Damage, Is.Zero);
            Assert.That(deaths, Is.EqualTo(1));
            Assert.That(state.Repair(), Is.False);
            state.Reset();
            Assert.That(state.Health, Is.EqualTo(105));
        }

        [Test]
        public void AimRecoversAndSeededShotsStayInsideDisplayedCone()
        {
            var first = new WeaponState(weapon, 34);
            var second = new WeaponState(weapon, 34);
            first.Aim(.02f, 3f, 1f, 38f, 24f, true);
            second.Aim(.02f, 3f, 1f, 38f, 24f, true);
            var before = first.Spread;
            Assert.That(before, Is.InRange(weapon.MinimumSpread * 2, weapon.MaximumSpread));
            Assert.That(first.TryFire(Vector3.forward, true, false, out var direction), Is.True);
            Assert.That(second.TryFire(Vector3.forward, true, false, out var same), Is.True);
            Assert.That(direction, Is.EqualTo(same));
            Assert.That(Vector3.Angle(Vector3.forward, direction), Is.LessThanOrEqualTo(before + .005f));
            Assert.That(first.Spread, Is.GreaterThanOrEqualTo(before));
            first.Aim(4f, 0, 0, 0, 0, false);
            Assert.That(first.Spread, Is.EqualTo(weapon.MinimumSpread));
        }

        [Test]
        public void SlotChangesAndRepeatedClicksCannotBypassLoading()
        {
            var state = new WeaponState(weapon, 42);
            Assert.That(state.Select(2), Is.False);
            Assert.That(state.TryFire(Vector3.forward, false, false, out _), Is.False);
            Assert.That(state.TryFire(Vector3.forward, true, false, out _), Is.True);
            Assert.That(state.Count(0), Is.EqualTo(1));
            Assert.That(state.TryFire(Vector3.forward, true, false, out _), Is.False);
            Assert.That(state.Select(1), Is.True);
            Assert.That(state.Count(1), Is.EqualTo(2));
            Assert.That(state.Select(0), Is.True);
            Assert.That(state.Reload, Is.EqualTo(weapon.ReloadSeconds));
            state.Tick(0);
            Assert.That(state.Reload, Is.EqualTo(weapon.ReloadSeconds));
            state.Tick(weapon.ReloadSeconds);
            Assert.That(state.TryFire(Vector3.forward, true, true, out _), Is.True);
            Assert.That(state.Reload, Is.EqualTo(weapon.ReloadSeconds * weapon.DamagedReloadFactor));
            state.Tick(10f);
            Assert.That(state.TryFire(Vector3.forward, true, false, out _), Is.False);
            state.Reset();
            Assert.That(state.Count(0), Is.EqualTo(2));
            Assert.That(state.Reload, Is.Zero);
        }

        [Test]
        public void DisabledModuleRestartsItsTimerAndKitRepairsOnlyDamagedModules()
        {
            var state = new VehicleDamageState(vehicle);
            state.DamageModule(ModuleId.LeftTrack);
            state.DamageModule(ModuleId.LeftTrack);
            state.Tick(vehicle.AutomaticRepair - .1f);
            Assert.That(state.Repair(), Is.False);
            Assert.That(state.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Disabled));
            state.DamageModule(ModuleId.LeftTrack);
            Assert.That(state.Recovery(ModuleId.LeftTrack), Is.EqualTo(vehicle.AutomaticRepair));
            state.Tick(vehicle.AutomaticRepair);
            Assert.That(state.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Damaged));
            Assert.That(state.Repair(), Is.True);
            Assert.That(state.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Sound));
            state.DamageModule(ModuleId.Gun);
            Assert.That(state.Repair(), Is.False);
            state.Tick(vehicle.RepairCooldown);
            Assert.That(state.Repair(), Is.True);
            Assert.That(state.Condition(ModuleId.Gun), Is.EqualTo(ModuleCondition.Sound));
        }

        [Test]
        public void ConfigurationRejectsDuplicateIdsImpossibleSlotsAndNonFiniteData()
        {
            Assert.That(vehicle.IsValid(), Is.True);
            weapon.SetSlots(ap, ap);
            Assert.That(weapon.IsValid(), Is.False);
            weapon.SetSlots();
            Assert.That(weapon.IsValid(), Is.False);
            weapon.SetSlots(ap, he, ap, he);
            Assert.That(weapon.IsValid(), Is.False);
            weapon.SetSlots(ap);
            Assert.That(weapon.IsValid(), Is.True);
            weapon.Recovery = float.PositiveInfinity;
            Assert.That(vehicle.IsValid(), Is.False);
        }

        [Test]
        public void CaptureOrPauseRequiresAReleaseBeforeARealPress()
        {
            var gate = new FireInterlock();
            Assert.That(gate.Update(true, true), Is.False);
            Assert.That(gate.Update(false, false), Is.False);
            Assert.That(gate.Update(true, true), Is.True);
            gate.Disarm();
            Assert.That(gate.Update(true, false), Is.False);
            Assert.That(gate.Update(false, false), Is.False);
            Assert.That(gate.Update(true, true), Is.True);
        }

        private static Shot Shot(int number, Ammunition ammo) => new(number, ammo, Vector3.zero, Vector3.forward);
    }
}
