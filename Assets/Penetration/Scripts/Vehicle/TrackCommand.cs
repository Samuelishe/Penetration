using UnityEngine;

namespace Penetration.Vehicle
{
    public readonly struct TrackCommand
    {
        public float Left { get; }
        public float Right { get; }
        public bool Braking { get; }

        public TrackCommand(float left, float right, bool braking = false)
        {
            Left = Mathf.Clamp(left, -1f, 1f);
            Right = Mathf.Clamp(right, -1f, 1f);
            Braking = braking;
        }

        public static TrackCommand Mix(float throttle, float steer, bool brake = false)
        {
            var left = throttle + steer;
            var right = throttle - steer;
            var scale = Mathf.Max(1f, Mathf.Max(Mathf.Abs(left), Mathf.Abs(right)));
            return new TrackCommand(left / scale, right / scale, brake);
        }

        internal static TrackCommand FromPlayerInput(float throttle, float turn)
        {
            // При полном газе внутренняя гусеница сохраняет треть команды внешней.
            var steer = turn * Mathf.Lerp(1f, .5f, Mathf.Abs(throttle));
            // A/D задают сторону траектории, поэтому при движении кормой вперёд меняется знак рыскания.
            return Mix(throttle, throttle < 0f ? -steer : steer);
        }
    }
}
