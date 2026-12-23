// Battle for the Planes - the battle's sound effects.
//
// Hit: the impact played on the frame a creature's combat blow lands, on a player or on a creature. Board.cs
// calls it from its Strike impacts only, so spell and ability damage, life loss and damage that was fully
// prevented (an amount of 0) stay silent here. Board's impact timing is untouched: the sound starts on contact,
// with the hit's visual, with no windup delay.
//
// One sound per blow, the first rule that fits (Resources/Audio/Combat, from CombatHitsForClaude.md):
//   1. the blow that wins the match (the game is over and this player lost): WinningHit7, at a fixed pitch
//   2. 5 or more damage, to a player or a creature: HeavyBlock6
//   3. 1 to 4 damage: DirectHit_446
// The damage is what was actually dealt (after prevention), not the creature's printed power, and 7 damage alone
// is not a win: only a game result that has arrived by the impact makes a finisher. Without one (or with the
// winner clip missing) the blow plays its damage tier, and a missing tier falls back to HeavyHit.
//
// HeavyHit is the earlier single impact, kept as the fallback: Settings > Debug > "Damage-based combat hits"
// off (Settings.CombatHitTiers) plays it for every blow exactly as before (louder for more damage, ±4% pitch).
// The tiers use that volume curve times 0.85 for headroom, and ±2% pitch for ordinary hits.
//
// Blows landing together (an attacker and its blocker hit each other at once, or trample damage to a blocker
// and a player) play one sound, not a doubled one: within 50 ms a later blow is skipped unless its cue ranks
// higher, in which case it takes over the voice the first one started.
using UnityEngine;

namespace Planes
{
    public static class BattleSounds
    {
        /// <summary>Told of every impact that actually starts (its clip and the damage it stands for): for the review
        /// recorder's cue trace. Nothing in the game listens.</summary>
        public static System.Action<string, int, string> Traced;

        const int Voices = 4;
        const float Jitter = 0.04f, TierJitter = 0.02f, Together = 0.05f, TierGain = 0.85f;
        const int HeavyFrom = 5;

        const string Fallback = "Audio/Combat/HeavyHit";
        const string Winning = "Audio/Combat/WinningHit7";
        const string Heavy = "Audio/Combat/HeavyBlock6";
        const string Light = "Audio/Combat/DirectHit_446";

        static AudioSource[] voices;
        static int next;
        static float lastHit = -1f;
        static string lastWhat;
        static int lastRank;
        static AudioSource lastVoice;
        static readonly System.Random dice = new System.Random();
        static readonly System.Collections.Generic.Dictionary<string, AudioClip> clips =
            new System.Collections.Generic.Dictionary<string, AudioClip>();

        /// <summary>A creature's combat blow landing, for the given damage. <paramref name="winning"/>: this is the
        /// blow that won the match (the game result has arrived and this blow's player lost). Callers that don't
        /// know leave it false and the blow plays its damage tier.</summary>
        public static void Hit(int amount, bool winning = false, string what = null)
        {
            if (amount <= 0) return;
            AudioClip clip;
            int rank;
            float volume = Mathf.Min(1f, 0.75f + 0.05f * amount), pitch;
            bool tiers = Settings.CombatHitTiers;
            if (tiers && winning && (clip = Clip(Winning)) != null)
            {
                rank = 3;
                pitch = 1f;
                volume *= TierGain;
            }
            else if (tiers && (clip = Clip(amount >= HeavyFrom ? Heavy : Light)) != null)
            {
                rank = amount >= HeavyFrom ? 2 : 1;
                pitch = 1f + TierJitter * Spread();
                volume *= TierGain;
            }
            else
            {
                clip = Clip(Fallback);
                rank = 0;
                pitch = 1f + Jitter * Spread();
            }
            if (clip == null) return;

            float now = Time.unscaledTime;
            AudioSource v;
            // blows that are told apart (Board names each: a clash of one pair in one damage step, a blow on one
            // player) never swallow each other; only the same one reported twice at once stays one sound
            bool sameBlow = what == null || what == lastWhat;
            lastWhat = what;
            if (sameBlow && lastHit >= 0f && now - lastHit < Together)
            {
                // a blow landing with the one just played: keep one sound, the one that ranks higher
                if (rank <= lastRank || lastVoice == null) return;
                v = lastVoice;
                v.Stop();
            }
            else
            {
                lastHit = now;
                v = Voice();
            }
            lastRank = rank;
            lastVoice = v;
            v.pitch = pitch;
            v.volume = volume;
            v.clip = clip;
            v.Play();
            if (Traced != null) Traced(clip.name, amount, what);
        }

        static float Spread() { return (float)(dice.NextDouble() * 2.0 - 1.0); }

        /// <summary>A combat clip, loaded once (a missing one is remembered as missing).</summary>
        static AudioClip Clip(string path)
        {
            AudioClip c;
            if (!clips.TryGetValue(path, out c))
            {
                c = Resources.Load<AudioClip>(path);
                clips[path] = c;
            }
            return c;
        }

        static AudioSource Voice()
        {
            if (voices == null)
            {
                var go = new GameObject("BattleSounds");
                Object.DontDestroyOnLoad(go);
                voices = new AudioSource[Voices];
                for (int i = 0; i < Voices; i++)
                {
                    var s = go.AddComponent<AudioSource>();
                    s.playOnAwake = false;
                    s.spatialBlend = 0f;
                    s.loop = false;
                    voices[i] = s;
                }
            }
            var pick = voices[next];
            next = (next + 1) % Voices;
            return pick;
        }
    }
}
