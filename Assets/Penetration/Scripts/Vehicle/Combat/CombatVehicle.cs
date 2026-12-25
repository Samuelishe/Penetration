using System;
using System.Collections.Generic;
using UnityEngine;
using Penetration.Vehicle;

namespace Penetration.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatVehicle : MonoBehaviour
    {
        [SerializeField] private TankCombatProfile profile;
        [SerializeField] private GunMount mount;
        [SerializeField] private GunMount[] installations = Array.Empty<GunMount>();
        [SerializeField] private MeshFilter[] sightingMeshes = Array.Empty<MeshFilter>();
        [SerializeField] private ArmorBinding[] armorBindings = Array.Empty<ArmorBinding>();
        [SerializeField] private string label = "Renault FT";
        internal ArmorModel Armor { get; private set; }
        internal DamageLayout Layout { get; private set; }
        private readonly List<DamageContact> components = new();
        private Rigidbody body;
        private TrackedVehicle tracks;
        private GunMount[] guns;
        private int focus;
        private float exposure;
        private Renderer[] renders;
        private MaterialPropertyBlock burn;
        private float indicatorHeight;
        private float smokeTimer;
        private struct TurretShape
        {
            internal Transform Part;
            internal Pose Attached, Detached;
        }

        private Transform turretShapeParent;
        private TurretShape[] turretShapes;
        private Transform turretParent;
        private Vector3 turretPosition;
        private Quaternion turretRotation;
        private GameObject turretDebris;
        public TankCombatProfile Profile => profile;
        public string Label => label;
        internal string ModelName => guns.Length == 0 ? "Учебная мишень" :
            string.IsNullOrEmpty(profile.ModelName) ? label : profile.ModelName;
        internal Vector3 IndicatorAnchor => transform.TransformPoint(Vector3.up * indicatorHeight) + Vector3.up * .18f;
        public GunMount Mount => guns == null || guns.Length == 0 ? mount : guns[focus];
        public IReadOnlyList<GunMount> Installations => guns;
        public VehicleMassClass MassClass => profile.MassThresholds.Classify(tracks != null ? tracks.Profile.Mass : 0f);
        public VehicleRole Role => profile.Role;
        internal bool HasMassClass => tracks != null;
        public CombatWorld World { get; private set; }
        public VehicleDamageState Damage { get; private set; }
        public WeaponState Weapon => Mount?.State;
        public int Shots { get; private set; }
        public Impact LastImpact { get; private set; }
        public Impact LastReceivedImpact { get; private set; }
        public string LastZone { get; private set; }
        public float FeedbackUntil { get; private set; }
        public float RepairedUntil { get; private set; }
        public Vector3 LastShotPosition { get; private set; }
        public Vector3 LastShotDirection { get; private set; }
        public bool CanFire => Array.Exists(guns, gun => gun.Group == ArmamentGroup.Main && CanOperate(gun));
        internal bool MainLoaded => Array.Exists(guns, gun => gun.Group == ArmamentGroup.Main &&
            CanOperate(gun) && gun.State.Loaded);
        internal float MainReload
        {
            get
            {
                if (guns.Length == 1) return guns[0].State.Reload;
                var reload = float.PositiveInfinity;
                foreach (var gun in guns)
                    if (gun.Group == ArmamentGroup.Main && CanOperate(gun) && gun.State.Remaining > 0)
                        reload = Mathf.Min(reload, gun.State.Reload);
                return float.IsPositiveInfinity(reload) ? 0f : reload;
            }
        }
        public float RepairNormalized => Damage.RepairRemaining / profile.RepairCooldown;
        public bool IsDestroyed => Damage != null && Damage.IsDestroyed;
        internal MeshFilter[] SightingMeshes => sightingMeshes;
        internal bool BattleVisible { get; private set; } = true;
        internal Vector3 PhysicsPosition => body != null ? body.position : transform.position;
        internal Quaternion PhysicsRotation => body != null ? body.rotation : transform.rotation;
        internal float Concealment => exposure > 0f ? profile.FiringConcealment :
            body != null && (body.linearVelocity.sqrMagnitude > .09f || body.angularVelocity.sqrMagnitude > .04f)
                ? profile.MovingConcealment : profile.StationaryConcealment;

        public void Configure(TankCombatProfile data, GunMount gunMount, string displayName)
        {
            profile = data;
            mount = gunMount;
            label = displayName;
        }

        public void ConfigureInstallations(TankCombatProfile data, string displayName, GunMount[] gunMounts,
            MeshFilter[] armorSurfaces, ArmorPlate[] plates)
        {
            Configure(data, null, displayName);
            installations = gunMounts;
            armorBindings = new ArmorBinding[armorSurfaces.Length];
            for (var index = 0; index < armorBindings.Length; index++)
                armorBindings[index] = new ArmorBinding { Surface = armorSurfaces[index], Plate = plates[index] };
        }

        private void Awake()
        {
            if (profile == null || !profile.IsValid())
                throw new InvalidOperationException($"Invalid combat profile on {name}");
            body = GetComponent<Rigidbody>();
            tracks = GetComponent<TrackedVehicle>();
            guns = installations.Length > 0 ? installations : mount != null ? new[] { mount } : Array.Empty<GunMount>();
            var ids = new HashSet<string>();
            foreach (var gun in guns)
            {
                gun.Definition = gun.ConfiguredWeapon != null ? gun.ConfiguredWeapon : profile.MainWeapon;
                if (gun.Definition == null || installations.Length > 0 && (string.IsNullOrWhiteSpace(gun.Id) ||
                    !ids.Add(gun.Id)))
                    throw new InvalidOperationException($"Invalid gun installation on {name}");
                gun.State = new WeaponState(gun.Definition);
            }
            if (mount != null)
            {
                turretShapeParent = transform.Find("R2 physical outline");
                if (turretShapeParent != null)
                    turretShapes = new[] { CaptureTurretShape("Girod casting"), CaptureTurretShape("Cupola") };
            }
            Armor = new ArmorModel(transform);
            if (armorBindings.Length > 0)
            {
                foreach (var binding in armorBindings)
                {
                    var visual = binding.Surface;
                    foreach (var gun in guns)
                        if (visual.transform == gun.ElevatingPart && gun.RecoilSurface != null)
                        {
                            visual = gun.RecoilSurface;
                            break;
                        }
                    Armor.Add(new ArmorSurface(this, visual, (_, _, _) => binding.Plate));
                }
            }
            else if (mount != null && profile.Id == RenaultFTArmor.ProfileId)
                RenaultFTArmor.Bind(this, Armor);
            else if (mount == null && GetComponentInChildren<CombatHitZone>() is { } studyZone &&
                     transform.Find("Metal study target") is { } study &&
                     study.TryGetComponent<MeshFilter>(out var studyMesh))
            {
                var plate = new ArmorPlate(studyZone.Label, studyZone.ProtectionAt(transform.forward));
                Armor.Add(new ArmorSurface(this, studyMesh, (_, _, _) => plate));
            }
            renders = GetComponentsInChildren<Renderer>();
            foreach (var renderer in renders)
            {
                var matrix = transform.worldToLocalMatrix * renderer.localToWorldMatrix;
                var bounds = renderer.localBounds;
                var extent = bounds.extents;
                var top = matrix.MultiplyPoint3x4(bounds.center).y + Mathf.Abs(matrix.m10) * extent.x +
                          Mathf.Abs(matrix.m11) * extent.y + Mathf.Abs(matrix.m12) * extent.z;
                indicatorHeight = Mathf.Max(indicatorHeight, top);
            }
            burn = new MaterialPropertyBlock();
            burn.SetColor("_BaseColor", new Color(.20f, .19f, .17f, 1));
            Damage = new VehicleDamageState(profile);
            Layout = new DamageLayout(profile, transform, mount == null ? null : mount.Turret);
            Damage.Destroyed += Burn;
            Damage.FireDamage += loss => World?.ReportFire(this, loss);
        }

        internal void CycleOptics()
        {
            if (guns.Length > 1) focus = (focus + 1) % guns.Length;
        }

        public void Attach(CombatWorld world)
        {
            if (World == world) return;
            if (World != null) World.Unregister(this);
            World = world;
            if (World != null) World.Register(this);
        }

        private void OnDestroy()
        {
            Attach(null);
            if (turretDebris != null) Destroy(turretDebris);
        }

        public void ConfigureSighting(params MeshFilter[] meshes) => sightingMeshes = meshes;

        internal void SetBattleVisible(bool visible)
        {
            if (BattleVisible == visible) return;
            BattleVisible = visible;
            foreach (var renderer in renders)
                renderer.forceRenderingOff = !visible;
            World?.SetActorVisible(this, visible);
        }

        private void Update()
        {
            Advance(Time.deltaTime);
            if ((!IsDestroyed && Damage.FireRemaining <= 0f) || !BattleVisible || World == null) return;
            smokeTimer -= Time.deltaTime;
            if (smokeTimer > 0f || Time.deltaTime <= 0f) return;
            smokeTimer = .22f;
            if (IsDestroyed) World.WreckSmoke(transform.position + transform.up * 1.6f);
            else World.FireEffect(FirePoint());
        }

        internal void Advance(float seconds)
        {
            Damage.Tick(seconds);
            foreach (var gun in guns) gun.State.Tick(seconds);
            exposure = Mathf.Max(0f, exposure - seconds);
        }

        public bool Repair()
        {
            if (!Damage.Repair()) return false;
            RepairedUntil = Time.time + 1.7f;
            return true;
        }

        public bool Extinguish() => Damage.Extinguish();

        public float DriveFactor(ModuleId side)
        {
            if (IsDestroyed) return 0f;
            return Damage.Factor(ModuleId.Engine) * Damage.Factor(ModuleId.FuelTank) * Damage.Factor(side) *
                   Damage.CrewEfficiency(CrewRole.Driver);
        }

        public void Control(WeaponCommand command, float seconds) => Control(command, seconds, Vector3.zero);

        internal bool CanOperate(GunMount gun) => !Damage.IsDestroyed && Damage.HasCrew &&
            Damage.Factor(gun.GunModule) > 0f &&
            (gun.FireTolerance == 0f || Damage.Factor(gun.TraverseModule) > 0f &&
                Damage.CrewEfficiency(CrewRole.Gunner, gun.Id) > 0f &&
                Damage.CrewEfficiency(CrewRole.Loader, gun.Id) > 0f);

        internal ShotSpread Control(WeaponCommand command, float seconds, Vector3 viewNormal,
            Func<GunMount, bool> canRelease = null)
        {
            if (IsDestroyed || seconds <= 0f) return default;
            foreach (var gun in guns) ControlGun(gun, command, seconds, viewNormal, canRelease);
            return Mount == null ? default : Mount.AimSpread;
        }

        private void ControlGun(GunMount gun, WeaponCommand command, float seconds, Vector3 viewNormal,
            Func<GunMount, bool> canRelease)
        {
            var state = gun.State;
            var gunner = Damage.CrewEfficiency(CrewRole.Gunner, gun.Id);
            var aimFactor = gunner * Damage.Factor(gun.GunModule);
            var traverse = Damage.Factor(gun.TraverseModule);
            state.Select(command.SelectSlot);
            var ammunition = state.SelectedAmmo;
            var aimPoint = AimBeyondBarrel(gun, command.AimPoint);
            var aim = ProjectileTrajectory.Elevate(gun.Muzzle.position, aimPoint, ammunition);
            gun.Aim(gun.Definition, aim, aimFactor * traverse, seconds,
                gun.FireTolerance > 0f ? aimFactor * traverse : aimFactor);
            var damaged = Damage.Condition(gun.GunModule) == ModuleCondition.Damaged;
            state.Aim(seconds, body == null ? 0f : body.linearVelocity.magnitude,
                body == null ? 0f : body.angularVelocity.magnitude, gun.YawRate, gun.PitchRate, damaged, gunner);

            var direction = gun.Direction;
            var muzzle = gun.Muzzle.position;
            var fire = command.Fire && gun.Group == ArmamentGroup.Main;
            var corrected = ProjectileTrajectory.Elevate(muzzle, AimBeyondBarrel(gun, command.AimPoint), ammunition);
            gun.Readiness = !CanOperate(gun) ? GunReadiness.Disabled :
                state.Remaining == 0 ? GunReadiness.Empty :
                gun.FireTolerance > 0f && !gun.Fits(corrected) ? GunReadiness.OutsideSector :
                state.Reload > 0f ? GunReadiness.Reloading :
                gun.FireTolerance > 0f && Vector3.Angle(direction, corrected - muzzle) > gun.FireTolerance
                    ? GunReadiness.Aiming : GunReadiness.Ready;
            var origin = muzzle;
            if (World != null && gun.Readiness == GunReadiness.Ready &&
                World.FindMuzzleObstruction(this, gun, direction, out origin) is { } obstruction)
            {
                gun.Readiness = GunReadiness.Obstructed;
                if (fire) Report(new Impact(obstruction), null);
            }

            // Используем один снимок разброса до отдачи для выстрела и HUD.
            var spread = new ShotSpread(origin, direction, command.AimPoint, viewNormal, ammunition, state.Spread);
            gun.AimSpread = spread;
            if (World != null && gun.Readiness == GunReadiness.Ready &&
                (gun.FireTolerance > 0f || origin != muzzle) &&
                World.FindMuzzleObstruction(this, gun, state.PreviewDirection(spread), out origin)
                    is { } dispersedObstruction)
            {
                gun.Readiness = GunReadiness.Obstructed;
                if (fire) Report(new Impact(dispersedObstruction), null);
            }

            if (World == null || gun.Readiness != GunReadiness.Ready || !fire ||
                canRelease != null && !canRelease(gun)) return;
            var loading = Damage.CrewEfficiency(CrewRole.Loader, gun.Id) * Damage.Factor(gun.RackModule);
            if (!state.TryFire(spread, true, damaged, out var shotDirection, loading)) return;
            Shots++;
            gun.Readiness = GunReadiness.Reloading;
            LastShotPosition = origin;
            LastShotDirection = shotDirection;
            exposure = profile.ConcealmentRecovery;
            World.Launch(this, ammunition, origin, shotDirection);
            gun.Kick();
        }

        private static Vector3 AimBeyondBarrel(GunMount gun, Vector3 target)
        {
            var pivot = gun.ElevatingPart.position;
            var offset = target - pivot;
            var length = Vector3.Distance(pivot, gun.Muzzle.position);
            if (offset.sqrMagnitude < .0001f || offset.sqrMagnitude > length * length * 1.44f)
                return target;
            return pivot + offset.normalized * (2.5f * length);
        }

        private void Burn()
        {
            foreach (var renderer in renders)
                if (renderer is MeshRenderer)
                    renderer.SetPropertyBlock(burn);
            foreach (var gun in guns) gun.SetRecoilAppearance(burn);
            if (Damage.Cause == DestructionCause.Ammunition)
            {
                if (turretShapes != null) DetachTurret();
                else if (BattleVisible) World?.Detonation(transform.position + transform.up * 1.4f);
            }
            if (BattleVisible) World?.WreckSmoke(transform.position + transform.up * 1.4f);
        }

        public void ResetCombat()
        {
            if (turretDebris != null)
            {
                mount.Turret.SetParent(turretParent, false);
                mount.Turret.SetLocalPositionAndRotation(turretPosition, turretRotation);
                foreach (var shape in turretShapes)
                {
                    shape.Part.SetParent(turretShapeParent, false);
                    shape.Part.SetLocalPositionAndRotation(shape.Attached.position, shape.Attached.rotation);
                }
                turretDebris.SetActive(false);
                Destroy(turretDebris);
                turretDebris = null;
            }
            Damage.Reset();
            foreach (var gun in guns)
            {
                gun.State.Reset();
                gun.ResetPose();
                gun.SetRecoilAppearance(null);
                gun.AimSpread = default;
                gun.Readiness = GunReadiness.Aiming;
            }
            foreach (var r in renders)
                if (r is MeshRenderer)
                    r.SetPropertyBlock(null);
            Shots = 0;
            FeedbackUntil = RepairedUntil = 0f;
            LastImpact = default;
            LastReceivedImpact = default;
            LastZone = null;
            LastShotPosition = LastShotDirection = Vector3.zero;
            smokeTimer = exposure = 0f;
        }

        public Impact Receive(Shot shot, CombatHitZone zone, Vector3 normal)
        {
            var result = Damage.Apply(shot, zone.ProtectionAt(normal), Vector3.Dot(-shot.Direction, normal),
                zone.Module);
            return result.Describe(this, shot.Ammunition.Label, zone.Label);
        }

        internal Impact Receive(Shot shot, ArmorPlate plate, float facing, ModuleId module)
        {
            var result = Damage.Apply(shot, plate.Millimeters, facing, module);
            return result.Describe(this, shot.Ammunition.Label, plate.Label);
        }

        internal Impact Receive(Shot shot, CombatContact contact, float facing,
            HashSet<(CombatVehicle, ArmorPlate)> crossed)
        {
            var resistance = new ArmorResistance(contact.Plate.Millimeters, facing, shot.Ammunition.Penetration);
            components.Clear();
            if (resistance.Outcome == HitOutcome.Penetration && !IsDestroyed)
                Layout.Collect(contact.Point + shot.Direction * .001f, shot.Direction,
                    Layout.Reach(shot.Ammunition, resistance), components);
            return Damage.Apply(shot, resistance, ModuleId.None, components, crossed, this)
                .Describe(this, shot.Ammunition.Label, contact.Plate.Label);
        }

        internal string ModuleLabel(ModuleId module)
        {
            foreach (var spec in profile.Modules)
                if (spec.Id == module) return spec.Label;
            return "";
        }

        internal void Received(Impact impact) => LastReceivedImpact = impact;

        internal bool OwnsCameraObstacle(Transform part) =>
            part.IsChildOf(transform) || turretDebris != null && part.IsChildOf(turretDebris.transform);

        private Vector3 FirePoint()
        {
            foreach (var spec in profile.Modules)
                if (spec.Id == Damage.BurningModule && spec.Volumes.Length > 0)
                {
                    var box = spec.Volumes[0];
                    return Layout.Matrix(box).MultiplyPoint3x4(box.Center) + transform.up * .55f;
                }
            return transform.position + transform.up;
        }

        private TurretShape CaptureTurretShape(string name)
        {
            var part = turretShapeParent.Find(name);
            var turret = mount.Turret;
            return new TurretShape
            {
                Part = part,
                Attached = new Pose(part.localPosition, part.localRotation),
                Detached = new Pose(turret.InverseTransformPoint(part.position),
                    Quaternion.Inverse(turret.rotation) * part.rotation)
            };
        }

        private void DetachTurret()
        {
            var turret = mount.Turret;
            turretParent = turret.parent;
            turretPosition = turret.localPosition;
            turretRotation = turret.localRotation;
            turretDebris = new GameObject("Detached turret");
            turretDebris.transform.SetPositionAndRotation(turret.position, turret.rotation);
            turret.SetParent(turretDebris.transform, true);
            var debris = turretDebris.AddComponent<Rigidbody>();
            // Передаём штатный контур отливки и люка. На корпусе прежние опоры башни больше не остаются.
            foreach (var shape in turretShapes)
            {
                shape.Part.SetParent(turretDebris.transform, false);
                shape.Part.SetLocalPositionAndRotation(shape.Detached.position, shape.Detached.rotation);
            }
            debris.mass = profile.TurretDebrisMass;
            debris.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            debris.linearVelocity = (body == null ? Vector3.zero : body.GetPointVelocity(turret.position)) +
                (transform.up + transform.right * .32f) * profile.TurretLaunchSpeed;
            debris.angularVelocity = (transform.forward + transform.right * .33f) * profile.TurretSpin;
            if (BattleVisible) World?.Detonation(turret.position);
        }

        internal void Report(Impact impact, string zone)
        {
            LastImpact = impact;
            LastZone = zone;
            FeedbackUntil = Time.time + 2.4f;
        }
    }
}
