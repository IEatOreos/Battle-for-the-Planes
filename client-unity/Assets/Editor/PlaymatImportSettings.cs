// Import settings for the game's art in Assets/Resources, applied automatically when Unity imports the
// files, so nothing has to be set by hand in the Inspector:
//   Playmats/     battlefield textures keep their 4K size, normal maps are marked as normal maps, and the
//                 3D board models import without materials, cameras or lights (Playmats.cs builds those)
//   Backgrounds/  the full-screen menu pictures stay sharp at 4K
//   UI/           frames, buttons and icons stay crisp: no resizing, no compression artifacts
//                 (the deck editor's marble and running ornaments, ed_marble/ed_dentils/ed_meander, repeat)
//                 (the board-piece frames, piece_*, also get mipmaps: they are drawn small on the table)
using UnityEditor;
using UnityEngine;

namespace Planes.EditorTools
{
    public class PlaymatImportSettings : AssetPostprocessor
    {
        static bool In(string path, string folder) { return path.Replace('\\', '/').Contains("/Resources/" + folder + "/"); }

        void OnPreprocessTexture()
        {
            var ti = (TextureImporter)assetImporter;
            if (In(assetPath, "Playmats"))
            {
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
                if (assetPath.EndsWith("/blind-eternities.png") ||
                    assetPath.EndsWith("/canopy-vista.png") ||
                    assetPath.EndsWith("/izzet-stormcoil.png") ||
                    assetPath.EndsWith("/azorius-highcourt.png") ||
                    assetPath.EndsWith("/rakdos-gorge.png"))
                {
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                }
                if (assetPath.Contains("/orrery3d/stone_court"))
                {
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                    if (assetPath.EndsWith("_finish.png"))
                    {
                        ti.sRGBTexture = false;
                        ti.alphaSource = TextureImporterAlphaSource.FromInput;
                        ti.alphaIsTransparency = false;
                    }
                    ti.wrapMode = TextureWrapMode.Clamp;
                    return;
                }
                bool tiles = assetPath.Contains("stone_") || assetPath.Contains("mosaic_") || assetPath.Contains("ground_") || assetPath.Contains("bark_");
                ti.wrapMode = tiles ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                if (assetPath.Replace('\\', '/').Contains("/thumbs/"))
                {
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.mipmapEnabled = false;
                }
            }
            else if (In(assetPath, "Backgrounds"))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.maxTextureSize = 4096;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.mipmapEnabled = true;          // they are shown smaller than 4K on most screens
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Trilinear;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
            }
            else if (In(assetPath, "UI"))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaIsTransparency = true;
                ti.npotScale = TextureImporterNPOTScale.None;
                string file = System.IO.Path.GetFileName(assetPath);
                bool piece = file.StartsWith("piece_");
                // the deck editor's marble and its running ornaments repeat across long bars
                bool tiles = file == "ed_marble.png" || file == "ed_dentils.png" || file == "ed_meander.png";
                ti.mipmapEnabled = piece;
                ti.wrapMode = tiles ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                ti.filterMode = piece ? FilterMode.Trilinear : FilterMode.Bilinear;
                ti.maxTextureSize = 2048;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                // the fantasy button plates (btn_*) are drawn much smaller than their files: mipmaps keep them smooth
                // so are the phase emblems (phase_*)
                if (System.IO.Path.GetFileName(assetPath).StartsWith("btn_") || System.IO.Path.GetFileName(assetPath).StartsWith("phase_"))
                {
                    ti.mipmapEnabled = true;
                    ti.filterMode = FilterMode.Trilinear;
                }
            }
        }

        void OnPreprocessModel()
        {
            if (!In(assetPath, "Playmats")) return;
            var mi = (ModelImporter)assetImporter;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = false;
            mi.isReadable = false;
        }
    }

    /// <summary>Art that Unity imported before the rules above were in place (for example on the first
    /// pull of an update, when the pictures can be imported before the new scripts are compiled) is
    /// imported once more, so menu pictures and interface art never end up resized or blurred.</summary>
    [InitializeOnLoad]
    public static class ArtImportCheck
    {
        static ArtImportCheck()
        {
            EditorApplication.delayCall += Run;
        }

        static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (var folder in new[] { "Assets/Resources/UI", "Assets/Resources/Backgrounds", "Assets/Resources/Playmats/thumbs" })
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
                {
                    var importer = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
                    if (importer != null && importer.npotScale != TextureImporterNPOTScale.None) importer.SaveAndReimport();
                }
            }
        }
    }
}
