// Battle for the Planes - the menu's sound player. Plays the menu's one-shot clips (Resources/Audio/menu/<name>.wav)
// (and Resources/Audio/pack_obs/Browser/<name>.wav, the Packs page) in 2D, never looped, through a few shared voices so overlapping sounds don't cut each other off. Which clip goes
// with which control, and how loud, is decided in MainMenuSounds.cs; this file only plays them.
//
// - The same clip asked for twice within 75 ms plays once (a pointer entry and a keyboard focus arriving together).
// - Deck boxes have their own two voices, so sweeping the pointer along a row of decks never has more than two lid
//   sounds going at once: a third steals the oldest.
// - Later() starts a clip after a delay (a reward's shimmer while its tooltip stays open); Cancel() drops it if the
//   pointer moves away first.
// - Cue() plays a short cut of a clip (the deck editor's Step 3.8 cues): the cut is made once and kept in memory,
//   with its DC removed, a 2 ms fade in and a cosine-squared fade out over a quarter of the cut (33.33 ms at most),
//   on a small set of voices of its own. The fades are in the samples, so no timer ever stops a voice; the shared
//   source files are left as they are.
// A clip with no file is silent. The pack opening keeps its own cue player (PackSounds, PackPouch3D.cs).
using System.Collections.Generic;
using UnityEngine;

namespace Planes
{
    public static class MenuAudio
    {
        const int Voices = 6, LidVoices = 2, CueVoices = 4;
        const float Twice = 0.075f;

        static GameObject host;
        static AudioSource[] voices, lids, cueVoices;
        static int nextCue;
        static readonly Dictionary<string, AudioClip> cuts = new Dictionary<string, AudioClip>();

        /// <summary>Every sound as it starts: the clip and the volume of its voice (a recording of the screen mixes
        /// the same samples into its sound track).</summary>
        public static System.Action<AudioClip, float> Started;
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

        /// <summary>Plays the samples [begin, end) of a clip (per channel, at the clip's own rate) with short fades,
        /// once per call: whoever calls it decides that the event deserves a sound. Returns false when the sound is
        /// off or the clip has no file.</summary>
        public static bool Cue(string clip, int begin, int end, float volume, float gain = 1f)
        {
            if (Muted) return false;
            var c = Cut(clip, begin, end, gain);
            if (c == null) return false;
            Host();
            AudioSource v = null;
            for (int i = 0; i < CueVoices && v == null; i++)
            {
                var candidate = cueVoices[(nextCue + i) % CueVoices];
                if (!candidate.isPlaying) { v = candidate; nextCue = (nextCue + i + 1) % CueVoices; }
            }
            if (v == null) { v = cueVoices[nextCue]; nextCue = (nextCue + 1) % CueVoices; }      // the oldest gives way
            v.Stop();
            v.clip = c;
            v.volume = Mathf.Clamp01(volume);
            v.Play();
            if (Started != null) Started(c, v.volume);
            return true;
        }

        /// <summary>The cut of a clip, made once: DC removed per channel, 2 ms fade in, cosine-squared fade out over a
        /// quarter of the cut, at most 33.33 ms, and gain (a level above a voice's unity) in its samples.</summary>
        public static AudioClip Cut(string clip, int begin, int end, float gain = 1f)
        {
            string key = clip + "@" + begin + "-" + end + "x" + gain.ToString("0.###");
            AudioClip cut;
            if (cuts.TryGetValue(key, out cut)) return cut;
            cuts[key] = null;
            var src = Clip(clip);
            if (src == null) return null;
            if (src.loadState != AudioDataLoadState.Loaded) src.LoadAudioData();
            int ch = Mathf.Max(1, src.channels), hz = src.frequency;
            begin = Mathf.Clamp(begin, 0, src.samples);
            end = Mathf.Clamp(end, begin, src.samples);
            int frames = end - begin;
            if (frames <= 0) return null;
            var data = new float[frames * ch];
            try { if (!src.GetData(data, begin)) return null; }
            catch (System.Exception) { return null; }
            for (int c = 0; c < ch; c++)
            {
                double mean = 0;
                for (int i = 0; i < frames; i++) mean += data[i * ch + c];
                mean /= frames;
                for (int i = 0; i < frames; i++) data[i * ch + c] -= (float)mean;
            }
            int fadeIn = Mathf.Min(frames, Mathf.Max(1, Mathf.RoundToInt(0.002f * hz)));
            int fadeOut = Mathf.Min(frames, Mathf.Max(1, Mathf.Min(frames / 4, Mathf.RoundToInt(0.03333f * hz))));
            for (int i = 0; i < frames; i++)
            {
                float g = gain;
                if (i < fadeIn) g *= (float)i / fadeIn;
                int fromEnd = frames - 1 - i;
                if (fromEnd < fadeOut)
                {
                    float k = 1f - (float)fromEnd / fadeOut;          // 0 where the fade starts, 1 at the last sample
                    float cos = Mathf.Cos(k * Mathf.PI / 2f);
                    g *= cos * cos;
                }
                if (g == 1f) continue;
                for (int c = 0; c < ch; c++) data[i * ch + c] *= g;
            }
            cut = AudioClip.Create(src.name + "_" + begin + "_" + end, frames, ch, hz, false);
            cut.SetData(data, 0);
            cuts[key] = cut;
            return cut;
        }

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
            if (Started != null) Started(c, v.volume);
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
            if (Started != null) Started(c, v.volume);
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
            cueVoices = new AudioSource[CueVoices];
            for (int i = 0; i < Voices; i++) voices[i] = Voice();
            for (int i = 0; i < LidVoices; i++) lids[i] = Voice();
            for (int i = 0; i < CueVoices; i++) cueVoices[i] = Voice();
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
