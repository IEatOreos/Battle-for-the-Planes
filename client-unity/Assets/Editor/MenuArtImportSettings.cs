using UnityEditor;
using UnityEngine;

namespace Planes.EditorTools
{
    // Keep menu PNGs at their authored dimensions, including the 3840 x 144 navigation bar.
    // match/ is the battle setup window's art (frames, masks, plates and the two fallback portraits):
    // no power-of-two scaling, clamped, sRGB, up to 4096, alpha is transparency, bilinear. It is drawn at 2x, so
    // mipmaps keep its thin gold lines smooth when the window is shown at 1080p. launch/ (the title screen's
    // emblem) gets the same rules. pack/ is the pack wrappers: the same, but trilinear and uncompressed, because the
    // pack opening enlarges and tilts them. wildcard/ (the wildcard card faces) and craft/ (the ownership diamonds)
    // are treated like pack/: the faces are tilted in the pack opening and drawn small in the deck editor, the
    // diamonds shrink to 15 units, so mipmaps keep their edges smooth. rank/ (the ranked emblems) too: they are
    // drawn from 270 units down to 50 in the Play menu's queue rows. sleeve/ (the card sleeves, 300 x 420) too: Unity's
    // default power-of-two scaling made them 256 x 512, so every sleeve showed too narrow, on the library piles and in
    // the menus; they are drawn from 300 units down to a small library pile, so they get mipmaps as well.
    // nav/ (the compact tab bar: backing, dividers, light masks, rule, glyphs, news diamond) is drawn at its own
    // size like home/: straight alpha, no mipmaps, bilinear, uncompressed. home/event/rows/ (the landscape duel
    // paintings) are illustrations like home/event/; home/panels/, home/rewards/ and home/play_entry/ are interface
    // pieces like the rest of home/.
    public sealed class MenuArtImportSettings : AssetPostprocessor
    {
        // Raised when the rules change, so Unity imports the pictures again with them.
        public override uint GetVersion() { return 9; }

        void OnPreprocessTexture()
        {
            const string root = "Assets/Resources/Art/";
            if (!assetPath.StartsWith(root, System.StringComparison.Ordinal)) return;
            string key = assetPath.Substring(root.Length);
            // launch/ is the title screen's art (the big emblem): drawn below its authored size, so like match/
            bool match = key.StartsWith("match/") || key.StartsWith("launch/");
            bool pack = key.StartsWith("pack/") || key.StartsWith("wildcard/") || key.StartsWith("craft/") || key.StartsWith("rank/")
                        || key.StartsWith("sleeve/");
            bool playUi = key.StartsWith("play_panel/") || key.StartsWith("play_decks/")
                       || key.StartsWith("play_setup/") || key.StartsWith("play_ranked/");
            if (!playUi && !key.StartsWith("home/") && !key.StartsWith("frame/") && !key.StartsWith("nav/") &&
                !key.StartsWith("icon/") && key != "emblem.png" && !match && !pack) return;

            var texture = (TextureImporter)assetImporter;
            texture.textureType = TextureImporterType.Default;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.maxTextureSize = 4096;
            texture.sRGBTexture = true;
            texture.wrapMode = TextureWrapMode.Clamp;
            if (pack)
            {
                // pack wrappers: printed on the 3D pouch of the pack opening, which enlarges and tilts them
                texture.alphaIsTransparency = true;
                texture.mipmapEnabled = true;
                texture.filterMode = FilterMode.Trilinear;
                texture.anisoLevel = 4;
                texture.textureCompression = TextureImporterCompression.Uncompressed;
                return;
            }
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
