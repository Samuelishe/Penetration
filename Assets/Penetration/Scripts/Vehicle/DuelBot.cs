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
        private readonly System.Random random;
        private readonly int positionCount;
        private TacticalPlan plan;
        private Vector3 waypoint, progressOrigin, progressForward, aimError, blockedPoint;
        private float untilPlan, progressTime, recovery, exposure, readyTime;
        private float fireDelay, avoidUntil;
        private int patrolIndex, reverseSide;
        private bool hasRoute, wasVisible;

        public BotState State { get; private set; }
        public int RouteLegs { get; private set; }
        public int Recoveries { get; private set; }
        public Vector3? AimPoint { get; private set; }
        public TrackCommand Command { get; private set; }
        public TacticalPlan Plan => plan;

        public DuelBot(CombatVehicle actor, BotBehaviorProfile profile, PhysicsScene physics,
            Vector3[] positions, Terrain terrain, int seed)
        {
            this.actor = actor;
            tracks = actor.GetComponent<TrackedVehicle>();
            this.profile = profile;
            random = new System.Random(seed);
            navigation = new DuelNavigation(physics, positions, terrain);
            tactics = new DuelTactics(physics, positions, profile, random);
            positionCount = positions.Length;
            ResetProgress(tracks.Body.position, actor.transform.forward);
            SampleShot();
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
            var known = contact.Remembers(now);
            if (contact.Visible != wasVisible) untilPlan = 0f;
            if (contact.Visible && !wasVisible) SampleShot();
            wasVisible = contact.Visible;
            exposure = contact.Visible ? exposure + dt : 0f;
            var center = contact.Position + Vector3.up * .91f;

            if (recovery > 0f)
            {
                State = BotState.Recover;
                recovery -= dt;
                Drive(TrackCommand.Mix(-.76f, reverseSide * .29f));
            }
            else
            {
                untilPlan -= dt;
                if (untilPlan <= 0f)
                {
                    if (!known && Near(position, plan.Point, 2.4f))
                        patrolIndex = (patrolIndex + 1) % positionCount;
                    hasRoute = tactics.Choose(actor, position, contact, known, patrolIndex,
                        plan, navigation, out plan, out waypoint, out var legs,
                        now < avoidUntil ? blockedPoint : null);
                    RouteLegs = legs;
                    untilPlan = profile.DecisionInterval;
                }

                var inPosition = Near(position, plan.Point, 1.8f);
                var attack = plan.Action is BotAction.Attack or BotAction.Flank;
                State = attack && inPosition && contact.Visible && HasLane(center) ? BotState.Engage :
                    known ? BotState.Pursuit : BotState.Search;

                if (inPosition && known)
                {
                    var heading = DuelTactics.HullFacing(contact.Position - position, forward,
                        actor.Profile.TacticalHullArmor);
                    var yaw = Vector3.SignedAngle(forward, heading, Vector3.up);
                    Drive(Mathf.Abs(yaw) > 7f ? TrackCommand.Mix(0f, Mathf.Clamp(yaw / 45f, -.55f, .55f)) : default);
                }
                else
                {
                    if (hasRoute && RouteLegs > 1 && Near(position, waypoint, 1.6f))
                    {
                        hasRoute = navigation.TryRoute(position, plan.Point, out waypoint, out var legs);
                        RouteLegs = legs;
                    }

                    var withdraw = plan.Action is BotAction.ReloadCover or BotAction.Retreat;
                    Drive(hasRoute
                        ? DuelTrackDriver.Drive(position, forward, waypoint, profile.AdvanceThrottle, withdraw)
                        : default);
                }

                if (inPosition) ResetProgress(position, forward);
                else WatchProgress(position, forward, now, dt);
            }

            if (actor.Damage.Condition(ModuleId.Gun) == ModuleCondition.Damaged ||
                actor.Damage.Condition(ModuleId.LeftTrack) == ModuleCondition.Damaged ||
                actor.Damage.Condition(ModuleId.RightTrack) == ModuleCondition.Damaged)
                actor.Repair();

            var aim = known
                ? center + (contact.Visible ? Offset(center) : Vector3.zero)
                : position + forward * 18f + Vector3.up * 1.1f;
            AimPoint = known ? aim : null;
            var canPrepare = State == BotState.Engage && exposure >= profile.ReactionDelay &&
                             actor.CanFire && actor.Weapon.Loaded;
            readyTime = canPrepare ? readyTime + dt : 0f;
            var muzzle = actor.Mount.Muzzle.position;
            var compensated = ProjectileTrajectory.Elevate(muzzle, aim, actor.Weapon.SelectedAmmo);
            var fire = canPrepare && readyTime >= fireDelay && !actor.Mount.AtLimit &&
                       Vector3.Angle(actor.Mount.Direction, compensated - muzzle) <= .95f;
            var shots = actor.Shots;
            var selectSlot = actor.Weapon.Remaining == 0 && actor.Weapon.Selected == 0 ? 1 : -1;
            actor.Control(new WeaponCommand(aim, fire, selectSlot), dt);
            if (actor.Shots != shots) SampleShot();
        }

        public void Stop() => Drive(default);

        private bool HasLane(Vector3 center)
        {
            var origin = actor.Mount.Muzzle.position;
            var segment = center - origin;
            return !actor.World.Trace(origin, segment.normalized, segment.magnitude, actor, out var hit,
                       out var zone) ||
                   zone != null || hit.collider.attachedRigidbody != null &&
                   hit.collider.attachedRigidbody.TryGetComponent<CombatVehicle>(out _);
        }

        private void SampleShot()
        {
            var angle = 2f * Mathf.PI * (float)random.NextDouble();
            var magnitude = Mathf.Sqrt((float)random.NextDouble());
            aimError = magnitude * new Vector3(Mathf.Cos(angle), .66f * Mathf.Sin(angle), 0f);
            fireDelay = profile.ReadyDelay + profile.ReadyJitter * (float)random.NextDouble();
            readyTime = 0f;
        }

        private Vector3 Offset(Vector3 point)
        {
            var delta = point - actor.transform.position;
            var lateral = Vector3.Cross(Vector3.up, delta).normalized;
            return (lateral * aimError.x + Vector3.up * aimError.y) *
                   (delta.magnitude * Mathf.Tan(profile.AimErrorDegrees * Mathf.Deg2Rad));
        }

        private void Drive(TrackCommand command)
        {
            Command = command;
            tracks.SetCommand(command);
        }

        private void WatchProgress(Vector3 position, Vector3 forward, float now, float dt)
        {
            var turning = Mathf.Abs(Command.Left + Command.Right) < .18f;
            if (hasRoute && Mathf.Abs(Command.Left) + Mathf.Abs(Command.Right) < .05f ||
                !Near(position, progressOrigin, .35f) ||
                turning && Vector3.Angle(forward, progressForward) > 8f)
            {
                ResetProgress(position, forward);
                return;
            }

            progressTime += dt;
            if (progressTime < 1.8f) return;
            Recoveries++;
            State = BotState.Recover;
            reverseSide = Recoveries % 2 == 1 ? 1 : -1;
            recovery = 1.65f;
            patrolIndex = (patrolIndex + 1) % positionCount;
            blockedPoint = plan.Point;
            avoidUntil = now + 4.5f;
            plan = default;
            untilPlan = 0f;
            ResetProgress(position, forward);
        }

        private void ResetProgress(Vector3 position, Vector3 forward)
        {
            progressOrigin = position;
            progressForward = forward;
            progressTime = 0f;
        }

        private static bool Near(Vector3 from, Vector3 to, float distance) =>
            Vector3.ProjectOnPlane(to - from, Vector3.up).sqrMagnitude < distance * distance;
    }
}
