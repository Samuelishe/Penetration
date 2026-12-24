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
        Traverse
    }

    public enum ModuleCondition
    {
        Sound,
        Damaged,
        Disabled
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
        MuzzleInCover
    }

    public enum AmmunitionAppearance { Solid, HighExplosive }

    [Serializable]
    public struct Ammunition
    {
        public string Id, Label;
        public AmmunitionAppearance Appearance;
        [Min(0)] public int Capacity;
        [Min(1)] public int Damage;
        [Min(0)] public float Penetration;
        [Min(1)] public float Speed;
        [Min(0)] public float Drop;
        [Min(.1f)] public float Lifetime;

        public bool IsValid => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Label) &&
                               Capacity >= 0 && Damage > 0 && CombatNumbers.Positive(Penetration) &&
                               CombatNumbers.Positive(Speed) && CombatNumbers.Nonnegative(Drop) &&
                               CombatNumbers.Positive(Lifetime);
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
            var delta = target - muzzle;
            var speedSquared = ammunition.Speed * ammunition.Speed;
            var term = speedSquared - ammunition.Drop * delta.y;
            var discriminant = term * term - ammunition.Drop * ammunition.Drop * delta.sqrMagnitude;
            if (discriminant < 0f || term <= 0f) return target;
            var secondsSquared = 2f * delta.sqrMagnitude / (term + Mathf.Sqrt(discriminant));
            return target + Vector3.up * (.5f * ammunition.Drop * secondsSquared);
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

        public Impact(HitOutcome outcome, int damage = 0, ModuleId module = ModuleId.None,
            ModuleCondition moduleState = ModuleCondition.Sound, CombatVehicle victim = null)
        {
            Outcome = outcome;
            Damage = damage;
            Module = module;
            ModuleState = moduleState;
            Victim = victim;
        }
    }
}
