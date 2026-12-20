// Battle for the Planes - the menu's sound player. Plays the menu's one-shot clips (Resources/Audio/menu/<name>.wav)
// (and Resources/Audio/pack_obs/Browser/<name>.wav, the Packs page) in 2D, never looped, through a few shared voices so overlapping sounds don't cut each other off. Which clip goes
// with which control, and how loud, is decided in MainMenuSounds.cs; this file only plays them.
//
// - The same clip asked for twice within 75 ms plays once (a pointer entry and a keyboard focus arriving together).
// - Deck boxes have their own two voices, so sweeping the pointer along a row of decks never has more than two lid
//   sounds going at once: a third steals the oldest.
// - Later() starts a clip after a delay (a reward's shimmer while its tooltip stays open); Cancel() drops it if the
//   pointer moves away first.
// A clip with no file is silent. The pack opening keeps its own cue player (PackSounds, PackPouch3D.cs).
using System.Collections.Generic;
using UnityEngine;

namespace Planes
{
    public static class MenuAudio
    {
        const int Voices = 6, LidVoices = 2;
        const float Twice = 0.075f;

        static GameObject host;
        static AudioSource[] voices, lids;
        static readonly Dictionary<string, AudioSource> channels = new Dictionary<string, AudioSource>();
        static int nextVoice, nextLid, nextTicket;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        static readonly List<Pending> pending = new List<Pending>();

        struct Pending { public int Ticket; public float At, Volume; public string Clip; }

        /// <summary>Plays a clip now. Returns false when it has no file or just played.</summary>
        public static bool Play(string clip, float volume) { return Start(clip, volume, false); }

        /// <summary>A deck box's lid: at most two of these sound at once.</summary>
        public static bool Lid(string clip, float volume) { return Start(clip, volume, true); }

        /// <summary>Plays a clip after a delay, unless Cancel(ticket) comes first. Returns the ticket (0: nothing queued).</summary>
        public static int Later(string clip, float delay, float volume)
        {
            if (Clip(clip) == null) return 0;
            Host();
            int t = ++nextTicket;
            pending.Add(new Pending { Ticket = t, At = Time.unscaledTime + delay, Volume = volume, Clip = clip });
            return t;
        }

        public static void Cancel(int ticket)
        {
            if (ticket != 0) pending.RemoveAll(p => p.Ticket == ticket);
        }

        /// <summary>Stops every menu sound now and drops the delayed ones (the sound turned off, a screen torn down).</summary>
        public static void StopAll()
        {
            pending.Clear();
            if (host == null) return;
            foreach (var v in host.GetComponents<AudioSource>()) if (v != null) v.Stop();
        }

        /// <summary>Drops the delayed clips without stopping what already sounds (a screen closing: a hover's late
        /// shimmer must not play over the next screen, but a fading tail may).</summary>
        public static void CancelPending() { pending.Clear(); }

        /// <summary>The sound is off (Settings): nothing new starts.</summary>
        static bool Muted { get { return Settings.SoundVolume == 0; } }

        /// <summary>Plays a clip on a voice of its own name: whatever that voice was playing stops, so a run of quick
        /// steps (the pack strip scrolling) never has more than one sound going.</summary>
        public static bool Channel(string channel, string clip, float volume)
        {
            if (Muted) return false;
            var c = Clip(clip);
            if (c == null) return false;
            Host();
            AudioSource v;
            if (!channels.TryGetValue(channel, out v) || v == null) channels[channel] = v = Voice();
            v.Stop();
            v.clip = c;
            v.volume = Mathf.Clamp01(volume);
            v.Play();
            lastPlayed[clip] = Time.unscaledTime;
            return true;
        }

        /// <summary>True while the named voice is still sounding.</summary>
        public static bool Busy(string channel)
        {
            AudioSource v;
            return channels.TryGetValue(channel, out v) && v != null && v.isPlaying;
        }

        static bool Start(string clip, float volume, bool lid)
        {
            if (Muted) return false;
            var c = Clip(clip);
            if (c == null) return false;
            float now = Time.unscaledTime, last;
            if (lastPlayed.TryGetValue(clip, out last) && now - last < Twice) return false;
            lastPlayed[clip] = now;
            Host();
            AudioSource v;
            if (lid) { v = lids[nextLid]; nextLid = (nextLid + 1) % LidVoices; }
            else v = FreeVoice();
            v.Stop();
            v.clip = c;
            v.volume = Mathf.Clamp01(volume);
            v.Play();
            return true;
        }

        /// <summary>A voice that is not playing, or else the one started longest ago.</summary>
        static AudioSource FreeVoice()
        {
            for (int i = 0; i < Voices; i++)
            {
                var v = voices[(nextVoice + i) % Voices];
                if (!v.isPlaying) { nextVoice = (nextVoice + i + 1) % Voices; return v; }
            }
            var oldest = voices[nextVoice];
            nextVoice = (nextVoice + 1) % Voices;
            return oldest;
        }

        static AudioClip Clip(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            AudioClip c;
            if (!clips.TryGetValue(name, out c))
            {
                // "56_LoadWaitA" is Audio/menu/56_LoadWaitA; a name with a folder ("pack_obs/Browser/B01_PacksEnter")
                // is under Audio/ itself
                c = Resources.Load<AudioClip>(name.IndexOf('/') >= 0 ? "Audio/" + name : "Audio/menu/" + name);
                clips[name] = c;
            }
            return c;
        }

        static void Host()
        {
            if (host != null) return;
            host = new GameObject("MenuAudio");
            Object.DontDestroyOnLoad(host);
            voices = new AudioSource[Voices];
            lids = new AudioSource[LidVoices];
            for (int i = 0; i < Voices; i++) voices[i] = Voice();
            for (int i = 0; i < LidVoices; i++) lids[i] = Voice();
            host.AddComponent<Clock>();
        }

        static AudioSource Voice()
        {
            var s = host.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = false;
            s.spatialBlend = 0f;
            return s;
        }

        /// <summary>Starts the delayed clips when their time comes.</summary>
        sealed class Clock : MonoBehaviour
        {
            void Update()
            {
                if (pending.Count == 0) return;
                float now = Time.unscaledTime;
                for (int i = 0; i < pending.Count; i++)
                {
                    var p = pending[i];
                    if (p.At > now) continue;
                    pending.RemoveAt(i--);
                    Start(p.Clip, p.Volume, false);
                }
            }
        }
    }
}
