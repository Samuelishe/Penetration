using System;
using UnityEngine;

namespace Penetration.Combat
{
    public enum CriticalEffect { None, Fire, Detonation }
    public enum DestructionCause { None, Hull, Fire, Ammunition }
    [Flags] public enum CrewRole { Driver = 1, Gunner = 2, Loader = 4, Commander = 8, Transmission = 16 }
    public enum Compartment { Hull, Turret }

    [Serializable]
    public struct LocalHitBox
    {
        public Compartment Anchor;
        public Vector3 Center, Size;
        internal bool IsValid => CombatNumbers.Positive(Size.x) && CombatNumbers.Positive(Size.y) &&
                                 CombatNumbers.Positive(Size.z) && float.IsFinite(Center.x) &&
                                 float.IsFinite(Center.y) && float.IsFinite(Center.z) && Enum.IsDefined(typeof(Compartment), Anchor);
    }

    [Serializable]
    public sealed class ModuleSpec
    {
        public ModuleId Id;
        public string Label, Purpose;
        public float Integrity, DamagedAt, CriticalAt, RecoverTo, RecoverySeconds, RecoveryProtection;
        [Range(0f, 1f)] public float DamagedFactor = 1f, CriticalFactor = 1f;
        public CriticalEffect OnCritical;
        public float FireDuration, FireDamagePerSecond;
        public LocalHitBox[] Volumes = Array.Empty<LocalHitBox>();

        internal bool IsValid => Id != ModuleId.None && Enum.IsDefined(typeof(ModuleId), Id) &&
            !string.IsNullOrWhiteSpace(Label) && CombatNumbers.Positive(Integrity) &&
            CombatNumbers.Nonnegative(CriticalAt) && CriticalAt < DamagedAt && DamagedAt < Integrity &&
            CriticalAt < RecoverTo && RecoverTo <= DamagedAt && CombatNumbers.Positive(RecoverySeconds) &&
            CombatNumbers.Nonnegative(RecoveryProtection) && DamagedFactor is >= 0f and <= 1f &&
            CriticalFactor >= 0f && CriticalFactor <= DamagedFactor && Enum.IsDefined(typeof(CriticalEffect), OnCritical) &&
            (OnCritical != CriticalEffect.Fire || CombatNumbers.Positive(FireDuration) &&
                CombatNumbers.Positive(FireDamagePerSecond)) && Volumes != null && Array.TrueForAll(Volumes, box => box.IsValid);
    }

    [Serializable]
    public sealed class CrewSpec
    {
        public string Label, Purpose;
        public CrewRole Roles;
        public string InstallationId;
        public float Integrity;
        public LocalHitBox Volume;

        internal bool IsValid => !string.IsNullOrWhiteSpace(Label) && CombatNumbers.Positive(Integrity) &&
            Roles != 0 && (Roles & ~(CrewRole.Driver | CrewRole.Gunner | CrewRole.Loader | CrewRole.Commander |
                CrewRole.Transmission)) == 0 &&
            Volume.IsValid;
    }
}
