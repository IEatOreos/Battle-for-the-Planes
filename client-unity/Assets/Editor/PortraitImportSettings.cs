// Import settings for the portraits (Resources/Art/avatar), applied when Unity imports them:
//   avatar/NNN.png        the 1024 x 1024 originals, for the big rings (Profile, the AI's page, the table):
//                         kept at 1024 so they stay sharp at 4K
//   avatar/small/NNN.jpg  512 x 512 copies for grids and small rings (Store, pickers, the top bar, battle setup),
//                         made by tools/art/portrait_thumbs.py
// Both are compressed with high quality (BC7 on PC, about 1.4 MB for a big one and 0.35 MB for a small one in
// memory, against 5.3 MB uncompressed) and get mipmaps, so a portrait drawn much smaller than its file stays
// smooth. The pictures have no transparency; the round mask and the brass ring are separate layers.
using UnityEditor;
using UnityEngine;

namespace Planes.EditorTools
{
    public sealed class PortraitImportSettings : AssetPostprocessor
    {
        const string Root = "Assets/Resources/Art/avatar/";

        // Raised when the rules change, so Unity imports the portraits again with them.
        public override uint GetVersion() { return 1; }

        void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.StartsWith(Root, System.StringComparison.Ordinal)) return;
            bool small = path.StartsWith(Root + "small/", System.StringComparison.Ordinal);

            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = false;
            ti.npotScale = TextureImporterNPOTScale.ToNearest;
            ti.isReadable = false;
            ti.mipmapEnabled = true;
            ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            ti.streamingMipmaps = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 1;
            ti.maxTextureSize = small ? 512 : 1024;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.compressionQuality = 50;   // "Normal": "Best" makes the first import of 250 pictures take many minutes
            ti.crunchedCompression = false;
        }
    }
}
