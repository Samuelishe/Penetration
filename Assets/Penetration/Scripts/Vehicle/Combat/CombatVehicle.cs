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
        [SerializeField] private string label = "Renault FT";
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
            renders = GetComponentsInChildren<Renderer>();
            burn = new MaterialPropertyBlock();
            burn.SetColor("_BaseColor", new Color(.20f, .19f, .17f, 1));
            Damage = new VehicleDamageState(profile);
            Damage.Destroyed += Burn;
            Weapon = new WeaponState(profile.MainWeapon);
        }

        public void Attach(CombatWorld world) => World = world;

        private void Update()
        {
            Advance(Time.deltaTime);
            if (!IsDestroyed || World == null) return;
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

        public void Control(WeaponCommand command, float seconds)
        {
            if (IsDestroyed || seconds <= 0f) return;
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

            if (!command.Fire || World == null || !CanFire || !Weapon.Loaded) return;
            var direction = mount.Direction;
            var muzzle = mount.Muzzle.position;
            if (World.FindMuzzleObstruction(this, mount.ElevatingPart.position, muzzle, direction) is { } obstruction)
            {
                Report(new Impact(obstruction), null);
                return;
            }

            var ammunition = Weapon.SelectedAmmo;
            if (!Weapon.TryFire(direction, true, damaged, out var shotDirection)) return;
            Shots++;
            LastShotPosition = muzzle;
            LastShotDirection = shotDirection;
            World.Launch(this, ammunition, muzzle, shotDirection);
            mount.Kick();
        }

        private void Burn()
        {
            foreach (var renderer in renders)
                if (renderer is MeshRenderer)
                    renderer.SetPropertyBlock(burn);
            mount?.SetRecoilAppearance(burn);
            World?.WreckSmoke(transform.position + transform.up * 1.4f);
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
            var result = Damage.Apply(shot, zone.ProtectionAt(normal), Vector3.Dot(-shot.Direction, normal), zone.Module);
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
