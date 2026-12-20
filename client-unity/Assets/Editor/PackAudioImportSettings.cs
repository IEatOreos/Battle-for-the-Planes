using UnityEditor;
using UnityEngine;

namespace Planes.EditorTools
{
    // The pack opening's sounds (Resources/Audio/pack): the short effects are kept as uncompressed PCM, loaded
    // and decompressed up front, so the rapid eight-card run of landings and flips starts on the exact frame with
    // no decoding hitch. The stereo ambient_chamber bed (20 s, looped by PackSounds) stays compressed in memory as
    // Vorbis. The battle's short effects (Resources/Audio/Combat, played by BattleSounds) get the same PCM rule.
    // The menu's one-shots (Resources/Audio/menu, played by MenuAudio) too, so a hover sounds on the frame it happens,
    // and the recorded pack takes (Resources/Audio/pack_obs), so a deal starts exactly with its animation, and the
    // battle's interface and action sounds (Resources/Audio/Battle, played by BattleAudio), so each starts with its move.
    // All are 2D (PackSounds, BattleSounds, BattleAudio and MenuAudio set spatialBlend 0) and keep their authored levels and channels.
    public sealed class PackAudioImportSettings : AssetPostprocessor
    {
        // Raised when the rules change, so Unity imports the sounds again with them.
        public override uint GetVersion() { return 5; }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Resources/Audio/pack/", System.StringComparison.Ordinal)
                && !assetPath.StartsWith("Assets/Resources/Audio/Combat/", System.StringComparison.Ordinal)
                && !assetPath.StartsWith("Assets/Resources/Audio/menu/", System.StringComparison.Ordinal)
                && !assetPath.StartsWith("Assets/Resources/Audio/pack_obs/", System.StringComparison.Ordinal)
                && !assetPath.StartsWith("Assets/Resources/Audio/Battle/", System.StringComparison.Ordinal)) return;
            var audio = (AudioImporter)assetImporter;
            bool bed = System.IO.Path.GetFileNameWithoutExtension(assetPath).StartsWith("ambient_", System.StringComparison.Ordinal);
            audio.forceToMono = false;
            audio.loadInBackground = bed;
            var s = audio.defaultSampleSettings;
            s.preloadAudioData = true;
            if (bed)
            {
                s.loadType = AudioClipLoadType.CompressedInMemory;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.7f;
            }
            else
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.PCM;
            }
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            audio.defaultSampleSettings = s;
        }
    }
}
