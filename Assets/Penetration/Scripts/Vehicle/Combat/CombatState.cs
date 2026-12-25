using System;
using UnityEngine;

namespace Penetration.Combat
{
    public sealed class WeaponState
    {
        private readonly WeaponDefinition definition;
        private readonly int[] counts;
        private readonly System.Random random;
        private Vector2? nextSample;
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

        public void Aim(float seconds, float speed, float hullTurn, float turretTurn, float gunTurn, bool damaged,
            float accuracy = 1f)
        {
            settledSpread = Mathf.Min(definition.MaximumSpread,
                (definition.MinimumSpread + (damaged ? definition.DamagedSpread : 0f)) / Mathf.Max(.05f, accuracy));
            var target = Mathf.Min(definition.MaximumSpread, settledSpread + Mathf.Abs(speed) * definition.MoveSpread +
                Mathf.Abs(hullTurn) * definition.HullTurnSpread + Mathf.Abs(turretTurn) * definition.TraverseSpread +
                Mathf.Abs(gunTurn) * definition.PitchSpread);
            Spread = Mathf.Max(target, Mathf.MoveTowards(Spread, target, definition.Recovery * Mathf.Max(0f, seconds)));
        }

        internal bool TryFire(ShotSpread spread, bool permitted, bool damaged, out Vector3 direction,
            float loading = 1f)
        {
            direction = spread.Direction;
            if (!permitted || !Loaded || spread.Radius <= 0f)
                return false;
            direction = PreviewDirection(spread);
            nextSample = null;
            counts[Selected]--;
            ReloadDuration = Reload = definition.ReloadSeconds * (damaged ? definition.DamagedReloadFactor : 1f) /
                                       Mathf.Max(.05f, loading);
            Spread = Mathf.Min(definition.MaximumSpread, Spread + definition.ShotBloom);
            return true;
        }

        internal Vector3 PreviewDirection(ShotSpread spread)
        {
            nextSample ??= new Vector2((float)random.NextDouble(), (float)random.NextDouble());
            var stability = 1f - Mathf.InverseLerp(settledSpread, definition.MaximumSpread, Spread);
            var exponent = 1f + definition.SettledCenterBias * stability;
            var close = 1f - Mathf.InverseLerp(definition.CloseFocusRange / 3f, definition.CloseFocusRange, spread.Travel);
            var closeFocus = definition.CloseFocusChance * close * stability * stability * stability;
            var sample = nextSample.Value.x;
            var inCore = sample < closeFocus;
            var percentile = inCore ? sample / closeFocus : (sample - closeFocus) / (1f - closeFocus);
            // На полном сведении вблизи часть выстрелов ложится плотнее вокруг центра.
            var radius = Mathf.Sqrt(1f - Mathf.Pow(1f - percentile, 1f / exponent));
            if (inCore) radius *= definition.CloseFocusRadius;
            var theta = nextSample.Value.y * 2f * Mathf.PI;
            var offset = .999f * radius * new Vector2(Mathf.Cos(theta), Mathf.Sin(theta));
            return spread.LaunchDirection(offset, SelectedAmmo);
        }

        public void Reset()
        {
            nextSample = null;
            Selected = 0;
            for (var index = 0; index < counts.Length; index++)
                counts[index] = definition.Slot(index).Capacity;
            Reload = 0f;
            ReloadDuration = definition.ReloadSeconds;
            Spread = settledSpread = definition.MinimumSpread;
        }
    }
}
