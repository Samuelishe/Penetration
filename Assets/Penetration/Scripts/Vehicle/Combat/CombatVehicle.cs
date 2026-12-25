using System;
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
        private Rigidbody body;
        private Renderer[] renders;
        private MaterialPropertyBlock burn;
        private float smokeTimer;
        public TankCombatProfile Profile => profile;
        public string Label => label;
        public GunMount Mount => mount;
        public CombatWorld World { get; private set; }
        public VehicleDamageState Damage { get; private set; }
        public WeaponState Weapon { get; private set; }
        public int Shots { get; private set; }
        public Impact LastImpact { get; private set; }
        public string LastZone { get; private set; }
        public float FeedbackUntil { get; private set; }
        public float RepairedUntil { get; private set; }
        public Vector3 LastShotPosition { get; private set; }
        public Vector3 LastShotDirection { get; private set; }
        public bool CanFire => !Damage.IsDestroyed && Damage.Condition(ModuleId.Gun) != ModuleCondition.Disabled;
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
            burn = new MaterialPropertyBlock();
            burn.SetColor("_BaseColor", new Color(.20f, .19f, .17f, 1));
            Damage = new VehicleDamageState(profile);
            Damage.Destroyed += Burn;
            Weapon = new WeaponState(profile.MainWeapon);
        }

        public void Attach(CombatWorld world)
        {
            if (World == world) return;
            if (World != null) World.Unregister(this);
            World = world;
            if (World != null) World.Register(this);
        }

        private void OnDestroy() => Attach(null);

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
            if (!IsDestroyed || !BattleVisible || World == null) return;
            smokeTimer -= Time.deltaTime;
            if (smokeTimer > 0f || Time.deltaTime <= 0f) return;
            smokeTimer = .42f;
            World.WreckSmoke(transform.position + transform.up * 1.6f);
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

        public float DriveFactor(ModuleId side)
        {
            if (IsDestroyed) return 0f;
            var engine = Damage.Condition(ModuleId.Engine) switch
            {
                ModuleCondition.Disabled => profile.DisabledEngine,
                ModuleCondition.Damaged => profile.DamagedEngine,
                _ => 1f
            };
            var track = Damage.Condition(side) switch
            {
                ModuleCondition.Disabled => 0f,
                ModuleCondition.Damaged => profile.DamagedTrack,
                _ => 1f
            };
            return engine * track;
        }

        public void Control(WeaponCommand command, float seconds) => Control(command, seconds, Vector3.zero);

        internal ShotSpread Control(WeaponCommand command, float seconds, Vector3 viewNormal)
        {
            if (IsDestroyed || seconds <= 0f) return default;
            var turn = Damage.Condition(ModuleId.Traverse) switch
            {
                ModuleCondition.Disabled => 0f,
                ModuleCondition.Damaged => profile.DamagedTraverse,
                _ => 1f
            };
            Weapon.Select(command.SelectSlot);
            var aim = ProjectileTrajectory.Elevate(mount.Muzzle.position, command.AimPoint, Weapon.SelectedAmmo);
            mount.Aim(profile.MainWeapon, aim, turn, seconds);
            var damaged = Damage.Condition(ModuleId.Gun) == ModuleCondition.Damaged;
            Weapon.Aim(seconds, body == null ? 0f : body.linearVelocity.magnitude,
                body == null ? 0f : body.angularVelocity.magnitude, mount.YawRate, mount.PitchRate, damaged);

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

            if (!Weapon.TryFire(spread, true, damaged, out var shotDirection)) return spread;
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
            if (BattleVisible) World?.WreckSmoke(transform.position + transform.up * 1.4f);
        }

        public void ResetCombat()
        {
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
            LastZone = null;
            LastShotPosition = LastShotDirection = Vector3.zero;
            smokeTimer = 0f;
        }

        public Impact Receive(Shot shot, CombatHitZone zone, Vector3 normal)
        {
            var result = Damage.Apply(shot, zone.ProtectionAt(normal), Vector3.Dot(-shot.Direction, normal),
                zone.Module);
            return new Impact(result.Outcome, result.Damage, result.Module, result.ModuleState, this);
        }

        internal Impact Receive(Shot shot, ArmorPlate plate, float facing, ModuleId module)
        {
            var result = Damage.Apply(shot, plate.Millimeters, facing, module);
            return new Impact(result.Outcome, result.Damage, result.Module, result.ModuleState, this);
        }

        internal void Report(Impact impact, string zone)
        {
            LastImpact = impact;
            LastZone = zone;
            FeedbackUntil = Time.time + 2.4f;
        }
    }
}
