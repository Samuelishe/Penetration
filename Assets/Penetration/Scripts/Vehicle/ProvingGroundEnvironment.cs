using UnityEngine;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent]
    public sealed class ProvingGroundEnvironment : MonoBehaviour
    {
        private BreakableObstacle[] obstacles;
        private CompressibleShrub[] shrubs;

        private void Awake()
        {
            gameObject.AddComponent<WorldCourseLabels>();
            obstacles = GetComponentsInChildren<BreakableObstacle>(true);
            shrubs = GetComponentsInChildren<CompressibleShrub>(true);
        }

        public void Restore()
        {
            foreach (var obstacle in obstacles)
                obstacle.Restore();
            foreach (var shrub in shrubs)
                shrub.Restore();
            Physics.SyncTransforms();
        }
    }
}
