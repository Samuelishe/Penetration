using UnityEngine;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent]
    public sealed class TrackSurface : MonoBehaviour
    {
        [SerializeField, Range(0.05f, 2f)] private float grip = 0.48f;

        public float Grip => grip;
    }
}
