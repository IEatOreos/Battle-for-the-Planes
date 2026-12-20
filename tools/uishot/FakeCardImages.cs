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

        public static void Learn(Newtonsoft.Json.Linq.JToken t) { }

        /// <summary>As in CardImages.cs: "SET#number" for a card whose exact printing the engine named, else "SET".</summary>
        public static string SetOf(Newtonsoft.Json.Linq.JObject card, string field = "set")
        {
            if (card == null) return null;
            string set = (string)card[field], num = card["num"]?.ToString();
            return card["img"] == null || string.IsNullOrEmpty(num) ? set : (set ?? "") + "#" + num;
        }

        public void Prefetch(IEnumerable<(string name, string set)> cards, string version = "normal") { }

        public float CacheMegabytes(out int files) { files = Files; return Files * 0.09f; }
        public int ClearCache() { int n = Files; Files = 0; return n; }

        // "download all": the pictures set these to show the Settings page while it runs
        public static Action<object> Ask = m => { };
        public static int Files = 2140;
        public bool DownloadingAll { get; set; }
        public int AllDone { get; set; }
        public int AllTotal { get; set; }
        public int AllFailed { get; set; }
        public int AllMinutesLeft() => DownloadingAll && AllTotal > 0 ? (AllTotal - AllDone) / 540 + 1 : -1;
        public void DownloadAll() { DownloadingAll = true; AllTotal = 33730; AllDone = 12480; }
        public void StopDownloadAll() { DownloadingAll = false; }
        public void ResumeDownloadAll() { }
        public void OnAllCards(Newtonsoft.Json.Linq.JObject msg) { }

        public void Preload(IEnumerable<(string name, string set)> cards, Action<int, int> progress, Action done, string[] versions = null)
        {
            if (done != null) done();
        }
    }
}
