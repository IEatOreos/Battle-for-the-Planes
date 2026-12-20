// Battle for the Planes - the player's options, remembered between runs (Unity PlayerPrefs).
// The Settings page of the main menu and the in-game pause menu both edit these.
using UnityEngine;

namespace Planes
{
    public static class Settings
    {
        const string Prefix = "planes.opt.";

        static bool Get(string key, bool fallback) { return PlayerPrefs.GetInt(Prefix + key, fallback ? 1 : 0) != 0; }
        static void Set(string key, bool value) { PlayerPrefs.SetInt(Prefix + key, value ? 1 : 0); PlayerPrefs.Save(); }

        /// <summary>Choices for the frame-rate limit; 0 means no limit.</summary>
        public static readonly int[] FrameRates = { 30, 60, 120, 144, 0 };
        public static readonly string[] FrameRateNames = { "30", "60", "120", "144", "No limit" };
        public static readonly string[] SpeedNames = { "Relaxed", "Normal", "Fast" };
        static readonly float[] Speeds = { 7f, 12f, 22f };

        /// <summary>Index into FrameRates.</summary>
        public static int FrameRate
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "fps", 1), 0, FrameRates.Length - 1); }
            set { PlayerPrefs.SetInt(Prefix + "fps", value); PlayerPrefs.Save(); Apply(); }
        }

        /// <summary>Match the monitor's refresh rate (no tearing). Overrides the frame-rate limit.</summary>
        public static bool VSync
        {
            get { return Get("vsync", true); }
            set { Set("vsync", value); Apply(); }
        }

        public static bool Fullscreen
        {
            get { return Get("fullscreen", true); }
            set { Set("fullscreen", value); Apply(); }
        }

        /// <summary>Shadows cast by the ruins, plants and props of a 3D battlefield.</summary>
        public static bool BoardShadows
        {
            get { return Get("boardShadows", true); }
            set { Set("boardShadows", value); Playmats.Refresh(); }
        }

        /// <summary>Drifting pollen, snow, embers and glowing motes above the battlefield.</summary>
        public static bool Ambience
        {
            get { return Get("ambience", true); }
            set { Set("ambience", value); Playmats.Refresh(); }
        }

        /// <summary>Show cards on the battlefield as board pieces (the top of the card in a tile) instead of whole cards.</summary>
        public static bool ArtPieces
        {
            get { return Get("artPieces", true); }
            set { Set("artPieces", value); if (Changed != null) Changed(); }
        }

        /// <summary>How fast cards glide across the table: index into SpeedNames.</summary>
        public static int CardSpeed
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "cardSpeed", 1), 0, Speeds.Length - 1); }
            set { PlayerPrefs.SetInt(Prefix + "cardSpeed", value); PlayerPrefs.Save(); }
        }

        public static float CardGlide { get { return Speeds[CardSpeed]; } }

        /// <summary>Download both decks' card art before a game starts, behind a loading screen.</summary>
        public static bool WaitForArt
        {
            get { return Get("waitForArt", true); }
            set { Set("waitForArt", value); }
        }

        /// <summary>Ask "are you sure?" before conceding a game.</summary>
        public static bool ConfirmConcede
        {
            get { return Get("confirmConcede", true); }
            set { Set("confirmConcede", value); }
        }

        /// <summary>Show the running game log panel beside the table.</summary>
        public static bool ShowLog
        {
            get { return Get("showLog", true); }
            set { Set("showLog", value); if (Changed != null) Changed(); }
        }

        /// <summary>Calmer menus: a pack opening fades straight to its dealt cards instead of tearing and dealing.</summary>
        public static bool ReducedMotion
        {
            get { return Get("reducedMotion", false); }
            set { Set("reducedMotion", value); }
        }

        /// <summary>Pack openings run at twice the speed (every beat still plays, just quicker).</summary>
        public static bool QuickPacks
        {
            get { return Get("quickPacks", false); }
            set { Set("quickPacks", value); }
        }

        /// <summary>Pack sounds from the three recorded openings (the Packs page's browsing sounds, one continuous
        /// deal and one final reveal, with the opening retimed to them). Off: the earlier per-cue pack sounds and
        /// timing. Under Settings > Debug until it has been checked in Unity.</summary>
        public static bool RecordedPackAudio
        {
            get { return Get("recordedPackAudio", true); }
            set { Set("recordedPackAudio", value); }
        }

        /// <summary>Combat blows sound by their damage (1 to 4, 5 or more) and the blow that wins the match has its own
        /// impact (BattleSounds). Off: the earlier single heavy hit for every blow. Under Settings > Debug until it has
        /// been checked in Unity.</summary>
        public static bool CombatHitTiers
        {
            get { return Get("combatHitTiers", true); }
            set { Set("combatHitTiers", value); }
        }

        /// <summary>Sound effects: index into SoundNames (0 = off). Every sound of the game goes through the listener,
        /// so this one setting mutes them all or turns them all down.</summary>
        public static int SoundVolume
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "soundVolume", SoundLevels.Length - 1), 0, SoundLevels.Length - 1); }
            set
            {
                PlayerPrefs.SetInt(Prefix + "soundVolume", value);
                PlayerPrefs.Save();
                Apply();
                if (value <= 0) MenuAudio.StopAll();      // muted: the menu's sounds stop now, delayed ones never come
            }
        }

        public static readonly string[] SoundNames = { "Off", "Low", "Medium", "Full" };
        static readonly float[] SoundLevels = { 0f, 0.35f, 0.65f, 1f };

        /// <summary>Raised when a setting that an open screen shows has changed.</summary>
        public static event System.Action Changed;

        /// <summary>Applies the display settings. Call once at start-up; the setters call it again.</summary>
        public static void Apply()
        {
            bool vsync = VSync;
            QualitySettings.vSyncCount = vsync ? 1 : 0;
            int cap = FrameRates[FrameRate];
            Application.targetFrameRate = vsync ? -1 : (cap <= 0 ? -1 : cap);
            AudioListener.volume = SoundLevels[SoundVolume];
            if (!Application.isEditor)
            {
                bool full = Fullscreen;
                if (Screen.fullScreen != full)
                {
                    if (full) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
                    else Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
                }
            }
        }

        public static void ResetToDefaults()
        {
            foreach (var key in new[] { "fps", "vsync", "fullscreen", "boardShadows", "ambience", "cardSpeed", "artPieces", "waitForArt", "confirmConcede", "showLog", "reducedMotion", "quickPacks", "soundVolume" })
                PlayerPrefs.DeleteKey(Prefix + key);
            PlayerPrefs.Save();
            Apply();
            Playmats.Refresh();
            MenuWallpapers.ResetSettings();
            if (Changed != null) Changed();
        }
    }
}
