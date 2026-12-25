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
                Id = "ap", Label = "ББ", Capacity = 2, Damage = 70, ModuleDamage = 34, Penetration = 68,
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
            vehicle.Modules = UnityEditor.AssetDatabase.LoadAssetAtPath<TankCombatProfile>(
                "Assets/Penetration/Data/RenaultFTCombat.asset").Modules;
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
        public void Sa18HighExplosiveUsesItsUpdatedDirectHitBalance()
        {
            var sa18 = UnityEditor.AssetDatabase.LoadAssetAtPath<WeaponDefinition>("Assets/Penetration/Data/SA18.asset");
            Assert.That(sa18, Is.Not.Null);
            var solid = sa18.Slot(0);
            var explosive = sa18.Slot(1);
            Assert.That(solid.Damage, Is.EqualTo(70));
            Assert.That(solid.Penetration, Is.EqualTo(68f));
            Assert.That(explosive.Damage, Is.EqualTo(110));
            Assert.That(explosive.Penetration, Is.EqualTo(35f));

            var state = new VehicleDamageState(vehicle);
            Assert.That(state.Apply(Shot(1, explosive), 36f, 1f, ModuleId.None).Outcome, Is.EqualTo(HitOutcome.Blocked));
            Assert.That(state.Health, Is.EqualTo(vehicle.Health));
            Assert.That(state.Apply(Shot(2, explosive), 35f, 1f, ModuleId.None).Damage, Is.EqualTo(110));
            Assert.That(state.Health, Is.EqualTo(vehicle.Health - 110));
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
            Assert.That(first.TryFire(TestSpread(first), true, false, out var direction), Is.True);
            Assert.That(second.TryFire(TestSpread(second), true, false, out var same), Is.True);
            Assert.That(direction, Is.EqualTo(same));
            var velocity = direction * weapon.Slot(0).Speed;
            Assert.That(ProjectileTrajectory.TryGetPlaneTime(Vector3.zero, velocity, weapon.Slot(0).Drop,
                Vector3.forward * 20f, Vector3.forward, out var time), Is.True);
            var crossing = ProjectileTrajectory.Displacement(velocity, weapon.Slot(0).Drop, time);
            var center = ProjectileTrajectory.Displacement(Vector3.forward * weapon.Slot(0).Speed,
                weapon.Slot(0).Drop, 20f / weapon.Slot(0).Speed);
            Assert.That(Vector3.Distance(crossing, center), Is.LessThanOrEqualTo(20f * Mathf.Tan(before * Mathf.Deg2Rad)));
            Assert.That(first.Spread, Is.GreaterThanOrEqualTo(before));
            first.Aim(4f, 0, 0, 0, 0, false);
            Assert.That(first.Spread, Is.EqualTo(weapon.MinimumSpread));
        }

        [Test]
        public void SlotChangesAndRepeatedClicksCannotBypassLoading()
        {
            var state = new WeaponState(weapon, 42);
            Assert.That(state.Select(2), Is.False);
            Assert.That(state.TryFire(TestSpread(state), false, false, out _), Is.False);
            Assert.That(state.TryFire(TestSpread(state), true, false, out _), Is.True);
            Assert.That(state.Count(0), Is.EqualTo(1));
            Assert.That(state.TryFire(TestSpread(state), true, false, out _), Is.False);
            Assert.That(state.Select(1), Is.True);
            Assert.That(state.Count(1), Is.EqualTo(2));
            Assert.That(state.Select(0), Is.True);
            Assert.That(state.Reload, Is.EqualTo(weapon.ReloadSeconds));
            state.Tick(0);
            Assert.That(state.Reload, Is.EqualTo(weapon.ReloadSeconds));
            state.Tick(weapon.ReloadSeconds);
            Assert.That(state.TryFire(TestSpread(state), true, true, out _), Is.True);
            Assert.That(state.Reload, Is.EqualTo(weapon.ReloadSeconds * weapon.DamagedReloadFactor));
            state.Tick(10f);
            Assert.That(state.TryFire(TestSpread(state), true, false, out _), Is.False);
            state.Reset();
            Assert.That(state.Count(0), Is.EqualTo(2));
            Assert.That(state.Reload, Is.Zero);
        }

        [Test]
        public void CriticalModuleKeepsItsDeadlineAndKitRepairsItImmediately()
        {
            var state = new VehicleDamageState(vehicle);
            state.DamageModule(ModuleId.LeftTrack, 34f);
            state.DamageModule(ModuleId.LeftTrack, 34f);
            Assert.That(state.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Damaged));
            state.DamageModule(ModuleId.LeftTrack, 34f);
            Assert.That(state.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Critical));
            state.Tick(2f);
            var deadline = state.Recovery(ModuleId.LeftTrack);
            state.DamageModule(ModuleId.LeftTrack, 34f);
            Assert.That(state.Recovery(ModuleId.LeftTrack), Is.EqualTo(deadline));
            state.Tick(deadline);
            Assert.That(state.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Damaged));
            state.DamageModule(ModuleId.LeftTrack, 100f);
            Assert.That(state.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Damaged));
            state.Tick(3f);
            state.DamageModule(ModuleId.LeftTrack, 100f);
            Assert.That(state.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Critical));
            Assert.That(state.Repair(), Is.True);
            Assert.That(state.Condition(ModuleId.LeftTrack), Is.EqualTo(ModuleCondition.Sound));
            state.DamageModule(ModuleId.Gun, 34f);
            Assert.That(state.Repair(), Is.False);
            state.Tick(vehicle.RepairCooldown);
            Assert.That(state.Repair(), Is.True);
            Assert.That(state.Condition(ModuleId.Gun), Is.EqualTo(ModuleCondition.Sound));
        }

        [Test]
        public void FireHasABoundedDurationAndCannotBeRefreshed()
        {
            var state = new VehicleDamageState(vehicle);
            state.DamageModule(ModuleId.Engine, 100f);
            state.Tick(2f);
            var time = state.FireRemaining;
            state.DamageModule(ModuleId.Engine, 30f);
            state.DamageModule(ModuleId.FuelTank, 100f);
            Assert.That(state.FireRemaining, Is.EqualTo(time));
            state.Tick(30f);
            Assert.That(state.FireRemaining, Is.Zero);
            Assert.That(state.Health, Is.EqualTo(vehicle.Health - 35));
            state.Tick(30f);
            Assert.That(state.Health, Is.EqualTo(vehicle.Health - 35));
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

        private static ShotSpread TestSpread(WeaponState state) =>
            new(Vector3.zero, Vector3.forward, Vector3.forward * 20f, Vector3.forward, state.SelectedAmmo, state.Spread);

        private static Shot Shot(int number, Ammunition ammo) => new(number, ammo, Vector3.zero, Vector3.forward);
    }
}
