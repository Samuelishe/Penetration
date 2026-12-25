using UnityEngine;

namespace Penetration.Vehicle
{
    internal static class MapBoundary
    {
        internal const string Name = "Terrain boundary";

        internal static void Create(Terrain terrain)
        {
            var border = new GameObject(Name) { layer = LayerMask.NameToLayer("Ignore Raycast") };
            border.transform.SetParent(terrain.transform, false);
            var terrainSize = terrain.terrainData.size;
            const float thickness = 4f;
            const float inset = .75f;
            var height = terrainSize.y + 36f;
            var y = height * .5f - 12f;
            var west = inset - thickness * .5f;
            var east = terrainSize.x - west;
            var north = terrainSize.z - west;
            Wall(new Vector3(west, y, terrainSize.z * .5f), new Vector3(thickness, height, terrainSize.z));
            Wall(new Vector3(east, y, terrainSize.z * .5f), new Vector3(thickness, height, terrainSize.z));
            Wall(new Vector3(terrainSize.x * .5f, y, west), new Vector3(terrainSize.x, height, thickness));
            Wall(new Vector3(terrainSize.x * .5f, y, north), new Vector3(terrainSize.x, height, thickness));

            void Wall(Vector3 center, Vector3 size)
            {
                var box = border.AddComponent<BoxCollider>();
                box.center = center;
                box.size = size;
            }
        }
    }
}
