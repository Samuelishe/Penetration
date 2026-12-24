using UnityEngine;

namespace Penetration.Vehicle
{
    [CreateAssetMenu(menuName = "Penetration/AI/Bot behavior")]
    public sealed class BotBehaviorProfile : ScriptableObject
    {
        [Min(0f)] public float ReactionDelay = 1.35f;
        [Min(0f)] public float ReadyDelay = .95f;
        [Min(0f)] public float ReadyJitter = .8f;
        [Min(0f)] public float AimErrorDegrees = 1.15f;
        [Min(1f)] public float EngagementDistance = 36f;
        [Min(1f)] public float OpportunisticFireRange = 58f;
        [Range(.1f, 1f)] public float AdvanceThrottle = .80f;
        [Range(0f, 1f)] public float Aggression = .52f;
        [Range(0f, 1f)] public float DecisionQuality = .74f;
        [Min(.2f)] public float DecisionInterval = .85f;
    }
}
