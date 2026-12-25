using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Penetration.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatWorld : MonoBehaviour
    {
        internal readonly struct ArmorResult
        {
            internal readonly CombatContact Contact;
            internal readonly float Facing, Remaining;
            internal readonly Impact Impact;
            internal ArmorResult(CombatContact contact, float facing, float remaining, Impact impact)
            {
                Contact = contact;
                Facing = facing;
                Remaining = remaining;
                Impact = impact;
            }
        }

        private struct InFlight
        {
            public Shot Shot;
            public CombatVehicle Shooter;
            public Vector3 Position, Velocity;
            public float Remaining;
            public float Penetration;
            public LineRenderer Trace;
            public HashSet<(CombatVehicle, ArmorPlate)> Crossed;
            public List<ArmorResult> ArmorResults;
        }

        private readonly List<InFlight> shells = new();
        private readonly List<CombatVehicle> actors = new();
        private readonly HashSet<CombatVehicle> notified = new();
        private RaycastHit[] hits = new RaycastHit[64];
        private readonly Collider[] overlaps = new Collider[32];
        private int nextShotId;
        private PhysicsScene scenePhysics;
        private CombatEffects effects;
        private ImpactDecals decals;
        public int ActiveShells => shells.Count;
        public int ResolvedShots { get; private set; }
        internal IReadOnlyList<ArmorResult> LastArmorResults { get; private set; }
        internal BattleRoster Roster { get; } = new();
        internal event Action<BattleFeedback> Feedback;
        internal event Action<CombatVehicle, bool> VisibilityChanged;

        internal void Register(CombatVehicle actor) => actors.Add(actor);
        internal void Unregister(CombatVehicle actor) => actors.Remove(actor);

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
                Remaining = ammo.Lifetime, Penetration = ammo.Penetration, Trace = visible ? effects?.NewTrace(muzzle) : null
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
                var stopped = false;
                while (TraceSegment(shell.Position, forward, length, shell.Shooter, out var hit, out _,
                           false, shell.Crossed))
                {
                    if (!ResolveContact(ref shell, forward, hit, out var result)) continue;
                    Finish(index, shell, result, hit.Plate?.Label);
                    stopped = true;
                    break;
                }
                if (stopped) continue;

                shell.Remaining -= duration;
                if (shell.Remaining <= 0f)
                {
                    Finish(index, shell, new Impact(HitOutcome.Miss), null);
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

        private void Finish(int index, InFlight shell, Impact outcome, string label)
        {
            shells.RemoveAt(index);
            DeleteTrace(shell.Trace);
            ResolvedShots++;
            if (shell.ArmorResults != null && (outcome.Outcome is HitOutcome.Terrain or HitOutcome.Miss))
            {
                var last = shell.ArmorResults[^1];
                outcome = last.Impact;
                label = last.Contact.Plate.Label;
            }
            if (shell.Shooter != null && shell.Shooter == debugObserver)
                LastArmorResults = shell.ArmorResults;
            shell.Shooter?.Report(outcome, label);
            PublishFeedback(shell.ArmorResults);
        }

        private void PublishFeedback(List<ArmorResult> results)
        {
            if (results == null || Feedback == null) return;
            notified.Clear();
            // Последний значимый контакт с каждой машиной включает результат её основной брони.
            for (var index = results.Count - 1; index >= 0; index--)
            {
                var hit = results[index].Impact;
                if (hit.Victim == null || hit.Outcome == HitOutcome.ExternalModule &&
                    string.IsNullOrEmpty(hit.Components) && hit.Damage == 0) continue;
                if (!notified.Add(hit.Victim)) continue;
                var kind = hit.Cause == DestructionCause.Ammunition ? BattleFeedbackKind.Detonation :
                    hit.Damage > 0 ? BattleFeedbackKind.Damage : hit.Outcome switch
                    {
                        HitOutcome.Ricochet => BattleFeedbackKind.Ricochet,
                        HitOutcome.ExternalModule => BattleFeedbackKind.ExternalModule,
                        _ => BattleFeedbackKind.Blocked
                    };
                var module = hit.Outcome == HitOutcome.ExternalModule ? hit.Module : ModuleId.None;
                if (kind is BattleFeedbackKind.Blocked or BattleFeedbackKind.Ricochet or BattleFeedbackKind.ExternalModule)
                    for (var earlier = index - 1; earlier >= 0; earlier--)
                    {
                        var previous = results[earlier].Impact;
                        if (previous.Victim != hit.Victim || previous.Outcome != HitOutcome.ExternalModule ||
                            string.IsNullOrEmpty(previous.Components)) continue;
                        module = previous.Module;
                    }
                Feedback.Invoke(new BattleFeedback(hit.Victim, kind, hit.Damage, module));
            }
        }

        internal void ReportFire(CombatVehicle target, int loss) =>
            Feedback?.Invoke(new BattleFeedback(target, BattleFeedbackKind.Fire, loss));

        private bool ResolveContact(ref InFlight shell, Vector3 direction, CombatContact hit, out Impact outcome)
        {
            var ammo = shell.Shot.Ammunition;
            ammo.Penetration = shell.Penetration;
            var shot = new Shot(shell.Shot.Id, ammo, shell.Shot.Position, direction);
            var plate = hit.Plate;
            var stopped = true;
            if (plate == null)
                outcome = new Impact(HitOutcome.Terrain);
            else
            {
                var facing = ArmorPlate.Facing(direction, hit.Normal);
                var module = plate.Module;
                if (module != ModuleId.None && shell.Crossed != null)
                {
                    foreach (var (owner, crossed) in shell.Crossed)
                        if (owner == hit.Owner && crossed.Module == module)
                        {
                            module = ModuleId.None;
                            break;
                        }
                }

                if (!plate.External)
                    outcome = hit.Owner.Receive(shot, hit, facing, shell.Crossed);
                else
                {
                    var resistance = new ArmorResistance(plate.Millimeters, facing, shell.Penetration);
                    outcome = new Impact(resistance.Outcome, victim: hit.Owner);
                    if (resistance.Outcome == HitOutcome.Penetration)
                    {
                        var before = hit.Owner.Damage.Health;
                        var dealt = hit.Owner.Damage.DamageModule(module, ammo.ModuleDamage);
                        shell.Crossed ??= new();
                        shell.Crossed.Add((hit.Owner, plate));
                        shell.Penetration = resistance.Margin;
                        outcome = new Impact(HitOutcome.ExternalModule, before - hit.Owner.Damage.Health, plate.Module,
                            hit.Owner.Damage.Condition(plate.Module), hit.Owner, ammo.Label, plate.Label,
                            dealt > 0f ? $"{hit.Owner.ModuleLabel(module)} −{dealt:0}" : null,
                            before > 0 ? hit.Owner.Damage.Cause : DestructionCause.None);
                        shell.Shooter?.Report(outcome, plate.Label);
                        stopped = false;
                    }
                }
                var detail = outcome.Components;
                if (!plate.External && shell.ArmorResults != null)
                    foreach (var previous in shell.ArmorResults)
                        if (previous.Contact.Owner == hit.Owner && !string.IsNullOrWhiteSpace(previous.Impact.Components))
                            detail = string.IsNullOrWhiteSpace(detail) ? previous.Impact.Components :
                                previous.Impact.Components + ", " + detail;
                outcome = outcome.Describe(hit.Owner, ammo.Label, plate.Label, detail);
                hit.Owner.Received(outcome);
                shell.ArmorResults ??= new();
                shell.ArmorResults.Add(new ArmorResult(hit, facing, stopped ? 0f : shell.Penetration, outcome));
            }

            decals.Add(shot, outcome.Outcome, hit, out var point, out var normal);
            if (hit.Owner == null || hit.Owner.BattleVisible)
                effects?.Hit(outcome.Outcome, point, normal);
            return stopped;
        }

        private CombatVehicle debugObserver;
        internal void SetArmorObserver(CombatVehicle observer) => debugObserver = observer;

        public bool Trace(Vector3 origin, Vector3 forward, float distance, CombatVehicle self,
            out CombatContact closest, out ArmorPlate plate, bool visibleOnly = false) =>
            TraceSegment(origin, forward, distance, self, out closest, out plate, visibleOnly, null);

        private bool TraceSegment(Vector3 origin, Vector3 forward, float distance, CombatVehicle self,
            out CombatContact closest, out ArmorPlate plate, bool visibleOnly,
            HashSet<(CombatVehicle, ArmorPlate)> crossed)
        {
            closest = default;
            plate = null;
            if (distance <= 0f || forward.sqrMagnitude < .00001f) return false;
            var ray = new Ray(origin, forward);
            var found = false;
            var count = CombatCover.Cast(scenePhysics, origin, ray.direction, distance, ref hits);

            for (var index = 0; index < count; index++)
            {
                var hit = hits[index];
                if (found && hit.distance >= closest.Distance) continue;
                if (self != null && hit.collider.transform.IsChildOf(self.transform)) continue;
                var body = hit.collider.attachedRigidbody;
                if (body != null && body.TryGetComponent<CombatVehicle>(out var actor) &&
                    (actor.Armor.HasSurfaces || visibleOnly && !actor.BattleVisible))
                    continue;
                closest = new CombatContact(hit);
                found = true;
            }

            foreach (var actor in actors)
            {
                if (actor == self || !actor.isActiveAndEnabled || visibleOnly && !actor.BattleVisible) continue;
                actor.Armor.Trace(ray, distance, crossed, ref closest, ref found);
            }
            plate = closest.Plate;
            return found;
        }

        internal HitOutcome? FindMuzzleObstruction(CombatVehicle self, GunMount gun, Vector3 direction,
            out Vector3 origin)
        {
            var muzzle = gun.Muzzle.position;
            var breech = gun.ElevatingPart.position;
            var barrel = muzzle - breech;
            var axis = barrel.normalized;
            origin = muzzle;
            var obstruction = AtMuzzle(muzzle, self);
            if (obstruction != null) return obstruction;

            var count = scenePhysics.Raycast(muzzle, direction, hits, .42f, ~0, QueryTriggerInteraction.Ignore);
            for (var index = 0; index < count; index++)
                if (hits[index].collider.transform.IsChildOf(self.transform))
                    return HitOutcome.OwnObstruction;
            CombatContact ownContact = default;
            var found = false;
            self.Armor.Trace(new Ray(breech, axis), barrel.magnitude, null, ref ownContact, ref found, gun.Turret);
            if (found) return HitOutcome.OwnObstruction;
            if (gun.FireTolerance > 0f)
            {
                self.Armor.Trace(new Ray(muzzle, direction), 7f, null, ref ownContact, ref found);
                if (found) return HitOutcome.OwnObstruction;
            }
            if (InsideAnotherVehicle(breech, self)) return HitOutcome.MuzzleInCover;
            if (!Trace(breech, axis, barrel.magnitude, self, out var contact, out _)) return null;
            if (contact.Owner == null || contact.Distance <= .02f) return HitOutcome.MuzzleInCover;

            // Начинаем полёт перед первым баллистическим слоем, если броня уже пересекает ствол.
            var entrance = contact.Point - axis * .016f;
            obstruction = AtMuzzle(entrance, self);
            if (obstruction != null) return obstruction;
            if (!Trace(entrance, direction, .055f, self, out var next, out _) || next.Owner != contact.Owner)
                return HitOutcome.MuzzleInCover;
            origin = entrance;
            return null;
        }

        private HitOutcome? AtMuzzle(Vector3 point, CombatVehicle self)
        {
            var count = scenePhysics.OverlapSphere(point, .032f, overlaps, CombatCover.ShotLayers | (1 << 2),
                QueryTriggerInteraction.Ignore);
            for (var index = 0; index < count; index++)
            {
                var candidate = overlaps[index];
                if (candidate.transform.IsChildOf(self.transform)) return HitOutcome.OwnObstruction;
                if ((CombatCover.ShotLayers & (1 << candidate.gameObject.layer)) != 0 &&
                    (candidate.attachedRigidbody == null ||
                     !candidate.attachedRigidbody.TryGetComponent<CombatVehicle>(out _)))
                    return HitOutcome.MuzzleInCover;
            }
            return null;
        }

        private bool InsideAnotherVehicle(Vector3 point, CombatVehicle self)
        {
            var count = scenePhysics.OverlapSphere(point, .012f, overlaps, Physics.AllLayers,
                QueryTriggerInteraction.Ignore);
            for (var index = 0; index < count; index++)
                if (overlaps[index].attachedRigidbody is { } body &&
                    body.TryGetComponent<CombatVehicle>(out var actor) && actor != self)
                    return true;
            return false;
        }

        internal bool Predict(CombatVehicle self, Vector3 muzzle, Vector3 direction, float seconds,
            out Vector3 marker, out float travel, out ArmorPlate zone, bool visibleOnly = false,
            GunMount installation = null)
        {
            var ammo = (installation?.State ?? self.Weapon).SelectedAmmo;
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
                    var fraction = hit.Distance / segment.magnitude;
                    travel = ammo.Speed * (duration - seconds * (1f - fraction) / steps);
                    marker = hit.Point;
                    return true;
                }

                marker = next;
            }

            travel = ammo.Speed * seconds;
            return false;
        }

        internal void TrainingImpact(CombatVehicle player, ModuleId module, int damage, float moduleDamage)
        {
            var direction = player.transform.right;
            var point = player.transform.position + player.transform.up;
            var ammo = new Ammunition { Label = "Учебный удар", Damage = damage, ModuleDamage = moduleDamage,
                Penetration = 1f };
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
            LastArmorResults = null;
        }

        internal void StopShells()
        {
            foreach (var shell in shells) DeleteTrace(shell.Trace);
            shells.Clear();
        }

        internal void SetActorVisible(CombatVehicle owner, bool visible)
        {
            VisibilityChanged?.Invoke(owner, visible);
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
        internal void FireEffect(Vector3 position) => effects?.Fire(position);
        internal void Detonation(Vector3 position) => effects?.Explosion(position);
    }
}
