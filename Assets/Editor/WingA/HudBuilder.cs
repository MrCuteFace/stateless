using Stateless.UI;
using UnityEditor;
using UnityEngine;

namespace Stateless.EditorTools
{
    /// <summary>T32: builds Assets/Prefabs/Systems/HUD.prefab (PLAN 6.5).</summary>
    public static class HudBuilder
    {
        public const string PrefabPath = "Assets/Prefabs/Systems/HUD.prefab";

        [MenuItem("Stateless/Build/HUD Prefab")]
        public static void Build()
        {
            var root = new GameObject("HUD", typeof(RectTransform));
            StateHud.BuildHierarchy(root);
            int ui = LayerMask.NameToLayer("UI");
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ui;
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
        }
    }
}
