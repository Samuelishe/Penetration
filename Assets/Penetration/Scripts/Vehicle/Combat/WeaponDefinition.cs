using System;
using UnityEngine;

namespace Penetration.Combat
{
    [CreateAssetMenu(menuName = "Penetration/Combat/Weapon")]
    public sealed class WeaponDefinition : ScriptableObject
    {
        public string Id, Label;
        public float YawSpeed = 38f, PitchSpeed = 24f;
        public float MinimumYaw = -180f, MaximumYaw = 180f;
        public float Depression = 7f, Elevation = 28f;
        public float ReloadSeconds = 1.85f;
        public float MinimumSpread = .20f, MaximumSpread = 2.4f, Recovery = 1.35f, ShotBloom = 1.45f;
        [Min(0f)] public float SettledCenterBias = 1.25f;
        [Range(0f, .95f)] public float CloseFocusChance;
        [Range(.01f, 1f)] public float CloseFocusRadius = .09f;
        [Min(1f)] public float CloseFocusRange = 36f;
        public float MoveSpread = .26f, HullTurnSpread = .50f, TraverseSpread = .017f, PitchSpread = .020f;
        public float DamagedSpread = .55f, DamagedReloadFactor = 1.30f;
        [SerializeField] private Ammunition[] slots = Array.Empty<Ammunition>();

        public int SlotCount => slots.Length;
        public Ammunition Slot(int index) => slots[index];

        public void SetSlots(params Ammunition[] values) => slots = (Ammunition[])values.Clone();

        public bool IsValid()
        {
            if (string.IsNullOrWhiteSpace(Id) || slots == null || slots.Length is < 1 or > 3 ||
                !CombatNumbers.Positive(YawSpeed) || !CombatNumbers.Positive(PitchSpeed) ||
                !float.IsFinite(MinimumYaw) || !float.IsFinite(MaximumYaw) ||
                MinimumYaw < -180f || MaximumYaw > 180f || MinimumYaw >= MaximumYaw ||
                !CombatNumbers.Nonnegative(Depression) || Depression > 89f ||
                !CombatNumbers.Nonnegative(Elevation) || Elevation > 89f ||
                !CombatNumbers.Positive(ReloadSeconds) || !CombatNumbers.Positive(MinimumSpread) ||
                !CombatNumbers.Positive(MaximumSpread) || MaximumSpread < MinimumSpread || MaximumSpread >= 45f ||
                !CombatNumbers.Nonnegative(SettledCenterBias) || SettledCenterBias > 8f ||
                !CombatNumbers.Nonnegative(CloseFocusChance) || CloseFocusChance > .95f ||
                !CombatNumbers.Positive(CloseFocusRadius) || CloseFocusRadius > 1f ||
                !CombatNumbers.Positive(CloseFocusRange) ||
                !CombatNumbers.Positive(Recovery) || !CombatNumbers.Nonnegative(ShotBloom) ||
                !CombatNumbers.Nonnegative(MoveSpread) || !CombatNumbers.Nonnegative(HullTurnSpread) ||
                !CombatNumbers.Nonnegative(TraverseSpread) || !CombatNumbers.Nonnegative(PitchSpread) ||
                !CombatNumbers.Nonnegative(DamagedSpread) || !float.IsFinite(DamagedReloadFactor) || DamagedReloadFactor < 1f)
                return false;
            for (var index = 0; index < SlotCount; index++)
            {
                if (!slots[index].IsValid) return false;
                for (var earlier = 0; earlier < index; earlier++)
                    if (slots[index].Id == slots[earlier].Id) return false;
            }
            return true;
        }
    }
}
