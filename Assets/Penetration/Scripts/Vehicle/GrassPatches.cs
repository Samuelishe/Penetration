using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent]
    public sealed class GrassPatches : MonoBehaviour
    {
        [Serializable]
        public struct Tuft
        {
            public Vector3 Position;
            public float Yaw;
            public float Scale;
        }

        [SerializeField] private Mesh mesh;
        [SerializeField] private Material material;
        [SerializeField] private Matrix4x4 meshToPrefab = Matrix4x4.identity;
        [SerializeField] private Tuft[] tufts;
        private Matrix4x4[] matrices;
        private RenderParams renderParams;

        public void Configure(Mesh source, Material shared, Matrix4x4 geometryTransform, Tuft[] instances)
        {
            mesh = source;
            material = shared;
            meshToPrefab = geometryTransform;
            tufts = instances;
        }

        private void Awake()
        {
            if (tufts == null || tufts.Length == 0 || !SystemInfo.supportsInstancing)
            {
                enabled = false;
                return;
            }
            var bounds = new Bounds(tufts[0].Position, Vector3.one);
            matrices = new Matrix4x4[tufts.Length];
            for (var index = 0; index < tufts.Length; index++)
            {
                var tuft = tufts[index];
                matrices[index] = Matrix4x4.TRS(tuft.Position, Quaternion.Euler(0, tuft.Yaw, 0), Vector3.one * tuft.Scale)
                    * meshToPrefab;
                bounds.Encapsulate(tuft.Position);
            }
            bounds.Expand(2f);
            renderParams = new RenderParams(material)
            {
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                lightProbeUsage = LightProbeUsage.Off
            };
        }

        private void LateUpdate() => Graphics.RenderMeshInstanced(in renderParams, mesh, 0, matrices);
    }
}
