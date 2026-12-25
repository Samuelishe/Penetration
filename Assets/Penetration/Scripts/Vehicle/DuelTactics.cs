using System.Collections.Generic;
using Penetration.Combat;
using UnityEngine;

namespace Penetration.Vehicle
{
    internal enum BotAction
    {
        Search,
        Advance,
        Attack,
        ReloadCover,
        Flank,
        Retreat,
        Hold,
        Armor
    }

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
        private readonly int decisionSeed;
        private readonly List<TacticalPlan> candidates = new();
        private RaycastHit[] hits = new RaycastHit[16];

        public DuelTactics(PhysicsScene physics, Vector3[] positions, BotBehaviorProfile profile, System.Random random)
        {
            this.physics = physics;
            this.positions = positions;
            this.profile = profile;
            decisionSeed = random.Next();
        }

        public bool Choose(CombatVehicle actor, Vector3 from, BattleContact contact, bool known, int search,
            TacticalPlan previous, DuelNavigation navigation, out TacticalPlan plan, out Vector3 next, out int legs,
            Vector3? blockedPoint = null, bool canRetreat = true, bool underFire = false,
            float relocationPressure = 0f, IReadOnlyCollection<Vector3> explored = null)
        {
            candidates.Clear();
            if (known)
            {
                var enemy = contact.Position;
                var distance = Distance(from, enemy);
                var health = (float)actor.Damage.Health / actor.Damage.Maximum;
                var caution = Mathf.Clamp01((.58f - health) / .58f) * (1.2f - .55f * profile.Aggression);
                var reload = actor.MainReload;
                var reloading = reload > .50f || !actor.CanFire;
                var support = actor.Role == VehicleRole.AntiTankSupport;
                var facing = Vector3.ProjectOnPlane(from - enemy, Vector3.up).normalized;
                var peek = enemy + facing * 21f;
                var initialAspect = Aspect(from);
                Rate(from);
                foreach (var point in positions) Rate(point);
                Rate(peek);
                // Короткие выходы под углом дополняют точки на дорогах и во дворах.
                if (relocationPressure > .2f && distance < profile.EngagementDistance)
                {
                    Rate(from + Quaternion.AngleAxis(66f, Vector3.up) * facing * 9f);
                    Rate(from + Quaternion.AngleAxis(-66f, Vector3.up) * facing * 9f);
                }

                void Rate(Vector3 point)
                {
                    point = navigation.Ground(point);
                    var travel = Distance(from, point);
                    var range = Distance(point, enemy);
                    if (range < 4f) return;
                    var hullCovered = Occluded(enemy + Vector3.up * 1.45f, point + Vector3.up * .88f);
                    var firingPoint = point + Vector3.up * 1.52f;
                    var up = navigation.SurfaceUp(point);
                    var canAim = CanAimAt(enemy + Vector3.up * 1.02f) || CanAimAt(enemy + Vector3.up * 1.53f);

                    bool CanAimAt(Vector3 target) => actor.Installations.Count > 1
                        ? GunPosition(actor, point, target, actor.PhysicsRotation * Vector3.forward, up, out _)
                        : !Occluded(firingPoint, target) &&
                                                     DuelGunner.FitsElevation(ProjectileTrajectory.Elevate(firingPoint,
                                                             target,
                                                             actor.Weapon.SelectedAmmo) - firingPoint, up,
                                                         actor.Profile.MainWeapon);

                    var aspect = Aspect(point);
                    var flank = Mathf.Clamp01((initialAspect - aspect) * .9f);
                    var cost = .081f * travel;
                    var stationary = travel < 2.5f;
                    var pressure = relocationPressure *
                                   (stationary ? -1.22f : .48f * Mathf.Clamp01((15f - travel) / 10f));
                    var fit = 1f - Mathf.Clamp01(Mathf.Abs(range - (support ? 37f : 23f)) / 34f);
                    var advantage = hullCovered ? support ? 1.1f : .65f : 0f;
                    var armor = ArmorValue(enemy - point, actor.PhysicsRotation * Vector3.forward,
                        actor.Profile.TacticalHullArmor);
                    var exposureCost = hullCovered ? 0f : .42f * Mathf.Clamp01((58f - armor) / 35f);
                    if (canAim && range <= profile.EngagementDistance * (support ? 1.35f : 1f))
                    {
                        var attack = 2.50f + .85f * profile.Aggression + .69f * fit + advantage - caution -
                            (reloading ? .9f : 0f) - exposureCost - cost + pressure;
                        Add(travel < 1.5f ? BotAction.Hold : BotAction.Attack, point,
                            attack + (hullCovered && travel < 1.5f ? .42f : 0f), previous);
                        if (!support && !hullCovered && health > .60f && range is > 7f and < 25f && !reloading &&
                            armor >= 48f && travel < 5f)
                            Add(BotAction.Armor, point, attack + (underFire ? .48f : .14f) +
                                                        .32f * profile.Aggression, previous);
                        if (aspect <= .62f && flank >= .19f && travel > 3f)
                            Add(BotAction.Flank, point, attack + flank * (2.05f + .9f * profile.Aggression) - .13f,
                                previous);
                    }

                    var meaningfulCover = !actor.CanFire && travel < 7f ||
                                          reload > .65f && (travel < 1.5f || underFire && travel / 1.6f < reload + 1f);
                    if (hullCovered && meaningfulCover)
                    {
                        var wait = 1.62f + Mathf.Min(1.75f, reload) + 1.15f * caution - cost + advantage;
                        Add(BotAction.ReloadCover, point, wait, previous);
                    }

                    if (canRetreat && range > distance + 3.5f && caution > .05f)
                        Add(BotAction.Retreat, point, .7f + 3.45f * caution + advantage +
                            (reloading ? .7f : 0f) - cost, previous);
                    if (range < distance - 2f && travel > 2f && (!support || range > 17f))
                    {
                        var gain = Mathf.Clamp01((distance - range) / 15f);
                        Add(BotAction.Advance, point, 1.13f + profile.Aggression + fit + gain * .80f + pressure
                            + advantage * .55f - cost, previous);
                    }
                }

                float Aspect(Vector3 point) => Vector3.Dot(contact.Forward,
                    Vector3.ProjectOnPlane(point - enemy, Vector3.up).normalized);
            }

            for (var offset = 0; offset < positions.Length; offset++)
            {
                var point = positions[(search + offset) % positions.Length];
                var distance = Distance(from, point);
                if (distance < 4.5f) continue;
                var revisit = 0f;
                if (explored != null)
                {
                    foreach (var visited in explored)
                        if (Distance(point, visited) < 6f)
                            revisit = 1.15f;
                }

                var towardContact = known
                    ? Mathf.Clamp((Distance(from, contact.Position) -
                                   Distance(point, contact.Position)) * .035f, -.45f, .45f)
                    : 0f;
                var baseline = known ? .8f : 1.5f;
                Add(BotAction.Search, point, baseline + towardContact - .039f * distance - .014f * offset - revisit,
                    previous);
            }

            candidates.Sort((first, second) => second.Score.CompareTo(first.Score));
            var best = float.NegativeInfinity;
            plan = new TacticalPlan(BotAction.Search, from, 0f);
            next = from;
            legs = 0;
            foreach (var candidate in candidates)
            {
                if (candidate.Score <= best) break;
                if (blockedPoint.HasValue && Distance(candidate.Point, blockedPoint.Value) < 2f) continue;
                if (!navigation.TryRoute(from, candidate.Point, out var waypoint, out var count)) continue;
                var score = candidate.Score - .21f * (count - 1);
                if (score <= best) continue;
                best = score;
                plan = candidate;
                next = waypoint;
                legs = count;
            }

            return legs > 0;
        }

        private void Add(BotAction action, Vector3 point, float score, TacticalPlan previous)
        {
            var persistence = previous.Action == action && Distance(point, previous.Point) < 2.5f ? .26f : 0f;
            var tile = unchecked(Mathf.RoundToInt(point.x * .4f) * 73856093 ^
                                 Mathf.RoundToInt(point.z * .4f) * 19349663 ^ decisionSeed);
            var sample = (unchecked((uint)(tile ^ (tile >> 14)) * 1664525u) >> 16) / 65535f;
            var uncertainty = (1f - profile.DecisionQuality) * (sample - .5f);
            candidates.Add(new TacticalPlan(action, point, score + persistence + uncertainty));
        }

        internal bool Occluded(Vector3 from, Vector3 to) => CombatCover.Occludes(physics, from, to, ref hits);

        internal Vector3 FiringHeading(CombatVehicle actor, Vector3 from, Vector3 target, Vector3 current)
        {
            if (actor.Installations.Count <= 1) return HullFacing(target - from, current, actor.Profile.TacticalHullArmor);
            return GunPosition(actor, from, target + Vector3.up * 1.22f, current, Vector3.up, out var heading)
                ? heading : current;
        }

        private bool GunPosition(CombatVehicle actor, Vector3 from, Vector3 target, Vector3 current, Vector3 up,
            out Vector3 heading)
        {
            heading = current;
            var toward = Vector3.ProjectOnPlane(target - from, up).normalized;
            var best = float.PositiveInfinity;
            var inverse = Quaternion.Inverse(actor.transform.rotation);
            foreach (var gun in actor.Installations)
            {
                if (gun.Group != ArmamentGroup.Main || !actor.CanOperate(gun) || gun.State.Remaining <= 0) continue;
                var neutral = inverse * gun.NeutralDirection;
                var neutralOffset = Vector3.SignedAngle(Vector3.forward, neutral, Vector3.up);
                // Часть хода поворота оставляем в запасе по обе стороны от цели.
                foreach (var angle in FiringOffsets)
                {
                    if (angle < gun.Definition.MinimumYaw + 3f || angle > gun.Definition.MaximumYaw - 3f) continue;
                    var forward = Quaternion.AngleAxis(-neutralOffset - angle, up) * toward;
                    var pose = Quaternion.LookRotation(forward, up);
                    var origin = from + pose * actor.transform.InverseTransformPoint(gun.Turret.position);
                    var delta = ProjectileTrajectory.Elevate(origin, target, gun.State.SelectedAmmo) - origin;
                    if (!DuelGunner.FitsElevation(delta, up, gun.Definition) || Occluded(origin, target)) continue;
                    var cost = Vector3.Angle(current, forward) + gun.State.Reload * 3f +
                               .08f * Mathf.Abs(angle) - .18f * ArmorValue(toward, forward, actor.Profile.TacticalHullArmor);
                    if (cost >= best) continue;
                    heading = forward;
                    best = cost;
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        private static readonly float[] FiringOffsets = { -30f, -15f, 0f, 15f, 30f };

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
