using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Penetration.Combat
{
    public sealed class VehicleDamageState
    {
        private struct ModuleState
        {
            internal float Integrity, Recovery, Protection;
        }

        private readonly TankCombatProfile profile;
        private readonly ModuleState[] modules;
        private readonly float[] crew;
        private readonly Dictionary<ModuleId, int> indices = new();
        private readonly HashSet<int> processed = new();
        private float fireRate, fireFraction;
        private ModuleId burningModule;

        public event Action Destroyed;
        internal event Action<int> FireDamage;
        public DestructionCause Cause { get; private set; }
        public int Health { get; private set; }
        public int Maximum => profile.Health;
        public bool IsDestroyed => Cause != DestructionCause.None;
        public float RepairRemaining { get; private set; }
        public float FireRemaining { get; private set; }
        public float ExtinguisherRemaining { get; private set; }
        internal ModuleId BurningModule => burningModule;
        public bool HasCrew { get; private set; }

        public VehicleDamageState(TankCombatProfile profile)
        {
            this.profile = profile;
            modules = new ModuleState[profile.Modules.Length];
            crew = new float[profile.Crew.Length];
            for (var index = 0; index < modules.Length; index++) indices.Add(profile.Modules[index].Id, index);
            Reset();
        }

        public ModuleCondition Condition(ModuleId module) => indices.TryGetValue(module, out var index)
            ? Condition(index) : ModuleCondition.Sound;
        public float Integrity(ModuleId module) => indices.TryGetValue(module, out var index) ? modules[index].Integrity : 0f;
        public float Recovery(ModuleId module) => indices.TryGetValue(module, out var index) ? modules[index].Recovery : 0f;
        public float CrewIntegrity(int index) => crew[index];

        private ModuleCondition Condition(int index)
        {
            var integrity = modules[index].Integrity;
            var spec = profile.Modules[index];
            return integrity <= spec.CriticalAt ? ModuleCondition.Critical :
                integrity <= spec.DamagedAt ? ModuleCondition.Damaged : ModuleCondition.Sound;
        }

        public float Factor(ModuleId module)
        {
            if (!indices.TryGetValue(module, out var index)) return 1f;
            var spec = profile.Modules[index];
            return Condition(index) switch
            {
                ModuleCondition.Critical => spec.CriticalFactor,
                ModuleCondition.Damaged => spec.DamagedFactor,
                _ => 1f
            };
        }

        public float CrewEfficiency(CrewRole role, string installation = null)
        {
            if (!HasCrew) return 0f;
            if (crew.Length == 0) return 1f;
            var best = 0f;
            for (var index = 0; index < crew.Length; index++)
                if ((profile.Crew[index].Roles & role) != 0 &&
                    (string.IsNullOrEmpty(installation) || profile.Crew[index].InstallationId == installation))
                    best = Mathf.Max(best, crew[index] / profile.Crew[index].Integrity);
            if (!string.IsNullOrEmpty(installation) && best <= 0f) return 0f;
            return Mathf.Lerp(profile.MinimumCrewEfficiency, 1f, best);
        }

        public Impact Apply(Shot shot, float protection, float facing, ModuleId module) =>
            Apply(shot, new ArmorResistance(protection, facing, shot.Ammunition.Penetration), module, null, null);

        internal Impact Apply(Shot shot, ArmorResistance resistance, ModuleId direct,
            IReadOnlyList<DamageContact> contacts, HashSet<(CombatVehicle, ArmorPlate)> crossed, CombatVehicle owner = null)
        {
            if (IsDestroyed || !processed.Add(shot.Id)) return new Impact(HitOutcome.Blocked);
            if (resistance.Outcome != HitOutcome.Penetration) return new Impact(resistance.Outcome);
            var before = Health;
            Health -= Mathf.Min(Health, Mathf.Max(0, shot.Ammunition.Damage));
            StringBuilder description = null;
            var primary = direct;
            if (direct != ModuleId.None)
                Record(direct.ToString(), DamageModule(direct, shot.Ammunition.ModuleDamage));
            if (contacts != null)
                foreach (var hit in contacts)
                {
                    if (hit.Crew)
                    {
                        Record(profile.Crew[hit.Index].Label, DamageCrew(hit.Index, shot.Ammunition.CrewDamage));
                        continue;
                    }
                    var spec = profile.Modules[hit.Index];
                    if (spec.Id == direct || AlreadyHit(spec.Id)) continue;
                    var damage = DamageModule(spec.Id, shot.Ammunition.ModuleDamage);
                    if (damage > 0f && primary == ModuleId.None) primary = spec.Id;
                    Record(spec.Label, damage);
                }
            if (Health == 0 && !IsDestroyed) Destroy(DestructionCause.Hull);
            return new Impact(IsDestroyed ? HitOutcome.Destroyed : HitOutcome.Penetration, before - Health,
                primary, Condition(primary), components: description?.ToString(), cause: Cause);

            bool AlreadyHit(ModuleId module)
            {
                if (crossed == null) return false;
                foreach (var (victim, plate) in crossed)
                    if (victim == owner && plate.Module == module) return true;
                return false;
            }

            void Record(string name, float amount)
            {
                if (amount <= 0f) return;
                description ??= new StringBuilder();
                if (description.Length > 0) description.Append(", ");
                description.Append(name).Append(" −").Append(amount.ToString("0"));
            }
        }

        public float DamageModule(ModuleId module, float amount)
        {
            if (IsDestroyed || amount <= 0f || !indices.TryGetValue(module, out var index)) return 0f;
            ref var state = ref modules[index];
            var spec = profile.Modules[index];
            var before = Condition(index);
            var integrity = state.Integrity;
            var floor = state.Protection > 0f ? Mathf.Min(integrity, spec.CriticalAt + .01f) : 0f;
            state.Integrity = Mathf.Max(floor, integrity - amount);
            if (Condition(index) == ModuleCondition.Critical)
            {
                if (before != ModuleCondition.Critical)
                {
                    state.Recovery = spec.RecoverySeconds;
                    if (spec.OnCritical == CriticalEffect.Fire && FireRemaining <= 0f)
                    {
                        FireRemaining = spec.FireDuration;
                        fireRate = spec.FireDamagePerSecond;
                        burningModule = module;
                    }
                }
                else if (spec.OnCritical == CriticalEffect.Detonation && state.Integrity <= 0f)
                    Destroy(DestructionCause.Ammunition);
            }
            return integrity - state.Integrity;
        }

        public float DamageCrew(int index, float amount)
        {
            if (amount <= 0f) return 0f;
            var before = crew[index];
            crew[index] = Mathf.Max(0f, before - amount);
            HasCrew = Array.Exists(crew, integrity => integrity > 0f);
            return before - crew[index];
        }

        public void Tick(float seconds)
        {
            if (IsDestroyed || seconds <= 0f) return;
            RepairRemaining = Mathf.Max(0f, RepairRemaining - seconds);
            ExtinguisherRemaining = Mathf.Max(0f, ExtinguisherRemaining - seconds);
            for (var index = 0; index < modules.Length; index++)
            {
                ref var state = ref modules[index];
                state.Protection = Mathf.Max(0f, state.Protection - seconds);
                if (state.Recovery <= 0f) continue;
                state.Recovery = Mathf.Max(0f, state.Recovery - seconds);
                if (state.Recovery > 0f) continue;
                state.Integrity = profile.Modules[index].RecoverTo;
                state.Protection = profile.Modules[index].RecoveryProtection;
            }
            if (FireRemaining <= 0f) return;
            fireFraction += Mathf.Min(seconds, FireRemaining) * fireRate;
            FireRemaining = Mathf.Max(0f, FireRemaining - seconds);
            var whole = Mathf.FloorToInt(fireFraction);
            fireFraction -= whole;
            var loss = Mathf.Min(Health, whole);
            Health -= loss;
            if (Health == 0) Destroy(DestructionCause.Fire);
            if (FireRemaining == 0f) StopFire();
            if (loss > 0) FireDamage?.Invoke(loss);
        }

        public bool Repair()
        {
            if (IsDestroyed || RepairRemaining > 0f) return false;
            var repaired = false;
            for (var index = 0; index < modules.Length; index++)
            {
                var spec = profile.Modules[index];
                if (modules[index].Integrity >= spec.Integrity) continue;
                modules[index] = new ModuleState { Integrity = spec.Integrity, Protection = spec.RecoveryProtection };
                repaired = true;
            }
            if (repaired) RepairRemaining = profile.RepairCooldown;
            return repaired;
        }

        public bool Extinguish()
        {
            if (IsDestroyed || FireRemaining <= 0f || ExtinguisherRemaining > 0f) return false;
            StopFire();
            ExtinguisherRemaining = profile.ExtinguisherCooldown;
            return true;
        }

        private void StopFire()
        {
            FireRemaining = fireRate = fireFraction = 0f;
            burningModule = ModuleId.None;
        }

        private void Destroy(DestructionCause cause)
        {
            Health = 0;
            Cause = cause;
            StopFire();
            Destroyed?.Invoke();
        }

        public void Reset()
        {
            Health = Maximum;
            Cause = DestructionCause.None;
            RepairRemaining = ExtinguisherRemaining = 0f;
            StopFire();
            processed.Clear();
            for (var index = 0; index < modules.Length; index++)
                modules[index] = new ModuleState { Integrity = profile.Modules[index].Integrity };
            for (var index = 0; index < crew.Length; index++) crew[index] = profile.Crew[index].Integrity;
            HasCrew = true;
        }
    }
}
