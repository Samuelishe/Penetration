using UnityEngine;

namespace Penetration.Combat
{
    internal readonly struct ShotSpread
    {
        public readonly Vector3 Muzzle, Direction, Center, Right, Up, Normal;
        public readonly float FlightTime, Travel, Radius;

        public ShotSpread(Vector3 muzzle, Vector3 direction, Vector3 aim, Vector3 viewNormal,
            Ammunition ammunition, float angle)
        {
            Muzzle = muzzle;
            Direction = direction;
            Normal = viewNormal.sqrMagnitude > .5f ? viewNormal : direction;
            var velocity = direction * ammunition.Speed;
            if (!ProjectileTrajectory.TryGetPlaneTime(muzzle, velocity, ammunition.Drop, aim, Normal, out var seconds))
            {
                Normal = direction;
                seconds = Mathf.Max(.15f, Vector3.Distance(muzzle, aim)) / ammunition.Speed;
            }

            FlightTime = Mathf.Min(seconds, ammunition.Lifetime);
            Travel = ammunition.Speed * FlightTime;
            Center = muzzle + ProjectileTrajectory.Displacement(velocity, ammunition.Drop, FlightTime);
            Radius = Travel * Mathf.Tan(angle * Mathf.Deg2Rad);
            var basis = Quaternion.LookRotation(Normal);
            Right = basis * Vector3.right;
            Up = basis * Vector3.up;
        }

        public Vector3 Point(Vector2 offset) => Center + Radius * (Right * offset.x + Up * offset.y);

        public Vector3 LaunchDirection(Vector2 offset, Ammunition ammunition)
        {
            var target = Point(offset);
            if (!ProjectileTrajectory.TryGetFlightTime(Muzzle, target, ammunition, out var time) ||
                time > ammunition.Lifetime)
                return Direction;

            var compensation = .5f * ammunition.Drop * time * time;
            return (target - Muzzle + Vector3.up * compensation).normalized;
        }
    }
}
