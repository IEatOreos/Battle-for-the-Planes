// Stands in for the client's CardImages.cs when the menu code runs outside Unity: no downloads.
// If CARD_ART points at a folder of pictures named the way the game's own cache names them
// (a copy of its card-images folder), those are shown; every other card keeps the face the game draws.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Planes
{
    public class CardImages : MonoBehaviour
    {
        public static CardImages Instance { get; private set; }
        public static string Folder, Url;
        readonly Dictionary<string, Texture2D> memory = new Dictionary<string, Texture2D>();

        void Awake() { Instance = this; }

        static string Key(string name, string set, string version, bool token = false)
        {
            if (string.IsNullOrEmpty(version)) version = "normal";
            if (token) return name + "|" + (set ?? "") + "|" + version + "|token";
            return name + "|" + (set ?? "") + (version == "normal" ? "" : "|" + version);
        }

        static string SafeFileName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace('|', '_').Replace(':', '_').Replace('"', '_').Replace('?', '_').Replace('*', '_').Replace('<', '_').Replace('>', '_');
        }

        Texture2D Find(string key)
        {
            if (memory.TryGetValue(key, out var t)) return t;
            if (Folder == null) return null;
            string file = SafeFileName(key) + ".jpg";
            string path = Path.Combine(Folder, file);
            if (!File.Exists(path)) { memory[key] = null; return null; }
            t = Texture2D.FromFile(path, Url + Uri.EscapeDataString(file));
            memory[key] = t;
            return t;
        }

        public bool Has(string cardName, string setCode, string version = "normal") => Find(Key(cardName, setCode, version)) != null;

        public void Request(string cardName, string setCode, Action<Texture2D> onReady, string version = "normal", bool jumpQueue = false, bool token = false)
        {
            var t = Find(Key(cardName, setCode, version, token));
            if (t != null) onReady(t);
        }

        public void Preload(IEnumerable<(string name, string set)> cards, Action<int, int> progress, Action done, string[] versions = null)
        {
            if (done != null) done();
        }
    }
}
