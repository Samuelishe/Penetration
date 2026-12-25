using System;
using System.Collections.Generic;
using UnityEngine;

namespace Penetration.Combat
{
    public sealed class WeaponState
    {
        private readonly WeaponDefinition definition;
        private readonly int[] counts;
        private readonly System.Random random;
        private float settledSpread;
        public int Selected { get; private set; }
        public int Remaining => counts[Selected];
        public float Reload { get; private set; }
        public float ReloadDuration { get; private set; }
        public float Spread { get; private set; }
        public bool Loaded => Reload <= 0f && Remaining > 0;
        public Ammunition SelectedAmmo => definition.Slot(Selected);

        public WeaponState(WeaponDefinition definition, int? seed = null)
        {
            if (!definition.IsValid()) throw new ArgumentException("Invalid weapon configuration.", nameof(definition));
            this.definition = definition;
            counts = new int[definition.SlotCount];
            random = seed.HasValue ? new System.Random(seed.Value) : new System.Random(Guid.NewGuid().GetHashCode());
            Reset();
        }

        public int Count(int slot) => counts[slot];

        public bool Select(int slot)
        {
            if (slot < 0 || slot >= counts.Length || slot == Selected || counts[slot] == 0)
                return false;
            Selected = slot;
            ReloadDuration = Reload = Mathf.Max(Reload, definition.ReloadSeconds);
            return true;
        }

        public void Tick(float seconds) => Reload = Mathf.Max(0f, Reload - Mathf.Max(0f, seconds));

        public void Aim(float seconds, float speed, float hullTurn, float turretTurn, float gunTurn, bool damaged)
        {
            settledSpread = Mathf.Min(definition.MaximumSpread, definition.MinimumSpread + (damaged ? definition.DamagedSpread : 0f));
            var target = Mathf.Min(definition.MaximumSpread, settledSpread + Mathf.Abs(speed) * definition.MoveSpread +
                Mathf.Abs(hullTurn) * definition.HullTurnSpread + Mathf.Abs(turretTurn) * definition.TraverseSpread +
                Mathf.Abs(gunTurn) * definition.PitchSpread);
            Spread = Mathf.Max(target, Mathf.MoveTowards(Spread, target, definition.Recovery * Mathf.Max(0f, seconds)));
        }

        internal bool TryFire(ShotSpread spread, bool permitted, bool damaged, out Vector3 direction)
        {
            direction = spread.Direction;
            if (!permitted || !Loaded || spread.Radius <= 0f)
                return false;
            var stability = 1f - Mathf.InverseLerp(settledSpread, definition.MaximumSpread, Spread);
            var exponent = 1f + definition.SettledCenterBias * stability;
            var close = 1f - Mathf.InverseLerp(definition.CloseFocusRange / 3f, definition.CloseFocusRange, spread.Travel);
            var closeFocus = definition.CloseFocusChance * close * stability * stability * stability;
            var sample = (float)random.NextDouble();
            var inCore = sample < closeFocus;
            var percentile = inCore ? sample / closeFocus : (sample - closeFocus) / (1f - closeFocus);
            // На полном сведении вблизи часть выстрелов ложится плотнее вокруг центра.
            var radius = Mathf.Sqrt(1f - Mathf.Pow(1f - percentile, 1f / exponent));
            if (inCore) radius *= definition.CloseFocusRadius;
            var theta = (float)random.NextDouble() * 2f * Mathf.PI;
            var offset = .999f * radius * new Vector2(Mathf.Cos(theta), Mathf.Sin(theta));
            direction = spread.LaunchDirection(offset, SelectedAmmo);
            counts[Selected]--;
            ReloadDuration = Reload = definition.ReloadSeconds * (damaged ? definition.DamagedReloadFactor : 1f);
            Spread = Mathf.Min(definition.MaximumSpread, Spread + definition.ShotBloom);
            return true;
        }

        public void Reset()
        {
            Selected = 0;
            for (var index = 0; index < counts.Length; index++)
                counts[index] = definition.Slot(index).Capacity;
            Reload = 0f;
            ReloadDuration = definition.ReloadSeconds;
            Spread = settledSpread = definition.MinimumSpread;
        }
    }

    public sealed class VehicleDamageState
    {
        private readonly TankCombatProfile profile;
        private readonly ModuleCondition[] conditions = new ModuleCondition[(int)ModuleId.Traverse + 1];
        private readonly HashSet<int> processed = new();
        private readonly float[] recovery = new float[(int)ModuleId.Traverse + 1];

        public event Action Destroyed;
        public int Health { get; private set; }
        public int Maximum => profile.Health;
        public bool IsDestroyed => Health == 0;
        public float RepairRemaining { get; private set; }
        public ModuleCondition Condition(ModuleId module) => conditions[(int)module];
        public float Recovery(ModuleId module) => recovery[(int)module];

        public VehicleDamageState(TankCombatProfile profile)
        {
            this.profile = profile;
            Reset();
        }

        public Impact Apply(Shot shot, float protection, float facing, ModuleId module)
        {
            if (IsDestroyed || !processed.Add(shot.Id)) return new Impact(HitOutcome.Blocked);
            facing = Mathf.Clamp01(facing);
            if (facing < ArmorPlate.RicochetCosine) return new Impact(HitOutcome.Ricochet);
            if (shot.Ammunition.Penetration < protection / facing) return new Impact(HitOutcome.Blocked);
            if (module != ModuleId.None) DamageModule(module);
            var loss = Mathf.Min(Health, Mathf.Max(0, shot.Ammunition.Damage));
            Health -= loss;
            if (IsDestroyed) Destroyed?.Invoke();
            return new Impact(IsDestroyed ? HitOutcome.Destroyed : HitOutcome.Penetration, loss,
                module, Condition(module));
        }

        public void DamageModule(ModuleId module)
        {
            var index = (int)module;
            if (IsDestroyed || index == 0) return;
            if (conditions[index] == ModuleCondition.Sound)
                conditions[index] = ModuleCondition.Damaged;
            else
            {
                conditions[index] = ModuleCondition.Disabled;
                recovery[index] = profile.AutomaticRepair;
            }
        }

        public void Tick(float seconds)
        {
            if (IsDestroyed) return;
            seconds = Mathf.Max(0f, seconds);
            RepairRemaining = Mathf.Max(0f, RepairRemaining - seconds);
            for (var index = 1; index < conditions.Length; index++)
            {
                if (conditions[index] != ModuleCondition.Disabled) continue;
                recovery[index] = Mathf.Max(0f, recovery[index] - seconds);
                if (recovery[index] == 0f) conditions[index] = ModuleCondition.Damaged;
            }
        }

        public bool Repair()
        {
            if (IsDestroyed || RepairRemaining > 0f) return false;
            var repaired = false;
            for (var index = 1; index < conditions.Length; index++)
            {
                if (conditions[index] != ModuleCondition.Damaged) continue;
                conditions[index] = ModuleCondition.Sound;
                repaired = true;
            }
            if (repaired) RepairRemaining = profile.RepairCooldown;
            return repaired;
        }

        public void Reset()
        {
            Health = Maximum;
            RepairRemaining = 0f;
            processed.Clear();
            Array.Clear(conditions, 0, conditions.Length);
            Array.Clear(recovery, 0, recovery.Length);
        }
    }
}
