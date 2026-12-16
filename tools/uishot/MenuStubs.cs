// Stand-ins for the parts of the game the main menu touches but the pictures don't need:
// the battlefield catalogue, the Ticker and Throb from Board.cs and the app's own constants.
using System;
using UnityEngine;

namespace Planes
{
    public static class Playmats
    {
        public enum Kind { Image, Board3D }
        public class Option { public string Id = "courtyard3d", Name = "Overgrown Courtyard", Blurb = ""; public Kind Kind = Kind.Board3D; }
        static readonly Option only = new Option();
        public static Option Current { get { return only; } }
        public static Option[] All { get { return new[] { only }; } }
        public static int CurrentIndex { get { return 0; } }
        public static void Select(int index) { }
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
        public static bool Play(string clip, float volume) { Log.Add(clip); return true; }
        public static bool Lid(string clip, float volume) { Log.Add(clip); return true; }
        public static int Later(string clip, float delay, float volume) { Log.Add("later:" + clip); return ++ticket; }
        public static void Cancel(int t) { if (t != 0) Log.Add("cancel"); }
        public static bool Channel(string channel, string clip, float volume) { Log.Add(clip); return true; }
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
