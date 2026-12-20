// Import settings for the avatar borders (Resources/Art/border/<id>.png), applied when Unity imports them:
// 1024 x 1024 with a transparent square around the frame, kept whole (never trimmed), sRGB, alpha as
// transparency, clamped at the edges, with mipmaps and trilinear filtering so a frame drawn at 62 units
// stays smooth. Compressed with high quality (BC7 on PC), which keeps the soft alpha edges clean.
using UnityEditor;
using UnityEngine;

namespace Planes.EditorTools
{
    public sealed class BorderImportSettings : AssetPostprocessor
    {
        const string Root = "Assets/Resources/Art/border/";

        // Raised when the rules change, so Unity imports the borders again with them.
        public override uint GetVersion() { return 1; }

        void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.StartsWith(Root, System.StringComparison.Ordinal)) return;

            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.isReadable = false;
            ti.mipmapEnabled = true;
            ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            ti.streamingMipmaps = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 1;
            ti.maxTextureSize = 1024;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.crunchedCompression = false;
        }
    }
}
