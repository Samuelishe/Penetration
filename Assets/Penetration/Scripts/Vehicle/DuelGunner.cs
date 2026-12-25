using Penetration.Combat;
using UnityEngine;

namespace Penetration.Vehicle
{
    internal sealed class DuelGunner
    {
        private readonly CombatVehicle actor;
        private readonly BotBehaviorProfile profile;
        private readonly System.Random random;
        private Vector3 aimError;
        private float reaction, ready, delay;

        public Vector3? AimPoint { get; private set; }
        public bool HasShotLane { get; private set; }

        public DuelGunner(CombatVehicle actor, BotBehaviorProfile profile, System.Random random)
        {
            this.actor = actor;
            this.profile = profile;
            this.random = random;
            BeginShot();
        }

        public void Tick(BattleContact contact, bool known, float dt)
        {
            if (!known)
            {
                reaction = ready = 0f;
                AimPoint = null;
                HasShotLane = false;
                actor.Control(new WeaponCommand(actor.PhysicsPosition +
                    actor.PhysicsRotation * Vector3.forward * 18f + Vector3.up * 1.1f), dt);
                return;
            }

            if (actor.Installations.Count > 1)
            {
                TickBattery(contact, dt);
                return;
            }

            var mount = actor.Mount;
            var muzzle = mount.Muzzle.position;
            var ammunition = actor.Weapon.SelectedAmmo;
            var center = contact.Position + Vector3.up * .91f;
            var aim = contact.Visible ? center + Offset(center) : center;
            var compensated = ProjectileTrajectory.Elevate(muzzle, aim, ammunition);
            HasShotLane = contact.Visible && HasLane(center) &&
                FitsElevation(compensated - muzzle, actor.PhysicsRotation * Vector3.up, profile: actor.Profile.MainWeapon);
            if (contact.Visible && !HasShotLane)
            {
                var upper = center + Vector3.up * .52f;
                var upperAim = upper + Offset(upper);
                var upperDirection = ProjectileTrajectory.Elevate(muzzle, upperAim, ammunition);
                if (HasLane(upper) && FitsElevation(upperDirection - muzzle, actor.PhysicsRotation * Vector3.up,
                        actor.Profile.MainWeapon))
                {
                    center = upper;
                    aim = upperAim;
                    compensated = upperDirection;
                    HasShotLane = true;
                }
            }

            if (contact.Visible) reaction = Mathf.Min(profile.ReactionDelay, reaction + dt);
            var armed = actor.CanFire && actor.Weapon.Loaded;
            if (!armed) ready = 0f;
            else if (contact.Visible && reaction >= profile.ReactionDelay)
                ready = Mathf.Min(delay, ready + dt);

            AimPoint = aim;
            var distance = Vector3.Distance(muzzle, center);
            var fire = HasShotLane && armed && ready >= delay && distance <= profile.OpportunisticFireRange &&
                !mount.AtLimit && Vector3.Angle(mount.Direction, compensated - muzzle) <= .95f &&
                FlightIsClear(muzzle, mount.Direction, distance);
            var shots = actor.Shots;
            var slot = actor.Weapon.Remaining == 0 && actor.Weapon.Selected == 0 ? 1 : -1;
            actor.Control(new WeaponCommand(aim, fire, slot), dt);
            if (actor.Shots != shots) BeginShot();
        }

        private void TickBattery(BattleContact contact, float dt)
        {
            var center = contact.Position + Vector3.up * 1.22f;
            var aim = contact.Visible ? center + Offset(center) : center;
            var window = false;
            var armed = false;
            var range = Mathf.Min(actor.Profile.ViewRange, profile.OpportunisticFireRange * 1.18f);
            if (contact.Visible)
            {
                foreach (var gun in actor.Installations)
                {
                    if (gun.Group != ArmamentGroup.Main || !actor.CanOperate(gun)) continue;
                    var origin = gun.Muzzle.position;
                    if (!gun.Fits(ProjectileTrajectory.Elevate(origin, aim, gun.State.SelectedAmmo)) ||
                        !HasLane(center, origin)) continue;
                    window = true;
                    armed |= gun.State.Loaded;
                }
                reaction = Mathf.Min(profile.ReactionDelay, reaction + dt);
                if (armed && reaction >= profile.ReactionDelay) ready = Mathf.Min(delay, ready + dt);
            }
            HasShotLane = window;
            AimPoint = aim;
            var shots = actor.Shots;
            var fire = window && armed && ready >= delay;
            foreach (var gun in actor.Installations)
                if (gun.State.Remaining == 0)
                    for (var slot = 0; slot < gun.Definition.SlotCount; slot++)
                        if (gun.State.Select(slot)) break;
            actor.Control(new WeaponCommand(aim, fire), dt, default, CanRelease);
            if (actor.Shots != shots) BeginShot();

            bool CanRelease(GunMount gun)
            {
                var distance = Vector3.Distance(gun.Muzzle.position, center);
                if (distance > range || !HasLane(center, gun.Muzzle.position)) return false;
                var flight = Mathf.Max(.02f, (distance - 1.5f) / gun.State.SelectedAmmo.Speed);
                return !actor.World.Predict(actor, gun.Muzzle.position, gun.Direction, flight, out _, out _,
                    out var zone, installation: gun) || zone != null;
            }
        }

        internal static bool FitsElevation(Vector3 direction, Vector3 up, WeaponDefinition profile)
        {
            var elevation = Mathf.Asin(Mathf.Clamp(Vector3.Dot(direction.normalized, up), -1f, 1f)) * Mathf.Rad2Deg;
            return elevation >= -profile.Depression && elevation <= profile.Elevation;
        }

        private bool FlightIsClear(Vector3 muzzle, Vector3 direction, float distance)
        {
            var seconds = Mathf.Max(.02f, (distance - 1.5f) / actor.Weapon.SelectedAmmo.Speed);
            return !actor.World.Predict(actor, muzzle, direction, seconds, out _, out _, out var zone) ||
                   zone != null;
        }

        private bool HasLane(Vector3 point) => HasLane(point, actor.Mount.Muzzle.position);

        private bool HasLane(Vector3 point, Vector3 origin)
        {
            var segment = point - origin;
            return !actor.World.Trace(origin, segment.normalized, segment.magnitude, actor, out var hit,
                       out var zone) || zone != null || hit.Collider.attachedRigidbody != null &&
                   hit.Collider.attachedRigidbody.TryGetComponent<CombatVehicle>(out _);
        }

        private void BeginShot()
        {
            var angle = 2f * Mathf.PI * (float)random.NextDouble();
            var magnitude = Mathf.Sqrt((float)random.NextDouble());
            aimError = magnitude * new Vector3(Mathf.Cos(angle), .66f * Mathf.Sin(angle), 0f);
            delay = profile.ReadyDelay + profile.ReadyJitter * (float)random.NextDouble();
            ready = 0f;
        }

        private Vector3 Offset(Vector3 point)
        {
            var delta = point - actor.PhysicsPosition;
            var lateral = Vector3.Cross(Vector3.up, delta).normalized;
            return (lateral * aimError.x + Vector3.up * aimError.y) *
                (delta.magnitude * Mathf.Tan(profile.AimErrorDegrees * Mathf.Deg2Rad));
        }
    }
}
