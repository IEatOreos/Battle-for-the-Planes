// Battle for the Planes - card art is never shipped with the game. It is downloaded at runtime
// from the Scryfall API (https://scryfall.com/docs/api), following its guidelines: a descriptive
// User-Agent, at most ~10 requests per second, results cached on disk, and attribution shown in
// the game. Images are not altered and are never put behind any paywall.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace Planes
{
    public class CardImages : MonoBehaviour
    {
        public static CardImages Instance { get; private set; }

        readonly Dictionary<string, Texture2D> memory = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, List<Action<Texture2D>>> waiting = new Dictionary<string, List<Action<Texture2D>>>();
        readonly Queue<string> queue = new Queue<string>();
        readonly Queue<string> urgent = new Queue<string>(); // jumps the line (e.g. the card under the mouse)
        readonly HashSet<string> failed = new HashSet<string>();
        string cacheDir;

        void Awake()
        {
            Instance = this;
            cacheDir = Path.Combine(Application.persistentDataPath, "card-images");
            Directory.CreateDirectory(cacheDir);
            StartCoroutine(Worker());
        }

        /// <summary>Asks for the art of a card. The callback runs once the image is available (maybe immediately).
        /// version: "normal" = the whole card, "art_crop" = just the illustration (used for deck tiles).</summary>
        public void Request(string cardName, string setCode, Action<Texture2D> onReady, string version = "normal",
                            bool jumpQueue = false)
        {
            if (string.IsNullOrEmpty(cardName)) return;
            string key = Key(cardName, setCode, version);
            if (memory.TryGetValue(key, out var tex)) { onReady(tex); return; }
            if (failed.Contains(key)) return;
            if (!waiting.TryGetValue(key, out var list))
            {
                list = new List<Action<Texture2D>>();
                waiting[key] = list;
                queue.Enqueue(key);
            }
            if (jumpQueue) urgent.Enqueue(key);
            list.Add(onReady);
        }

        static string Key(string name, string set, string version) =>
            name + "|" + (set ?? "") + (version == "normal" || string.IsNullOrEmpty(version) ? "" : "|" + version);

        IEnumerator Worker()
        {
            while (true)
            {
                if (queue.Count == 0 && urgent.Count == 0) { yield return null; continue; }
                string key = urgent.Count > 0 ? urgent.Dequeue() : queue.Dequeue();
                if (!waiting.ContainsKey(key)) continue; // already handled
                string[] parts = key.Split('|');
                string name = parts[0], set = parts.Length > 1 ? parts[1] : "";
                string version = parts.Length > 2 ? parts[2] : "normal";
                string file = FileFor(key);

                Texture2D tex = null;
                if (File.Exists(file))
                {
                    tex = new Texture2D(2, 2);
                    if (!tex.LoadImage(File.ReadAllBytes(file))) tex = null;
                }
                else
                {
                    // Try the exact printing's set first, then any printing of the card.
                    foreach (string url in Urls(name, set, version))
                    {
                        using (var req = UnityWebRequestTexture.GetTexture(url))
                        {
                            req.SetRequestHeader("User-Agent", "BattleForThePlanes/0.1 (free fan project)");
                            req.SetRequestHeader("Accept", "*/*");
                            yield return req.SendWebRequest();
                            if (req.result == UnityWebRequest.Result.Success)
                            {
                                tex = DownloadHandlerTexture.GetContent(req);
                                try { File.WriteAllBytes(file, req.downloadHandler.data); } catch (Exception) { }
                            }
                        }
                        yield return new WaitForSeconds(0.12f); // stay under Scryfall's 10 requests/second
                        if (tex != null) break;
                    }
                }

                if (tex != null)
                {
                    memory[key] = tex;
                }
                else
                {
                    failed.Add(key);
                }
                if (waiting.TryGetValue(key, out var list))
                {
                    waiting.Remove(key);
                    if (tex != null) foreach (var cb in list) cb(tex);
                }
            }
        }

        string FileFor(string key) => Path.Combine(cacheDir, SafeFileName(key) + ".jpg");

        /// <summary>Size of the card art saved on disk, in megabytes, and how many pictures that is.</summary>
        public float CacheMegabytes(out int files)
        {
            files = 0;
            long bytes = 0;
            try
            {
                foreach (var f in new DirectoryInfo(cacheDir).GetFiles("*.jpg")) { bytes += f.Length; files++; }
            }
            catch (Exception) { }
            return bytes / (1024f * 1024f);
        }

        /// <summary>Deletes the card art saved on disk. Pictures already on screen stay; the rest download again when needed.</summary>
        public int ClearCache()
        {
            int removed = 0;
            try
            {
                foreach (var f in new DirectoryInfo(cacheDir).GetFiles("*.jpg")) { f.Delete(); removed++; }
            }
            catch (Exception e) { Debug.LogWarning("Could not clear the card art cache: " + e.Message); }
            failed.Clear();
            return removed;
        }

        /// <summary>How many of these cards (name, set) have no art on disk yet.</summary>
        public int Missing(IEnumerable<(string name, string set)> cards)
        {
            var keys = new HashSet<string>();
            foreach (var c in cards)
            {
                string key = Key(c.name, c.set, "normal");
                if (!string.IsNullOrEmpty(c.name) && !memory.ContainsKey(key) && !File.Exists(FileFor(key))) keys.Add(key);
            }
            return keys.Count;
        }

        /// <summary>Downloads the art of many cards to the disk cache (e.g. both decks before a game), then calls
        /// <paramref name="done"/>. Scryfall's collection endpoint gives the image links 75 cards per request
        /// (well under its rate limit); the images themselves come from its image servers, a few at a time.</summary>
        public void Preload(IEnumerable<(string name, string set)> cards, Action<int, int> progress, Action done)
        {
            StartCoroutine(PreloadRoutine(new List<(string name, string set)>(cards), progress, done));
        }

        IEnumerator PreloadRoutine(List<(string name, string set)> cards, Action<int, int> progress, Action done)
        {
            var todo = new List<(string name, string set)>();
            var keys = new HashSet<string>();
            foreach (var c in cards)
            {
                string key = Key(c.name, c.set, "normal");
                if (string.IsNullOrEmpty(c.name) || memory.ContainsKey(key) || File.Exists(FileFor(key)) || !keys.Add(key)) continue;
                todo.Add(c);
            }
            int total = todo.Count, finished = 0, running = 0;
            progress?.Invoke(0, total);

            // 1. image links: first the exact printing, then any printing for the cards not found that way
            var urls = new Dictionary<string, string>();
            var retry = new List<(string name, string set)>();
            for (int i = 0; i < todo.Count; i += 75)
            {
                yield return Collection(todo.GetRange(i, Math.Min(75, todo.Count - i)), true, urls, retry);
                yield return new WaitForSeconds(0.12f);
            }
            var unknown = new List<(string name, string set)>();
            for (int i = 0; i < retry.Count; i += 75)
            {
                yield return Collection(retry.GetRange(i, Math.Min(75, retry.Count - i)), false, urls, unknown);
                yield return new WaitForSeconds(0.12f);
            }

            // 2. the images, six at a time
            foreach (var c in todo)
            {
                string key = Key(c.name, c.set, "normal");
                if (!urls.TryGetValue(key, out var url))
                {
                    finished++;
                    progress?.Invoke(finished, total);
                    continue;
                }
                while (running >= 6) yield return null;
                running++;
                StartCoroutine(Download(url, FileFor(key), () =>
                {
                    running--;
                    finished++;
                    progress?.Invoke(finished, total);
                }));
            }
            while (running > 0) yield return null;
            done?.Invoke();
        }

        IEnumerator Collection(List<(string name, string set)> batch, bool withSet, Dictionary<string, string> urls,
                               List<(string name, string set)> notFound)
        {
            var ids = new JArray();
            foreach (var c in batch)
            {
                var o = new JObject { ["name"] = c.name };
                if (withSet && !string.IsNullOrEmpty(c.set)) o["set"] = c.set.ToLowerInvariant();
                ids.Add(o);
            }
            byte[] body = Encoding.UTF8.GetBytes(new JObject { ["identifiers"] = ids }.ToString(Formatting.None));
            var found = new HashSet<string>();
            using (var req = new UnityWebRequest("https://api.scryfall.com/cards/collection", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(body);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.SetRequestHeader("Accept", "application/json");
                req.SetRequestHeader("User-Agent", "BattleForThePlanes/0.1 (free fan project)");
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    JArray data = null;
                    try { data = JObject.Parse(req.downloadHandler.text)["data"] as JArray; } catch (Exception) { }
                    if (data != null)
                        foreach (var token in data)
                        {
                            if (!(token is JObject card)) continue;
                            string img = (string)card["image_uris"]?["normal"];
                            if (img == null && card["card_faces"] is JArray faces && faces.Count > 0)
                                img = (string)faces[0]["image_uris"]?["normal"];
                            if (img == null) continue;
                            string cname = (string)card["name"] ?? "", cset = (string)card["set"] ?? "";
                            foreach (var c in batch)
                            {
                                if (!NameMatches(c.name, cname)) continue;
                                if (withSet && !string.Equals(c.set ?? "", cset, StringComparison.OrdinalIgnoreCase)) continue;
                                string key = Key(c.name, c.set, "normal");
                                urls[key] = img;
                                found.Add(key);
                            }
                        }
                }
            }
            foreach (var c in batch)
                if (!found.Contains(Key(c.name, c.set, "normal"))) notFound.Add(c);
        }

        // Forge names one face of a double-faced or split card; Scryfall names the whole card "A // B".
        static bool NameMatches(string forge, string scryfall) =>
            string.Equals(forge, scryfall, StringComparison.OrdinalIgnoreCase) ||
            scryfall.StartsWith(forge + " // ", StringComparison.OrdinalIgnoreCase) ||
            scryfall.EndsWith(" // " + forge, StringComparison.OrdinalIgnoreCase);

        IEnumerator Download(string url, string file, Action finished)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                req.SetRequestHeader("User-Agent", "BattleForThePlanes/0.1 (free fan project)");
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    try { File.WriteAllBytes(file, req.downloadHandler.data); } catch (Exception) { }
            }
            finished();
        }

        static IEnumerable<string> Urls(string name, string set, string version)
        {
            // Double-faced and split cards are named "A // B" on Scryfall; Forge gives the current face's name, which Scryfall also accepts.
            string n = UnityWebRequest.EscapeURL(name);
            if (!string.IsNullOrEmpty(set))
                yield return "https://api.scryfall.com/cards/named?format=image&version=" + version + "&exact=" + n + "&set=" + UnityWebRequest.EscapeURL(set.ToLowerInvariant());
            yield return "https://api.scryfall.com/cards/named?format=image&version=" + version + "&exact=" + n;
        }

        static string SafeFileName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace('|', '_');
        }
    }
}
