using System;
using System.Collections.Generic;
using UnityEngine;

namespace Penetration.Combat
{
    public enum VehicleRole { Frontline, Maneuver, AntiTankSupport }
    public enum VehicleMassClass { Light, Medium, Heavy }

    [Serializable]
    public struct MassClassThresholds
    {
        [Min(1f)] public float MediumKg, HeavyKg;

        internal bool IsValid => CombatNumbers.Positive(MediumKg) && CombatNumbers.Positive(HeavyKg) &&
                                 HeavyKg > MediumKg;

        public VehicleMassClass Classify(float kg) => kg < MediumKg ? VehicleMassClass.Light :
            kg < HeavyKg ? VehicleMassClass.Medium : VehicleMassClass.Heavy;
    }

    [CreateAssetMenu(menuName = "Penetration/Combat/Vehicle profile")]
    public sealed class TankCombatProfile : ScriptableObject
    {
        public string Id;
        public string ModelName;
        public WeaponDefinition MainWeapon;
        public VehicleRole Role;
        public MassClassThresholds MassThresholds = new() { MediumKg = 10000f, HeavyKg = 20000f };
        [Min(1f)] public float ViewRange = 120f;
        public Vector3 ViewOrigin = new(0f, 1.95f, .27f);
        [Range(0f, .9f)] public float StationaryConcealment, MovingConcealment, FiringConcealment;
        [Min(0f)] public float ConcealmentRecovery;
        [Min(1)] public int Health = 280;
        public float RepairCooldown = 9f, ExtinguisherCooldown = 15f;
        [Range(0, 1)] public float InteriorMinimumFraction = .4f, MinimumCrewEfficiency = .38f;
        public ModuleSpec[] Modules = Array.Empty<ModuleSpec>();
        public CrewSpec[] Crew = Array.Empty<CrewSpec>();
        public Vector3 TurretDebrisSize = new(.85f, .55f, .85f);
        public float TurretDebrisMass = 520f, TurretLaunchSpeed = 4.5f, TurretSpin = 3f;

        // Оценка наиболее уязвимого участка каждой проекции для выбора стойки ботом.
        public Vector3 TacticalHullArmor = new(49f, 34f, 21f);

        public bool IsValid()
        {
            if (string.IsNullOrWhiteSpace(Id) || Health <= 0 || MainWeapon != null && !MainWeapon.IsValid() ||
                !MassThresholds.IsValid || !CombatNumbers.Positive(ViewRange) ||
                !CombatNumbers.Positive(RepairCooldown) || !CombatNumbers.Positive(ExtinguisherCooldown) ||
                InteriorMinimumFraction is not (>= 0f and <= 1f) || MinimumCrewEfficiency is not (> 0f and <= 1f) ||
                !CombatNumbers.Positive(TurretDebrisSize.x) || !CombatNumbers.Positive(TurretDebrisSize.y) ||
                !CombatNumbers.Positive(TurretDebrisSize.z) || !CombatNumbers.Positive(TurretDebrisMass) ||
                !CombatNumbers.Nonnegative(TurretLaunchSpeed) || !CombatNumbers.Nonnegative(TurretSpin) ||
                Modules == null || Crew == null || !Array.TrueForAll(Crew, member => member != null && member.IsValid))
                return false;
            var ids = new HashSet<ModuleId>();
            foreach (var module in Modules)
                if (module == null || !module.IsValid || !ids.Add(module.Id)) return false;
            return true;
        }
    }
}
