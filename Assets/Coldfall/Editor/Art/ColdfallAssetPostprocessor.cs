using UnityEditor;
using UnityEngine;

namespace Coldfall.Editor.Art
{
    /// <summary>
    /// Enforces Rules 2, 3 and 4 of docs/07-art-direction.md, 7.12 on imported pack assets:
    /// strips embedded pack materials so every world mesh is re-materialled to Coldfall's trim
    /// sheets, disables unwanted embedded rigs/animations on static pack props, and keeps meshes
    /// readable for triangle-budget validation.
    /// </summary>
    public sealed class ColdfallAssetPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Art/Packs/"))
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            // Rule 2: No pack keeps its own textures or materials.
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = true;
        }
    }
}
