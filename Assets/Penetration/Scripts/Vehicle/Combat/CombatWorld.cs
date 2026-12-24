using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Penetration.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatWorld : MonoBehaviour
    {
        private struct InFlight
        {
            public Shot Shot;
            public CombatVehicle Shooter;
            public Vector3 Position, Velocity;
            public float Remaining;
            public LineRenderer Trace;
        }

        private readonly List<InFlight> shells = new();
        private readonly RaycastHit[] hits = new RaycastHit[64];
        private readonly Collider[] overlaps = new Collider[32];
        private int nextShotId;
        private PhysicsScene scenePhysics;
        private CombatEffects effects;
        private ImpactDecals decals;
        public int ActiveShells => shells.Count;
        public int ResolvedShots { get; private set; }

        private void Awake()
        {
            scenePhysics = gameObject.scene.GetPhysicsScene();
            effects = GetComponent<CombatEffects>();
            decals = new ImpactDecals();
        }

        public void Launch(CombatVehicle shooter, Ammunition ammo, Vector3 muzzle, Vector3 direction)
        {
            var shot = new Shot(++nextShotId, ammo, muzzle, direction);
            var visible = shooter == null || shooter.BattleVisible;
            shells.Add(new InFlight
            {
                Shot = shot, Shooter = shooter, Position = muzzle, Velocity = direction * ammo.Speed,
                Remaining = ammo.Lifetime, Trace = visible ? effects?.NewTrace(muzzle) : null
            });
            if (visible) effects?.Muzzle(muzzle, direction);
        }

        private void FixedUpdate() => Step(Time.fixedDeltaTime);

        internal void Step(float seconds)
        {
            for (var index = shells.Count - 1; index >= 0; index--)
            {
                var shell = shells[index];
                var duration = Mathf.Min(seconds, shell.Remaining);
                var gravity = Vector3.down * shell.Shot.Ammunition.Drop;
                var displacement =
                    ProjectileTrajectory.Displacement(shell.Velocity, shell.Shot.Ammunition.Drop, duration);
                var length = displacement.magnitude;
                var forward = length > 0f ? displacement / length : shell.Shot.Direction;
                if (Trace(shell.Position, forward, length, shell.Shooter, out var hit, out var zone))
                {
                    shells.RemoveAt(index);
                    DeleteTrace(shell.Trace);
                    Resolve(shell, forward, hit, zone);
                    continue;
                }

                shell.Remaining -= duration;
                if (shell.Remaining <= 0f)
                {
                    shells.RemoveAt(index);
                    DeleteTrace(shell.Trace);
                    ResolvedShots++;
                    shell.Shooter?.Report(new Impact(HitOutcome.Miss), null);
                    continue;
                }

                shell.Position += displacement;
                shell.Velocity += gravity * duration;
                if (shell.Trace != null)
                {
                    shell.Trace.SetPosition(0, shell.Position - forward * Mathf.Min(2.8f, length));
                    shell.Trace.SetPosition(1, shell.Position);
                }

                shells[index] = shell;
            }
        }

        private void Resolve(InFlight shell, Vector3 direction, RaycastHit hit, CombatHitZone zone)
        {
            ResolvedShots++;
            var data = new Shot(shell.Shot.Id, shell.Shot.Ammunition, shell.Shot.Position, direction);
            var outcome = zone != null ? zone.Owner.Receive(data, zone, hit.normal) : new Impact(HitOutcome.Terrain);
            shell.Shooter?.Report(outcome, zone == null ? null : zone.Label);
            var victim = HitOwner(hit.collider, zone);
            if (zone == null && victim != null && !victim.BattleVisible) return;
            decals.Add(data, outcome.Outcome, hit, zone, out var point, out var normal);
            if (victim == null || victim.BattleVisible) effects?.Hit(outcome.Outcome, point, normal);
        }

        public bool Trace(Vector3 origin, Vector3 forward, float distance, CombatVehicle self, out RaycastHit closest,
            out CombatHitZone zone, bool visibleOnly = false)
        {
            closest = default;
            zone = null;
            if (distance <= .001f) return false;
            var best = distance + .001f;
            var count = scenePhysics.Raycast(origin, forward, hits, distance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Collide);
            for (var index = 0; index < count; index++)
            {
                var hit = hits[index];
                if (hit.distance >= best) continue;
                var collider = hit.collider;
                CombatHitZone hitZone = null;
                if (collider.isTrigger)
                {
                    if (!collider.TryGetComponent(out hitZone) || hitZone.Owner == self) continue;
                }

                if (self != null && collider.transform.IsChildOf(self.transform)) continue;
                var owner = HitOwner(collider, hitZone);
                if (visibleOnly && owner != null && !owner.BattleVisible) continue;
                if (owner != null && owner.HitsWeakSpotThroughProxy(collider, new Ray(origin, forward), hit.distance))
                    continue;
                best = hit.distance;
                closest = hit;
                zone = hitZone;
            }

            return closest.collider != null;
        }

        private static CombatVehicle HitOwner(Collider collider, CombatHitZone zone) => zone != null ? zone.Owner :
            collider.attachedRigidbody != null ? collider.attachedRigidbody.GetComponent<CombatVehicle>() : null;

        internal HitOutcome? FindMuzzleObstruction(CombatVehicle self, Vector3 breech, Vector3 muzzle,
            Vector3 direction)
        {
            const float radius = .032f;
            var count = scenePhysics.OverlapSphere(muzzle, radius, overlaps,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var inCover = false;
            for (var index = 0; index < count; index++)
            {
                var candidate = overlaps[index];
                if (candidate.transform.IsChildOf(self.transform)) return HitOutcome.OwnObstruction;
                inCover = true;
            }

            count = scenePhysics.Raycast(muzzle, direction, hits, .42f, ~0, QueryTriggerInteraction.Ignore);
            for (var index = 0; index < count; index++)
                if (hits[index].collider.transform.IsChildOf(self.transform))
                    return HitOutcome.OwnObstruction;
            var barrel = muzzle - breech;
            return inCover || Trace(breech, barrel.normalized, barrel.magnitude, self, out _, out _)
                ? HitOutcome.MuzzleInCover
                : null;
        }

        internal bool Predict(CombatVehicle self, Vector3 muzzle, Vector3 direction, float seconds,
            out Vector3 marker, out float travel, out CombatHitZone zone, bool visibleOnly = false)
        {
            var ammo = self.Weapon.SelectedAmmo;
            var velocity = direction * ammo.Speed;
            var steps = Mathf.Clamp(Mathf.CeilToInt(seconds / .06f), 1, 24);
            marker = muzzle;
            zone = null;
            for (var step = 1; step <= steps; step++)
            {
                var duration = seconds * step / steps;
                var next = muzzle + ProjectileTrajectory.Displacement(velocity, ammo.Drop, duration);
                var segment = next - marker;
                if (Trace(marker, segment.normalized, segment.magnitude, self, out var hit, out zone, visibleOnly))
                {
                    var fraction = hit.distance / segment.magnitude;
                    travel = ammo.Speed * (duration - seconds * (1f - fraction) / steps);
                    marker = hit.point;
                    return true;
                }

                marker = next;
            }

            travel = ammo.Speed * seconds;
            return false;
        }

        internal void TrainingImpact(CombatVehicle player, ModuleId module, int damage)
        {
            var direction = player.transform.right;
            var point = player.transform.position + player.transform.up;
            var ammo = new Ammunition { Damage = damage, Penetration = 1f };
            var shot = new Shot(++nextShotId, ammo, point, direction);
            player.Damage.Apply(shot, 1f, 1f, module);
            effects?.Hit(HitOutcome.Penetration, point, -direction);
        }

        public void ResetShots()
        {
            StopShells();
            effects?.Clear();
            decals?.Clear();
            ResolvedShots = 0;
        }

        internal void StopShells()
        {
            foreach (var shell in shells) DeleteTrace(shell.Trace);
            shells.Clear();
        }

        internal void SetActorVisible(CombatVehicle owner, bool visible)
        {
            decals?.SetVisible(owner, visible);
            if (visible) return;
            effects?.Clear();
            foreach (var shell in shells)
                if (shell.Shooter == owner && shell.Trace != null)
                    shell.Trace.enabled = false;
        }

        private static void DeleteTrace(LineRenderer trace)
        {
            if (trace != null)
            {
                trace.enabled = false;
                Destroy(trace.gameObject);
            }
        }

        internal int ImpactCount(CombatVehicle owner) => decals.Count(owner);

        internal Vector3 RecentImpactPosition(CombatVehicle vehicle) => decals.RecentPosition(vehicle);

        internal void ShowImpactDecals(CombatVehicle owner, bool visible) => decals.SetVisible(owner, visible);

        private void OnDestroy() => decals?.Dispose();

        public void WreckSmoke(Vector3 position) => effects?.Smoke(position, true);
    }
}
