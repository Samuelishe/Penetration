using System;
using UnityEngine;

namespace Penetration.Combat
{
    public enum ModuleId
    {
        None,
        Engine,
        LeftTrack,
        RightTrack,
        Gun,
        Traverse,
        FuelTank,
        AmmoRack,
        SecondaryGun,
        SecondaryTraverse,
        SecondaryAmmoRack
    }

    public enum ModuleCondition
    {
        Sound,
        Damaged,
        Critical
    }

    public enum HitOutcome
    {
        Miss,
        Terrain,
        Blocked,
        Ricochet,
        Penetration,
        Destroyed,
        OwnObstruction,
        MuzzleInCover,
        ExternalModule
    }

    public enum AmmunitionAppearance
    {
        Solid,
        HighExplosive
    }

    [Serializable]
    public struct Ammunition
    {
        public string Id, Label;
        public AmmunitionAppearance Appearance;
        [Min(0)] public int Capacity;
        [Min(1)] public int Damage;
        [Min(0)] public float ModuleDamage, CrewDamage, InteriorReach;
        [Min(0)] public float Penetration;
        [Min(1)] public float Speed;
        [Min(0)] public float Drop;
        [Min(.1f)] public float Lifetime;

        public bool IsValid => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Label) &&
                               Capacity >= 0 && Damage > 0 && CombatNumbers.Positive(Penetration) &&
                               CombatNumbers.Positive(Speed) && CombatNumbers.Nonnegative(Drop) &&
                               CombatNumbers.Positive(Lifetime) && CombatNumbers.Nonnegative(ModuleDamage) &&
                               CombatNumbers.Nonnegative(CrewDamage) && CombatNumbers.Nonnegative(InteriorReach);
    }

    internal static class CombatNumbers
    {
        public static bool Positive(float number) => float.IsFinite(number) && number > 0f;
        public static bool Nonnegative(float number) => float.IsFinite(number) && number >= 0f;
    }

    internal static class ProjectileTrajectory
    {
        public static Vector3 Displacement(Vector3 velocity, float drop, float seconds) =>
            velocity * seconds + Vector3.down * (.5f * drop * seconds * seconds);

        public static Vector3 Elevate(Vector3 muzzle, Vector3 target, Ammunition ammunition)
        {
            return TryGetFlightTime(muzzle, target, ammunition, out var seconds)
                ? target + Vector3.up * (.5f * ammunition.Drop * seconds * seconds)
                : target;
        }

        internal static bool TryGetFlightTime(Vector3 muzzle, Vector3 target, Ammunition ammunition, out float seconds)
        {
            var delta = target - muzzle;
            var speedSquared = ammunition.Speed * ammunition.Speed;
            var term = speedSquared - ammunition.Drop * delta.y;
            var discriminant = term * term - ammunition.Drop * ammunition.Drop * delta.sqrMagnitude;
            seconds = discriminant >= 0f && term > 0f
                ? Mathf.Sqrt(2f * delta.sqrMagnitude / (term + Mathf.Sqrt(discriminant)))
                : 0f;
            return seconds > 0f;
        }

        internal static bool TryGetPlaneTime(Vector3 origin, Vector3 velocity, float drop, Vector3 point,
            Vector3 normal, out float seconds)
        {
            var distance = Vector3.Dot(point - origin, normal);
            var speed = Vector3.Dot(velocity, normal);
            var acceleration = -drop * normal.y;
            var discriminant = speed * speed + 2f * acceleration * distance;
            seconds = distance > 0f && speed > 0f && discriminant >= 0f
                ? 2f * distance / (speed + Mathf.Sqrt(discriminant))
                : 0f;
            return seconds > 0f;
        }
    }

    public readonly struct WeaponCommand
    {
        public readonly Vector3 AimPoint;
        public readonly bool Fire;
        public readonly int SelectSlot;

        public WeaponCommand(Vector3 aimPoint, bool fire = false, int selectSlot = -1)
        {
            AimPoint = aimPoint;
            Fire = fire;
            SelectSlot = selectSlot;
        }
    }

    public readonly struct Shot
    {
        public readonly int Id;
        public readonly Ammunition Ammunition;
        public readonly Vector3 Position, Direction;

        public Shot(int id, Ammunition ammunition, Vector3 position, Vector3 direction)
        {
            Id = id;
            Ammunition = ammunition;
            Position = position;
            Direction = direction;
        }
    }

    public readonly struct Impact
    {
        public readonly HitOutcome Outcome;
        public readonly int Damage;
        public readonly ModuleId Module;
        public readonly ModuleCondition ModuleState;
        public readonly CombatVehicle Victim;
        public readonly DestructionCause Cause;
        public readonly string Ammunition, Armor, Components;

        public Impact(HitOutcome outcome, int damage = 0, ModuleId module = ModuleId.None,
            ModuleCondition moduleState = ModuleCondition.Sound, CombatVehicle victim = null,
            string ammunition = null, string armor = null, string components = null,
            DestructionCause cause = DestructionCause.None)
        {
            Outcome = outcome;
            Damage = damage;
            Module = module;
            ModuleState = moduleState;
            Victim = victim;
            Ammunition = ammunition;
            Armor = armor;
            Components = components;
            Cause = cause;
        }

        internal Impact Describe(CombatVehicle victim, string ammunition, string armor, string components = null) =>
            new(Outcome, Damage, Module, ModuleState, victim, ammunition, armor, components ?? Components, Cause);
    }

    internal enum BattleFeedbackKind { Damage, Blocked, Ricochet, ExternalModule, Fire, Detonation }

    internal readonly struct BattleFeedback
    {
        internal readonly CombatVehicle Vehicle;
        internal readonly BattleFeedbackKind Kind;
        internal readonly int Damage;
        internal readonly ModuleId Module;

        internal BattleFeedback(CombatVehicle vehicle, BattleFeedbackKind kind, int damage = 0,
            ModuleId module = ModuleId.None)
        {
            Vehicle = vehicle;
            Kind = kind;
            Damage = damage;
            Module = module;
        }
    }
}
