// Battle for the Planes - the battle's interface and action sounds (Resources/Audio/Battle/<Group>/<ID>):
// entry, hand, lands, turns, casting, combat choices and the result. BattleCues.cs decides what plays when.
//
// These have a pool of voices of their own, apart from the combat impacts (BattleSounds), so a burst of card
// movement can never take a voice from a hit. All are 2D. A clip that is missing stays silent. The same clip
// asked for twice within 80 ms plays once. The volume and mute of Settings > Display and sound apply to every
// sound of the game through the listener (Settings.Apply), so nothing here has to look at them again.
//
// Gains to start from (BattleAudioForClaude.md), to be balanced by ear against the combat hits:
//   UI 0.65, casts 0.55, banners (turns, versus, result) 0.70.
using System.Collections.Generic;
using UnityEngine;

namespace Planes
{
    public static class BattleAudio
    {
        public const float Ui = 0.65f, Cast = 0.55f, Banner = 0.70f;

        const int Voices = 8;
        const float Same = 0.08f, FadeLen = 0.06f;

        static AudioSource[] voices;
        static float[] started;
        static Runner runner;
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static readonly Dictionary<string, float> lastPlay = new Dictionary<string, float>();

        /// <summary>Told of every battle sound that actually starts (its id and gain): for the review recorder's cue
        /// trace. Nothing in the game listens.</summary>
        public static System.Action<string, float> Traced;

        /// <summary>The clock every battle sound goes by (it keeps running while the game is paused).</summary>
        public static float Now { get { return Time.unscaledTime; } }

        /// <summary>Plays Audio/Battle/<paramref name="id"/> (for example "Hand/FocusA") now. Returns the voice, or
        /// null when nothing played (a missing clip, or the same clip just played).</summary>
        public static AudioSource Play(string id, float gain)
        {
            var clip = Clip(id);
            if (clip == null) return null;
            float now = Now, last;
            if (lastPlay.TryGetValue(id, out last) && now - last < Same) return null;
            lastPlay[id] = now;
            var v = Voice();
            v.clip = clip;
            v.volume = gain;
            v.pitch = 1f;
            v.Play();
            if (Traced != null) Traced(id, gain);
            return v;
        }

        /// <summary>Plays <paramref name="id"/> after <paramref name="delay"/> seconds. Returns a ticket for Cancel.</summary>
        public static int Later(string id, float delay, float gain)
        {
            if (delay <= 0f) { Play(id, gain); return 0; }
            return Run().Add(Now + delay, () => Play(id, gain));
        }

        /// <summary>Runs <paramref name="what"/> after <paramref name="delay"/> seconds on the battle sounds' clock.</summary>
        public static int After(float delay, System.Action what)
        {
            return Run().Add(Now + delay, what);
        }

        /// <summary>Drops something waiting to play.</summary>
        public static void Cancel(int ticket)
        {
            if (ticket > 0 && runner != null) runner.Drop(ticket);
        }

        /// <summary>Fades <paramref name="voice"/> out quickly at <paramref name="at"/> (on Now's clock), if it still
        /// plays the clip it had then.</summary>
        public static void FadeAt(AudioSource voice, float at)
        {
            if (voice == null) return;
            var clip = voice.clip;
            Run().Add(at, () => { if (voice != null && voice.isPlaying && voice.clip == clip) Run().Fade(voice); });
        }

        /// <summary>Everything waiting is dropped and every battle sound still playing fades out quickly (leaving or
        /// restarting a game).</summary>
        public static void StopAll()
        {
            if (runner == null) return;
            runner.Clear();
            foreach (var v in voices) if (v != null && v.isPlaying) runner.Fade(v);
        }

        /// <summary>A battle clip, loaded once (a missing one is remembered as missing).</summary>
        static AudioClip Clip(string id)
        {
            AudioClip c;
            if (!clips.TryGetValue(id, out c))
            {
                c = Resources.Load<AudioClip>("Audio/Battle/" + id);
                clips[id] = c;
            }
            return c;
        }

        /// <summary>A free voice, or the one that started longest ago.</summary>
        static AudioSource Voice()
        {
            Run();
            int pick = 0;
            for (int i = 0; i < Voices; i++)
            {
                if (!voices[i].isPlaying) { pick = i; break; }
                if (started[i] < started[pick]) pick = i;
            }
            started[pick] = Now;
            runner.Unfade(voices[pick]);
            voices[pick].Stop();
            return voices[pick];
        }

        static Runner Run()
        {
            if (runner == null)
            {
                var go = new GameObject("BattleAudio");
                Object.DontDestroyOnLoad(go);
                runner = go.AddComponent<Runner>();
                voices = new AudioSource[Voices];
                started = new float[Voices];
                for (int i = 0; i < Voices; i++)
                {
                    var s = go.AddComponent<AudioSource>();
                    s.playOnAwake = false;
                    s.spatialBlend = 0f;
                    s.loop = false;
                    voices[i] = s;
                }
            }
            return runner;
        }

        /// <summary>Plays what waits for later and fades what is told to stop.</summary>
        class Runner : MonoBehaviour
        {
            struct Job { public int Ticket; public float At; public System.Action What; }

            readonly List<Job> jobs = new List<Job>();
            readonly List<AudioSource> fading = new List<AudioSource>();
            readonly List<float> fadeFrom = new List<float>();
            int tickets;

            public int Add(float at, System.Action what)
            {
                jobs.Add(new Job { Ticket = ++tickets, At = at, What = what });
                return tickets;
            }

            public void Drop(int ticket) { jobs.RemoveAll(j => j.Ticket == ticket); }

            public void Clear()
            {
                jobs.Clear();
                fading.Clear();
                fadeFrom.Clear();
            }

            public void Unfade(AudioSource v)
            {
                int i = fading.IndexOf(v);
                if (i < 0) return;
                fading.RemoveAt(i);
                fadeFrom.RemoveAt(i);
            }

            public void Fade(AudioSource v)
            {
                if (fading.Contains(v)) return;
                fading.Add(v);
                fadeFrom.Add(v.volume);
            }

            void Update()
            {
                float now = Now;
                for (int i = 0; i < jobs.Count; i++)
                {
                    if (jobs[i].At > now) continue;
                    var what = jobs[i].What;
                    jobs.RemoveAt(i--);
                    what();
                }
                float step = Time.unscaledDeltaTime / FadeLen;
                for (int i = fading.Count - 1; i >= 0; i--)
                {
                    var v = fading[i];
                    if (v == null) { fading.RemoveAt(i); fadeFrom.RemoveAt(i); continue; }
                    v.volume -= fadeFrom[i] * step;
                    if (v.volume <= 0.001f || !v.isPlaying)
                    {
                        v.Stop();
                        fading.RemoveAt(i);
                        fadeFrom.RemoveAt(i);
                    }
                }
            }
        }
    }
}
