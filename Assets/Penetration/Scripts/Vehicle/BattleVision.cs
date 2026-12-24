using Penetration.Combat;
using UnityEngine;

namespace Penetration.Vehicle
{
    internal struct BattleContact
    {
        public bool Visible { get; private set; }
        public Vector3 Position { get; private set; }
        public Vector3 Forward { get; private set; }
        private float expires;
        private bool observed;

        public bool Remembers(float now) => observed && now < expires;

        public void Update(bool visible, Vector3 position, Vector3 forward, float now, float memory)
        {
            Visible = visible;
            if (!visible) return;
            observed = true;
            Position = position;
            Forward = forward;
            expires = now + memory;
        }
    }

    internal static class BattleVision
    {
        private static readonly Vector3[] Samples =
        {
            new(0f, 1.65f, .18f), new(0f, 1.02f, .24f),
            new(-.43f, 1.15f, 0f), new(.43f, 1.15f, 0f)
        };

        public static bool CanSee(CombatWorld world, CombatVehicle observer, CombatVehicle target, float range)
        {
            var origin = observer.PhysicsPosition + observer.PhysicsRotation * new Vector3(0f, 1.95f, .27f);
            if ((target.PhysicsPosition - origin).sqrMagnitude > range * range) return false;
            foreach (var offset in Samples)
            {
                var segment = target.PhysicsPosition + target.PhysicsRotation * offset - origin;
                if (!world.Trace(origin, segment.normalized, segment.magnitude, observer, out var hit, out _) ||
                    hit.collider.transform.IsChildOf(target.transform))
                    return true;
            }
            return false;
        }
    }
}
