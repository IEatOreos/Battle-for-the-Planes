// Import settings for the playmat art in Assets/Resources/Playmats, applied automatically when Unity
// imports the files: normal maps are marked as normal maps, big images keep their 4K size, and the
// 3D board models import without materials, cameras or lights (Playmats.cs builds the materials).
using UnityEditor;

namespace Planes.EditorTools
{
    public class PlaymatImportSettings : AssetPostprocessor
    {
        static bool IsPlaymat(string path) => path.Replace('\\', '/').Contains("/Resources/Playmats/");

        void OnPreprocessTexture()
        {
            if (!IsPlaymat(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            ti.maxTextureSize = 4096;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
            if (assetPath.EndsWith("_normal.png"))
            {
                ti.textureType = TextureImporterType.NormalMap;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
            }
            ti.wrapMode = (assetPath.Contains("stone_") || assetPath.Contains("mosaic_")) ? UnityEngine.TextureWrapMode.Repeat : UnityEngine.TextureWrapMode.Clamp;
        }

        void OnPreprocessModel()
        {
            if (!IsPlaymat(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = false;
            mi.isReadable = false;
        }
    }
}
