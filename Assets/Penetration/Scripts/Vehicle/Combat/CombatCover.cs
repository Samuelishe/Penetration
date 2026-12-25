using UnityEngine;

namespace Penetration.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatCover : MonoBehaviour
    {
        private const int MovementLayer = 10;
        private const int SurfaceLayer = 11;
        internal const int ShotLayers = Physics.DefaultRaycastLayers & ~(1 << MovementLayer);
        internal const int MovementLayers = ~(1 << SurfaceLayer);

        private void Awake()
        {
            var meshes = GetComponentsInChildren<MeshFilter>();
            if (meshes.Length == 0) return;
            foreach (var shape in GetComponentsInChildren<Collider>())
                if (shape.attachedRigidbody == null)
                    shape.gameObject.layer = MovementLayer;
            foreach (var filter in meshes)
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || mesh.vertexCount == 0 ||
                    !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled)
                    continue;
                var shape = new GameObject("Ballistic surface") { layer = SurfaceLayer };
                shape.transform.SetParent(filter.transform, false);
                shape.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        }

        internal static MeshFilter VisualOf(Collider collider) =>
            collider.gameObject.layer == SurfaceLayer
                ? collider.transform.parent.GetComponent<MeshFilter>() : null;

        internal static int Cast(PhysicsScene physics, Vector3 origin, Vector3 direction, float length,
            ref RaycastHit[] hits)
        {
            while (true)
            {
                var count = physics.Raycast(origin, direction, hits, length, ShotLayers, QueryTriggerInteraction.Ignore);
                if (count < hits.Length) return count;
                System.Array.Resize(ref hits, hits.Length * 2);
            }
        }

        internal static bool Occludes(PhysicsScene physics, Vector3 from, Vector3 to, ref RaycastHit[] hits)
        {
            var segment = to - from;
            var length = segment.magnitude;
            if (length <= .01f) return false;
            var count = Cast(physics, from, segment / length, length, ref hits);
            for (var index = 0; index < count; index++)
                if (hits[index].collider.attachedRigidbody == null) return true;
            return false;
        }
    }
}
