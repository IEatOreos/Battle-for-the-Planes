// Stand-ins for the parts of the game the main menu touches but the pictures don't need:
// the battlefield catalogue, the Ticker and Throb from Board.cs and the app's own constants.
using System;
using UnityEngine;

namespace Planes
{
    public static class Playmats
    {
        public enum Kind { Image, Board3D }
        public class Option
        {
            public string Id = "courtyard3d", Name = "Overgrown Courtyard", Blurb = "";
            public Kind Kind = Kind.Board3D;
        }
        // a few of the game's battlefields, enough for battle setup's strip of five to scroll
        static readonly Option[] all =
        {
            new Option(),
            new Option { Id = "suntemple3d", Name = "Jungle Sun Temple" },
            new Option { Id = "astral3d", Name = "Astral Observatory" },
            new Option { Id = "frostkeep3d", Name = "Frostbound Keep" },
            new Option { Id = "emberforge3d", Name = "Emberforge Caldera" },
            new Option { Id = "mooncrypt3d", Name = "Moonlit Crypt" },
            new Option { Id = "sandstone-medallion", Name = "Sandstone Medallion", Kind = Kind.Image },
            new Option { Id = "river-valley", Name = "River Valley", Kind = Kind.Image },
        };
        static int current;
        public static Option Current { get { return all[CurrentIndex]; } }
        public static Option[] All { get { return all; } }
        public static int CurrentIndex { get { return Mathf.Clamp(current, 0, all.Length - 1); } }
        /// <summary>As the game's: clamps, and keeps the choice in "playmat".</summary>
        public static void Select(int index)
        {
            current = Mathf.Clamp(index, 0, all.Length - 1);
            if (PlayerPrefs.GetString("playmat", "") != Current.Id) { PlayerPrefs.SetString("playmat", Current.Id); PlayerPrefs.Save(); }
        }
        public static void Refresh() { }
        public static Texture2D Thumbnail(Option opt) { return Resources.Load<Texture2D>("Playmats/thumbs/" + opt.Id); }
    }

    /// <summary>Board.cs's per-frame callback (the deck editor and Settings use it too).</summary>
    public class Ticker : MonoBehaviour
    {
        public Action Tick;
        void Update() { if (Tick != null) Tick(); }
    }

    /// <summary>Board.cs's slow pulse of a glow; the pictures show it at full strength.</summary>
    public class Throb : MonoBehaviour { public float Low = 0.45f, Speed = 3.2f; }

    public static class PlanesApp
    {
        public const string Disclaimer = "";
    }
}

namespace Planes
{
    /// <summary>PackPouch3D.cs needs a real camera and render textures: here there is none, so the pack opening
    /// uses its flat pouch (FlatPackWrap), which the pictures can draw.</summary>
    public sealed class PackPouch3D : IPackWrap
    {
        public static IPackWrap TryCreate(RectTransform backHost, RectTransform frontHost, PackFront front) { return null; }
        public void Show(PouchPose pose) { }
        public void Dispose() { }
    }

    /// <summary>PackPouch3D.cs's sounds: silent here, but it keeps count, so the script can check that skipping
    /// and closing drop every queued cue, and which cues an opening asked for.</summary>
    public sealed class PackSounds
    {
        /// <summary>Cues queued and not yet played, in every opening.</summary>
        public static int Waiting;
        /// <summary>Every cue asked for, in order (the script clears it).</summary>
        public static readonly System.Collections.Generic.List<string> Log = new System.Collections.Generic.List<string>();
        public static readonly System.Collections.Generic.List<float> Pitch = new System.Collections.Generic.List<float>();
        readonly System.Collections.Generic.List<float> queue = new System.Collections.Generic.List<float>();
        public PackSounds(GameObject host) { }
        public void Play(string cue, float at, float jitter = 0f, float volume = 1f) { queue.Add(at); Waiting++; Log.Add(cue); Pitch.Add(jitter); }
        public void Ambience(string cue, bool on) { Log.Add(cue + (on ? ":on" : ":off")); Pitch.Add(0f); }
        public void Update(float clock) { Waiting -= queue.RemoveAll(t => t <= clock); }
        public void Cancel() { Waiting -= queue.Count; queue.Clear(); }
        public static void Now(string cue, float jitter = 0.04f, float volume = 0.8f) { Log.Add(cue); Pitch.Add(jitter); }
    }
}

namespace Planes
{
    /// <summary>MenuAudio.cs's player: silent here, but it keeps a log of the clips the menu asked for, so the
    /// script can check which control plays what.</summary>
    public static class MenuAudio
    {
        public static readonly System.Collections.Generic.List<string> Log = new System.Collections.Generic.List<string>();
        static int ticket;
        /// <summary>The volume each clip was asked for at, by clip (the last request).</summary>
        public static readonly System.Collections.Generic.Dictionary<string, float> Gain = new System.Collections.Generic.Dictionary<string, float>();
        static bool Muted { get { return Settings.SoundVolume == 0; } }
        public static bool Play(string clip, float volume) { if (Muted) return false; Log.Add(clip); Gain[clip] = volume; return true; }
        public static bool Lid(string clip, float volume) { if (Muted) return false; Log.Add(clip); Gain[clip] = volume; return true; }
        public static int Later(string clip, float delay, float volume) { Log.Add("later:" + clip); return ++ticket; }
        public static void Cancel(int t) { if (t != 0) Log.Add("cancel"); }
        public static void StopAll() { Log.Add("stopall"); }
        public static void CancelPending() { Log.Add("cancelpending"); }
        public static bool Channel(string channel, string clip, float volume) { if (Muted) return false; Log.Add(clip); return true; }
        public static bool Busy(string channel) { return false; }
    }

    /// <summary>BattleAudio.cs's player: silent here, with a log of the battle sounds asked for (BattleCues.cs, the
    /// menu's QueueStart), so the battle walk can check which moment plays what.</summary>
    public static class BattleAudio
    {
        public const float Ui = 0.65f, Cast = 0.55f, Banner = 0.70f;
        public static readonly System.Collections.Generic.List<string> Log = new System.Collections.Generic.List<string>();
        public static float Now { get { return UnityEngine.Time.unscaledTime; } }
        public static object Play(string id, float gain) { Log.Add(id); return null; }
        public static int Later(string id, float delay, float gain) { Log.Add("later:" + id); return 1; }
        public static int After(float delay, System.Action what) { return 1; }
        public static void Cancel(int ticket) { }
        public static void StopAll() { Log.Add("stop"); }
    }
}
