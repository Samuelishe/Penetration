using UnityEngine;

namespace Penetration.Combat
{
    [CreateAssetMenu(menuName = "Penetration/Combat/Vehicle profile")]
    public sealed class TankCombatProfile : ScriptableObject
    {
        public string Id;
        public WeaponDefinition MainWeapon;
        [Min(1)] public int Health = 280;
        public float AutomaticRepair = 4.5f, RepairCooldown = 9f;
        [Range(0, 1)] public float DamagedEngine = .62f, DisabledEngine = .22f;

        [Range(0, 1)] public float DamagedTrack = .57f, DamagedTraverse = .48f;

        // Оценка наиболее уязвимого участка каждой проекции для выбора стойки ботом.
        public Vector3 TacticalHullArmor = new(49f, 34f, 21f);

        public bool IsValid() => !string.IsNullOrWhiteSpace(Id) && Health > 0 &&
                                 CombatNumbers.Positive(AutomaticRepair) && CombatNumbers.Positive(RepairCooldown) &&
                                 DamagedEngine is > 0f and <= 1f && DisabledEngine is >= 0f &&
                                 DisabledEngine <= DamagedEngine &&
                                 DamagedTrack is > 0f and <= 1f && DamagedTraverse is > 0f and <= 1f &&
                                 MainWeapon != null && MainWeapon.IsValid();
    }
}
