using System.Collections.Generic;
using Penetration.Combat;
using UnityEngine;

namespace Penetration.Vehicle
{
    internal enum BotState
    {
        Search,
        Pursuit,
        Engage,
        Recover
    }

    // Противник доступен только как снимок засвета, переданный в Tick.
    internal sealed class DuelBot
    {
        private readonly CombatVehicle actor;
        private readonly TrackedVehicle tracks;
        private readonly BotBehaviorProfile profile;
        private readonly DuelNavigation navigation;
        private readonly DuelTactics tactics;
        private readonly DuelGunner gunner;
        private readonly int positionCount;
        private readonly List<Vector3> route = new();
        private readonly Queue<Vector3> explored = new();
        private TacticalPlan plan;
        private Vector3 waypoint, progressForward, blockedPoint, occupationOrigin, plannedContact;
        private float untilPlan, progressTime, recovery, occupiedTime, blockedAttackTime;
        private float avoidUntil, committedUntil, completedAt, bestDistance;
        private float retreatUntil, combatPressure;
        private int lastHealth;
        private int patrolIndex, reverseSide, routeIndex;
        private bool hasRoute, arrived, reversing, plannedHasContact;

        public BotState State { get; private set; }
        public int RouteLegs { get; private set; }
        public int Recoveries { get; private set; }
        public Vector3? AimPoint => gunner.AimPoint;
        public TrackCommand Command { get; private set; }
        public TacticalPlan Plan => plan;
        internal int PlanChanges { get; private set; }

        public DuelBot(CombatVehicle actor, BotBehaviorProfile profile, PhysicsScene physics,
            Vector3[] positions, Terrain terrain, Transform[] passages, int seed)
        {
            this.actor = actor;
            tracks = actor.GetComponent<TrackedVehicle>();
            this.profile = profile;
            var random = new System.Random(seed);
            gunner = new DuelGunner(actor, profile, new System.Random(seed ^ 0x483a01));
            navigation = new DuelNavigation(physics, positions, terrain, passages,
                actor.Installations.Count > 1 ? tracks.Profile.HalfTrackGauge + .68f : 1.43f);
            tactics = new DuelTactics(physics, positions, profile, random);
            positionCount = positions.Length;
            patrolIndex = random.Next(Mathf.Min(4, positionCount));
            lastHealth = actor.Damage.Health;
            bestDistance = float.PositiveInfinity;
            occupationOrigin = tracks.Body.position;
            ResetProgress(actor.transform.forward);
        }

        public void Tick(BattleContact contact, float now, float dt)
        {
            if (actor.IsDestroyed)
            {
                Stop();
                return;
            }

            var position = tracks.Body.position;
            var forward = tracks.Body.rotation * Vector3.forward;
            var known = contact.Visible || contact.Remembers(now);
            combatPressure = lastHealth > actor.Damage.Health ? 5f : Mathf.Max(0f, combatPressure - dt);
            lastHealth = actor.Damage.Health;
            gunner.Tick(contact, known, dt);
            if (!Near(position, occupationOrigin, 5f))
            {
                occupationOrigin = position;
                occupiedTime = 0f;
            }

            if (known) occupiedTime += dt;
            else occupiedTime = 0f;

            if (recovery > 0f)
            {
                State = BotState.Recover;
                recovery -= dt;
                Drive(TrackCommand.Mix(-.76f, reverseSide * .29f));
            }
            else
            {
                Navigate(contact, known, gunner.HasShotLane, position, forward, now, dt);
            }

            if (actor.Damage.FireRemaining > 0f) actor.Extinguish();
            foreach (var module in actor.Profile.Modules)
            {
                if (actor.Damage.Condition(module.Id) == ModuleCondition.Sound) continue;
                actor.Repair();
                break;
            }
        }

        private void Navigate(BattleContact contact, bool known, bool aimLane, Vector3 position, Vector3 forward,
            float now, float dt)
        {
            untilPlan -= dt;
            var inPosition = Near(position, plan.Point, arrived ? 2.4f : 1.55f);
            if (hasRoute && inPosition && !arrived)
            {
                arrived = true;
                completedAt = now;
                if (plan.Action == BotAction.Retreat) retreatUntil = now + 11f;
            }

            var travelComplete = arrived && inPosition;
            var searchContact = contact.Visible && !plannedHasContact && plan.Action == BotAction.Search;
            var targetExpired = !known && plan.Action != BotAction.Search;
            blockedAttackTime = travelComplete && IsAttack(plan.Action) && known && !aimLane
                ? blockedAttackTime + dt
                : 0f;
            var blockedAttack = blockedAttackTime > 2.1f;
            var targetMoved = contact.Visible && now >= committedUntil &&
                              !Near(contact.Position, plannedContact, 6f);
            var readyInCover = travelComplete && plan.Action == BotAction.ReloadCover &&
                               (actor.MainLoaded && now - completedAt > .72f ||
                                now - completedAt > (actor.Role == VehicleRole.AntiTankSupport ? 6f : 4.5f));
            var travelWasInterrupted = !hasRoute || searchContact || targetExpired || targetMoved;
            var review = travelComplete && (plan.Action is BotAction.Search or BotAction.Advance or BotAction.Retreat ||
                                            blockedAttack || readyInCover || IsAttack(plan.Action) && aimLane &&
                                            (now - completedAt > 3.2f ||
                                             combatPressure > 0f && actor.MainReload > 1.2f));
            if (untilPlan <= 0f && (travelWasInterrupted || now >= committedUntil && review))
            {
                var oldPlan = plan;
                if (travelComplete && oldPlan.Action == BotAction.Search)
                {
                    patrolIndex = (patrolIndex + 1) % positionCount;
                    RememberSector(oldPlan.Point);
                    blockedPoint = oldPlan.Point;
                    avoidUntil = now + 10f;
                }

                if (blockedAttack)
                {
                    blockedPoint = oldPlan.Point;
                    avoidUntil = now + 9f;
                    blockedAttackTime = 0f;
                }

                hasRoute = tactics.Choose(actor, position, contact, known, patrolIndex, oldPlan, navigation,
                    out plan, out _, out _, now < avoidUntil ? blockedPoint : null,
                    retreatUntil <= now, combatPressure > 0f, Mathf.InverseLerp(4.5f, 12f, occupiedTime), explored);
                untilPlan = profile.DecisionInterval;
                plannedContact = contact.Position;
                plannedHasContact = known;
                var newOrder = oldPlan.Action != plan.Action || !Near(oldPlan.Point, plan.Point, 2.2f);
                if (newOrder)
                {
                    PlanChanges++;
                    arrived = false;
                    committedUntil = now + (plan.Action == BotAction.ReloadCover ? 2.2f : 3.4f);
                }

                if (hasRoute)
                {
                    hasRoute = navigation.TryRoute(position, plan.Point, out var next, out var legs, route);
                    routeIndex = 0;
                    if (hasRoute) SetLeg(next, legs, position, forward);
                }

                travelComplete = hasRoute && Near(position, plan.Point, arrived ? 2.4f : 1.55f);
                if (travelComplete)
                {
                    if (!arrived) completedAt = now;
                    arrived = true;
                }
            }

            State = travelComplete && IsAttack(plan.Action) && aimLane ? BotState.Engage :
                known ? BotState.Pursuit : BotState.Search;
            if (travelComplete)
            {
                var command = default(TrackCommand);
                if (known)
                {
                    var toward = contact.Position - position;
                    var heading = tactics.FiringHeading(actor, position, contact.Position, forward);
                    var yaw = Vector3.SignedAngle(forward, heading, Vector3.up);
                    if (Mathf.Abs(yaw) > 8f) command = TrackCommand.Mix(0f, Mathf.Clamp(yaw / 49f, -.52f, .52f));
                }

                Drive(command);
                ResetProgress(forward);
            }
            else
            {
                if (hasRoute && RouteLegs > 1 && Near(position, waypoint, 1.45f))
                {
                    routeIndex++;
                    SetLeg(route[routeIndex], route.Count - routeIndex, position, forward);
                }

                var throttle = actor.Role == VehicleRole.AntiTankSupport && known ?
                    profile.AdvanceThrottle * .76f : profile.AdvanceThrottle;
                Drive(hasRoute
                    ? DuelTrackDriver.DriveLeg(position, forward, waypoint, throttle, reversing)
                    : default);
                WatchProgress(position, forward, now, dt);
            }
        }

        private static bool IsAttack(BotAction action) =>
            action is BotAction.Attack or BotAction.Flank or BotAction.Hold or BotAction.Armor;

        private void SetLeg(Vector3 next, int legs, Vector3 from, Vector3 forward)
        {
            if (legs != RouteLegs || !Near(waypoint, next, .25f))
            {
                bestDistance = Vector3.ProjectOnPlane(next - from, Vector3.up).magnitude;
                var withdraw = plan.Action is BotAction.ReloadCover or BotAction.Retreat;
                reversing = withdraw && Vector3.Angle(Vector3.ProjectOnPlane(forward, Vector3.up),
                    Vector3.ProjectOnPlane(next - from, Vector3.up)) > 151f;
            }

            RouteLegs = legs;
            waypoint = next;
        }

        public void Stop() => Drive(default);

        private void Drive(TrackCommand command)
        {
            Command = command;
            tracks.SetCommand(command);
        }

        private void WatchProgress(Vector3 position, Vector3 forward, float now, float dt)
        {
            var distance = Vector3.ProjectOnPlane(waypoint - position, Vector3.up).magnitude;
            var turning = Mathf.Abs(Command.Left + Command.Right) < .18f;
            if (hasRoute && (distance < bestDistance - .35f ||
                             turning && Vector3.Angle(forward, progressForward) > 8f))
            {
                if (distance < bestDistance) bestDistance = distance;
                ResetProgress(forward);
                return;
            }

            progressTime += dt;
            if (progressTime < 2.45f) return;
            Recoveries++;
            State = BotState.Recover;
            reverseSide = Recoveries % 2 == 1 ? 1 : -1;
            recovery = 1.65f;
            patrolIndex = (patrolIndex + 1) % positionCount;
            blockedPoint = plan.Point;
            RememberSector(blockedPoint);
            avoidUntil = now + 8f;
            hasRoute = arrived = false;
            RouteLegs = 0;
            plan = default;
            untilPlan = 0f;
            ResetProgress(forward);
        }

        private void ResetProgress(Vector3 forward)
        {
            progressForward = forward;
            progressTime = 0f;
        }

        private void RememberSector(Vector3 point)
        {
            if (explored.Count == 4) explored.Dequeue();
            explored.Enqueue(point);
        }

        private static bool Near(Vector3 from, Vector3 to, float distance) =>
            Vector3.ProjectOnPlane(to - from, Vector3.up).sqrMagnitude < distance * distance;
    }
}
