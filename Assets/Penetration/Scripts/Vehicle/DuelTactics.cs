using System.Collections.Generic;
using Penetration.Combat;
using UnityEngine;

namespace Penetration.Vehicle
{
    internal enum BotAction { Search, Advance, Attack, ReloadCover, Flank, Retreat }

    internal readonly struct TacticalPlan
    {
        public readonly BotAction Action;
        public readonly Vector3 Point;
        public readonly float Score;

        public TacticalPlan(BotAction action, Vector3 point, float score)
        {
            Action = action;
            Point = point;
            Score = score;
        }
    }

    internal sealed class DuelTactics
    {
        private static readonly float[] Angles =
            { 0f, 22f, -22f, 36f, -36f, 52f, -52f, 75f, -75f, 145f, -145f, 180f };
        private readonly PhysicsScene physics;
        private readonly Vector3[] positions;
        private readonly BotBehaviorProfile profile;
        private readonly System.Random random;
        private readonly List<TacticalPlan> candidates = new();
        private readonly RaycastHit[] hits = new RaycastHit[16];

        public DuelTactics(PhysicsScene physics, Vector3[] positions, BotBehaviorProfile profile, System.Random random)
        {
            this.physics = physics;
            this.positions = positions;
            this.profile = profile;
            this.random = random;
        }

        public bool Choose(CombatVehicle actor, Vector3 from, BattleContact contact, bool known, int search,
            TacticalPlan previous, DuelNavigation navigation, out TacticalPlan plan, out Vector3 next, out int legs,
            Vector3? blockedPoint = null)
        {
            candidates.Clear();
            if (known)
            {
                var enemy = contact.Position;
                var distance = Distance(from, enemy);
                var health = (float)actor.Damage.Health / actor.Damage.Maximum;
                var caution = Mathf.Clamp01((.58f - health) / .58f) * (1.2f - .55f * profile.Aggression);
                var reloading = actor.Weapon.Reload > .18f || !actor.CanFire;
                var peek = enemy + Vector3.ProjectOnPlane(from - enemy, Vector3.up).normalized * 12f;
                var initialAspect = Aspect(from);
                Rate(from);
                foreach (var point in positions) Rate(point);
                Rate(peek);

                void Rate(Vector3 point)
                {
                    point = navigation.Ground(point);
                    var travel = Distance(from, point);
                    var range = Distance(point, enemy);
                    if (range < 4f) return;
                    var hullCovered = Occluded(enemy + Vector3.up * 1.45f, point + Vector3.up * .88f);
                    var canAim = !Occluded(point + Vector3.up * 1.52f, enemy + Vector3.up * 1.02f);
                    var aspect = Aspect(point);
                    var flank = Mathf.Clamp01((initialAspect - aspect) * .9f);
                    var cost = .095f * travel;
                    var fit = 1f - Mathf.Clamp01(Mathf.Abs(range - 23f) / 34f);
                    var advantage = hullCovered ? .65f : 0f;
                    var armor = ArmorValue(enemy - point, actor.PhysicsRotation * Vector3.forward,
                        actor.Profile.TacticalHullArmor);
                    var exposureCost = hullCovered ? 0f : .42f * Mathf.Clamp01((58f - armor) / 35f);
                    if (canAim && range <= profile.EngagementDistance)
                    {
                        var attack = 2.35f + .65f * profile.Aggression + .60f * fit + advantage - caution -
                            (reloading ? 1.35f : 0f) - exposureCost - cost;
                        Add(BotAction.Attack, point, attack, previous);
                        if (aspect <= .48f && flank >= .23f && travel > 3f)
                            Add(BotAction.Flank, point, attack + flank * (1.8f + .7f * profile.Aggression) - .18f,
                                previous);
                    }
                    if (hullCovered)
                    {
                        var wait = .95f + (reloading ? 2.35f : 0f) + 1.35f * caution - cost + advantage;
                        Add(BotAction.ReloadCover, point, wait, previous);
                    }
                    if (range > distance + 3.5f && caution > .05f)
                        Add(BotAction.Retreat, point, .7f + 3.45f * caution + advantage +
                            (reloading ? .7f : 0f) - cost, previous);
                    if (range < distance - 2f && travel > 2f)
                        Add(BotAction.Advance, point, 1.04f + profile.Aggression + fit + advantage - cost, previous);
                }

                float Aspect(Vector3 point) => Vector3.Dot(contact.Forward,
                    Vector3.ProjectOnPlane(point - enemy, Vector3.up).normalized);
            }
            else
            {
                // При отсутствии сведений сектор выбирается по продвижению и расстоянию до позиции.
                for (var offset = 0; offset < positions.Length; offset++)
                {
                    var point = positions[(search + offset) % positions.Length];
                    var distance = Distance(from, point);
                    if (distance < 3f) continue;
                    Add(BotAction.Search, point, 1.5f - .035f * distance - .26f * offset, previous);
                }
            }

            candidates.Sort((first, second) => second.Score.CompareTo(first.Score));
            foreach (var candidate in candidates)
            {
                if (blockedPoint.HasValue && Distance(candidate.Point, blockedPoint.Value) < 2f) continue;
                if (!navigation.TryRoute(from, candidate.Point, out next, out legs)) continue;
                plan = candidate;
                return true;
            }
            plan = new TacticalPlan(BotAction.Search, from, 0f);
            next = from;
            legs = 0;
            return false;
        }

        private void Add(BotAction action, Vector3 point, float score, TacticalPlan previous)
        {
            var persistence = previous.Action == action && Distance(point, previous.Point) < 2.5f ? .26f : 0f;
            var uncertainty = (1f - profile.DecisionQuality) * ((float)random.NextDouble() - .5f);
            candidates.Add(new TacticalPlan(action, point, score + persistence + uncertainty));
        }

        internal bool Occluded(Vector3 from, Vector3 to)
        {
            var segment = to - from;
            if (segment.sqrMagnitude <= .01f) return false;
            var count = physics.Raycast(from, segment.normalized, hits, segment.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (var index = 0; index < count; index++)
                if (hits[index].collider.attachedRigidbody == null)
                    return true;
            return false;
        }

        public static Vector3 HullFacing(Vector3 toward, Vector3 current, Vector3 armor)
        {
            toward = Vector3.ProjectOnPlane(toward, Vector3.up).normalized;
            if (toward.sqrMagnitude < .01f) return current;
            var best = float.NegativeInfinity;
            var heading = toward;
            foreach (var angle in Angles)
            {
                var candidate = Quaternion.AngleAxis(angle, Vector3.up) * toward;
                var score = ArmorValue(toward, candidate, armor) - .035f * Vector3.Angle(current, candidate);
                if (score <= best) continue;
                best = score;
                heading = candidate;
            }
            return heading;
        }

        private static float ArmorValue(Vector3 toward, Vector3 hullForward, Vector3 armor)
        {
            var angle = Vector3.Angle(Vector3.ProjectOnPlane(toward, Vector3.up),
                Vector3.ProjectOnPlane(hullForward, Vector3.up)) * Mathf.Deg2Rad;
            var frontFraction = Mathf.Cos(angle);
            var sideFraction = Mathf.Abs(Mathf.Sin(angle));
            var longitudinalArmor = frontFraction >= 0f ? armor.x : armor.z;
            return Mathf.Min(Effective(longitudinalArmor, Mathf.Abs(frontFraction)), Effective(armor.y, sideFraction));

            static float Effective(float armor, float facing) => facing < .24f ? 115f : armor / facing;
        }

        private static float Distance(Vector3 start, Vector3 end) =>
            Vector3.ProjectOnPlane(start - end, Vector3.up).magnitude;
    }
}
