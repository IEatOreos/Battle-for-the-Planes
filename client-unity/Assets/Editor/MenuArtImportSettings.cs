using UnityEditor;
using UnityEngine;

namespace Planes.EditorTools
{
    // Keep menu PNGs at their authored dimensions, including the 3840 x 144 navigation bar.
    // match/ is the battle setup window's art (frames, masks, plates and the two fallback portraits):
    // no power-of-two scaling, clamped, sRGB, up to 4096, alpha is transparency, bilinear. It is drawn at 2x, so
    // mipmaps keep its thin gold lines smooth when the window is shown at 1080p.
    public sealed class MenuArtImportSettings : AssetPostprocessor
    {
        // Raised when the rules change, so Unity imports the pictures again with them.
        public override uint GetVersion() { return 2; }

        void OnPreprocessTexture()
        {
            const string root = "Assets/Resources/Art/";
            if (!assetPath.StartsWith(root, System.StringComparison.Ordinal)) return;
            string key = assetPath.Substring(root.Length);
            bool match = key.StartsWith("match/");
            if (!key.StartsWith("home/") && !key.StartsWith("frame/") &&
                !key.StartsWith("icon/") && key != "emblem.png" && !match) return;

            var texture = (TextureImporter)assetImporter;
            texture.textureType = TextureImporterType.Default;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.maxTextureSize = 4096;
            texture.sRGBTexture = true;
            texture.wrapMode = TextureWrapMode.Clamp;
            if (match)
            {
                texture.alphaIsTransparency = true;
                texture.mipmapEnabled = true;
                texture.filterMode = FilterMode.Bilinear;
                texture.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
            bool illustration = key.StartsWith("home/feature/") || key.StartsWith("home/event/");
            texture.alphaIsTransparency = !illustration;
            texture.mipmapEnabled = illustration || key.StartsWith("icon/");
            texture.filterMode = texture.mipmapEnabled ? FilterMode.Trilinear : FilterMode.Bilinear;
            texture.textureCompression = illustration ? TextureImporterCompression.CompressedHQ
                                                       : TextureImporterCompression.Uncompressed;
        }
    }
}
