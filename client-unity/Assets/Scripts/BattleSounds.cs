// Battle for the Planes - the battle's sound effects.
//
// Hit: the heavy impact (Resources/Audio/Combat/HeavyHit) played on the frame a creature's combat blow lands,
// on a player or on a creature. Board.cs calls it from its Strike impacts only, so spell and ability damage
// stay silent here. A blow of more damage plays a little louder, each play gets a slight pitch change so a run
// of attacks doesn't sound copied, and blows landing together (an attacker and its blocker hit each other at
// once) play one sound, not a doubled one.
using UnityEngine;

namespace Planes
{
    public static class BattleSounds
    {
        const int Voices = 4;
        const float Jitter = 0.04f, Together = 0.05f;

        static AudioSource[] voices;
        static int next;
        static AudioClip heavy;
        static bool heavyAsked;
        static float lastHit = -1f;
        static readonly System.Random dice = new System.Random();

        /// <summary>A creature's combat blow landing, for the given damage.</summary>
        public static void Hit(int amount)
        {
            if (!heavyAsked)
            {
                heavyAsked = true;
                heavy = Resources.Load<AudioClip>("Audio/Combat/HeavyHit");
            }
            if (heavy == null) return;
            float now = Time.unscaledTime;
            if (lastHit >= 0f && now - lastHit < Together) return;
            lastHit = now;
            var v = Voice();
            v.pitch = 1f + Jitter * (float)(dice.NextDouble() * 2.0 - 1.0);
            v.volume = Mathf.Min(1f, 0.75f + 0.05f * Mathf.Max(0, amount));
            v.clip = heavy;
            v.Play();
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
