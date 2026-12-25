using System;
using System.Collections.Generic;
using UnityEngine;

namespace Penetration.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatVehicle : MonoBehaviour
    {
        [SerializeField] private TankCombatProfile profile;
        [SerializeField] private GunMount mount;
        [SerializeField] private MeshFilter[] sightingMeshes = Array.Empty<MeshFilter>();
        [SerializeField] private ArmorBinding[] armorBindings = Array.Empty<ArmorBinding>();
        [SerializeField] private string label = "Renault FT";
        internal ArmorModel Armor { get; private set; }
        internal DamageLayout Layout { get; private set; }
        private readonly List<DamageContact> components = new();
        private Rigidbody body;
        private Renderer[] renders;
        private MaterialPropertyBlock burn;
        private float indicatorHeight;
        private float smokeTimer;
        private Transform turretParent;
        private Vector3 turretPosition;
        private Quaternion turretRotation;
        private GameObject turretDebris;
        public TankCombatProfile Profile => profile;
        public string Label => label;
        internal string ModelName => mount == null ? "Учебная мишень" :
            string.IsNullOrEmpty(profile.ModelName) ? label : profile.ModelName;
        internal Vector3 IndicatorAnchor => transform.TransformPoint(Vector3.up * indicatorHeight) + Vector3.up * .18f;
        public GunMount Mount => mount;
        public CombatWorld World { get; private set; }
        public VehicleDamageState Damage { get; private set; }
        public WeaponState Weapon { get; private set; }
        public int Shots { get; private set; }
        public Impact LastImpact { get; private set; }
        public Impact LastReceivedImpact { get; private set; }
        public string LastZone { get; private set; }
        public float FeedbackUntil { get; private set; }
        public float RepairedUntil { get; private set; }
        public Vector3 LastShotPosition { get; private set; }
        public Vector3 LastShotDirection { get; private set; }
        public bool CanFire => !Damage.IsDestroyed && Damage.HasCrew && Damage.Factor(ModuleId.Gun) > 0f;
        public float RepairNormalized => Damage.RepairRemaining / profile.RepairCooldown;
        public bool IsDestroyed => Damage != null && Damage.IsDestroyed;
        internal MeshFilter[] SightingMeshes => sightingMeshes;
        internal bool BattleVisible { get; private set; } = true;
        internal Vector3 PhysicsPosition => body != null ? body.position : transform.position;
        internal Quaternion PhysicsRotation => body != null ? body.rotation : transform.rotation;

        public void Configure(TankCombatProfile data, GunMount gunMount, string displayName)
        {
            profile = data;
            mount = gunMount;
            label = displayName;
        }

        private void Awake()
        {
            if (profile == null || !profile.IsValid())
                throw new InvalidOperationException($"Invalid combat profile on {name}");
            body = GetComponent<Rigidbody>();
            Armor = new ArmorModel(transform);
            if (armorBindings.Length > 0)
            {
                foreach (var binding in armorBindings)
                    Armor.Add(new ArmorSurface(this, binding.Surface, (_, _, _) => binding.Plate));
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
            Weapon = new WeaponState(profile.MainWeapon);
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
            Weapon.Tick(seconds);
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

        internal ShotSpread Control(WeaponCommand command, float seconds, Vector3 viewNormal)
        {
            if (IsDestroyed || seconds <= 0f) return default;
            var gunner = Damage.CrewEfficiency(CrewRole.Gunner);
            var aimFactor = gunner * Damage.Factor(ModuleId.Gun);
            Weapon.Select(command.SelectSlot);
            var aim = ProjectileTrajectory.Elevate(mount.Muzzle.position, command.AimPoint, Weapon.SelectedAmmo);
            mount.Aim(profile.MainWeapon, aim, aimFactor * Damage.Factor(ModuleId.Traverse), seconds, aimFactor);
            var damaged = Damage.Condition(ModuleId.Gun) == ModuleCondition.Damaged;
            Weapon.Aim(seconds, body == null ? 0f : body.linearVelocity.magnitude,
                body == null ? 0f : body.angularVelocity.magnitude, mount.YawRate, mount.PitchRate, damaged, gunner);

            var direction = mount.Direction;
            var muzzle = mount.Muzzle.position;
            var ammunition = Weapon.SelectedAmmo;
            // Используем один снимок разброса до отдачи для выстрела и HUD.
            var spread = new ShotSpread(muzzle, direction, command.AimPoint, viewNormal, ammunition, Weapon.Spread);
            if (!command.Fire || World == null || !CanFire || !Weapon.Loaded) return spread;
            if (World.FindMuzzleObstruction(this, mount.ElevatingPart.position, muzzle, direction) is { } obstruction)
            {
                Report(new Impact(obstruction), null);
                return spread;
            }

            var loading = Damage.CrewEfficiency(CrewRole.Loader) * Damage.Factor(ModuleId.AmmoRack);
            if (!Weapon.TryFire(spread, true, damaged, out var shotDirection, loading)) return spread;
            Shots++;
            LastShotPosition = muzzle;
            LastShotDirection = shotDirection;
            World.Launch(this, ammunition, muzzle, shotDirection);
            mount.Kick();
            return spread;
        }

        private void Burn()
        {
            foreach (var renderer in renders)
                if (renderer is MeshRenderer)
                    renderer.SetPropertyBlock(burn);
            mount?.SetRecoilAppearance(burn);
            if (Damage.Cause == DestructionCause.Ammunition && mount != null) DetachTurret();
            if (BattleVisible) World?.WreckSmoke(transform.position + transform.up * 1.4f);
        }

        public void ResetCombat()
        {
            if (turretDebris != null)
            {
                mount.Turret.SetParent(turretParent, false);
                mount.Turret.SetLocalPositionAndRotation(turretPosition, turretRotation);
                turretDebris.SetActive(false);
                Destroy(turretDebris);
                turretDebris = null;
            }
            Damage.Reset();
            Weapon.Reset();
            mount?.ResetPose();
            foreach (var r in renders)
                if (r is MeshRenderer)
                    r.SetPropertyBlock(null);
            mount?.SetRecoilAppearance(null);
            Shots = 0;
            FeedbackUntil = RepairedUntil = 0f;
            LastImpact = default;
            LastReceivedImpact = default;
            LastZone = null;
            LastShotPosition = LastShotDirection = Vector3.zero;
            smokeTimer = 0f;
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

        private void DetachTurret()
        {
            var turret = mount.Turret;
            turretParent = turret.parent;
            turretPosition = turret.localPosition;
            turretRotation = turret.localRotation;
            turretDebris = new GameObject("Detached turret");
            turretDebris.transform.SetPositionAndRotation(turret.position, transform.rotation);
            turret.SetParent(turretDebris.transform, true);
            var collider = turretDebris.AddComponent<BoxCollider>();
            collider.size = profile.TurretDebrisSize;
            collider.center = new Vector3(0f, collider.size.y * .65f, 0f);
            var debris = turretDebris.AddComponent<Rigidbody>();
            debris.mass = profile.TurretDebrisMass;
            debris.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            debris.linearVelocity = (body == null ? Vector3.zero : body.linearVelocity) +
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
