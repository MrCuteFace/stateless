using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stateless.EditorTools
{
    /// <summary>Enforces import settings for every model under Assets/Art/Kit/ (PLAN 5.1).</summary>
    public class KitModelPostprocessor : AssetPostprocessor
    {
        const string KitRoot = "Assets/Art/Kit/";
        const string MaterialsRoot = "Assets/Art/Materials";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(KitRoot)) return;
            var m = (ModelImporter)assetImporter;
            m.globalScale = 1f;
            m.useFileScale = true;
            m.importCameras = false;
            m.importLights = false;
            m.importBlendShapes = false;
            m.importVisibility = false;
            m.animationType = ModelImporterAnimationType.None;
            m.importAnimation = false;
            m.importNormals = ModelImporterNormals.Import;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.isReadable = false;
            m.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            m.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }

        [MenuItem("Stateless/Kit/Remap Materials")]
        public static void RemapMaterials()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Kit" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is ModelImporter m)
                {
                    m.SearchAndRemapMaterials(ModelImporterMaterialName.BasedOnMaterialName,
                        ModelImporterMaterialSearch.Everywhere);
                    m.SaveAndReimport();
                }
            }
        }
    }
}
