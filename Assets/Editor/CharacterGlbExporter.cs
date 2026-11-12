using UnityEditor;
using UnityEngine;

namespace Stateless.EditorTools
{
    /// <summary>
    /// One-off exporter for sending the Solid character mesh to fal.ai/Meshy for
    /// animation generation. Runs as a menu item (not from execute_code) so the
    /// async export task resumes via Unity's own message pump instead of being
    /// blocked on synchronously — blocking on it froze the editor.
    /// </summary>
    public static class CharacterGlbExporter
    {
        private const string OutputPath = "D:/Unity/Unity Code/Stateless/Tools/FalAnimation/character.glb";

        [MenuItem("Tools/Stateless/Export Solid Character GLB")]
        public static async void Export()
        {
            GameObject go = GameObject.Find("Visual_Solid");
            if (go == null)
            {
                Debug.LogError("[CharacterGlbExporter] Visual_Solid not found in the active scene.");
                return;
            }

            var settings = new GLTFast.Export.ExportSettings
            {
                Format = GLTFast.Export.GltfFormat.Binary,
                FileConflictResolution = GLTFast.Export.FileConflictResolution.Overwrite
            };

            var export = new GLTFast.Export.GameObjectExport(settings);
            export.AddScene(new[] { go }, "SolidCharacter");

            bool ok = await export.SaveToFileAndDispose(OutputPath);
            Debug.Log(ok
                ? $"[CharacterGlbExporter] Export succeeded: {OutputPath}"
                : "[CharacterGlbExporter] Export failed.");
        }
    }
}
