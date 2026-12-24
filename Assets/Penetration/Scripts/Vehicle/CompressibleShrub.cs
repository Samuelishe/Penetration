using UnityEngine;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent]
    public sealed class CompressibleShrub : MonoBehaviour
    {
        [SerializeField] private Transform leaves;
        private Vector3 restScale;
        private float recoverAfter;

        public void Configure(Transform visual) => leaves = visual;

        private void Awake()
        {
            restScale = leaves.localScale;
            enabled = false;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.attachedRigidbody != null && other.attachedRigidbody.TryGetComponent<TrackedVehicle>(out _))
            {
                recoverAfter = Time.time + 0.75f;
                enabled = true;
            }
        }

        private void Update()
        {
            var compressed = Time.time < recoverAfter;
            var target = compressed ? Vector3.Scale(restScale, new Vector3(1.14f, 0.53f, 1.14f)) : restScale;
            leaves.localScale = Vector3.MoveTowards(leaves.localScale, target, (compressed ? 3.8f : 0.85f) * Time.deltaTime);
            if (!compressed && leaves.localScale == restScale)
                enabled = false;
        }

        public void Restore()
        {
            leaves.localScale = restScale;
            enabled = false;
        }
    }
}
