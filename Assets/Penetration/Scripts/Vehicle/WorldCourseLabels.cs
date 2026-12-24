using UnityEngine;
using UnityEngine.Rendering;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent]
    internal sealed class WorldCourseLabels : MonoBehaviour
    {
        private Font font;
        private Material worldText;

        private void Awake()
        {
            var shader = Resources.Load<Shader>("WorldSignText");
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (shader == null || font == null)
                return;
            worldText = new Material(shader);
            Font.textureRebuilt += RefreshAtlas;

            foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var label in root.GetComponentsInChildren<TextMesh>(true))
            {
                label.font = font;
                font.RequestCharactersInTexture(label.text, label.fontSize, label.fontStyle);
                var mesh = label.GetComponent<MeshRenderer>();
                mesh.sharedMaterial = worldText;
                mesh.shadowCastingMode = ShadowCastingMode.Off;
                mesh.receiveShadows = false;
            }
            RefreshAtlas(font);
        }

        private void RefreshAtlas(Font rebuilt)
        {
            if (rebuilt == font && worldText != null)
                worldText.mainTexture = font.material.mainTexture;
        }

        private void OnDestroy()
        {
            Font.textureRebuilt -= RefreshAtlas;
            if (worldText != null)
                Destroy(worldText);
        }
    }
}
