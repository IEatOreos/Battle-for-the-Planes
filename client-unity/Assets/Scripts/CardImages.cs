// Battle for the Planes - card art is never shipped with the game. It is downloaded at runtime
// from the Scryfall API (https://scryfall.com/docs/api), following its guidelines: a descriptive
// User-Agent, at most ~10 requests per second, results cached on disk, and attribution shown in
// the game. Images are not altered and are never put behind any paywall.
// Two pictures are used per card: the whole card (hand, previews) and Scryfall's own crop of the
// illustration (deck tiles, the board pieces on the battlefield). Wherever the illustration alone is
// shown, the whole card, with its artist and copyright line, is one hover away on the same screen.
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
        /// version: "normal" = the whole card, "art_crop" = just the illustration (deck tiles, board pieces).
        /// token: the card is a token ("Soldier Token"), which Scryfall files apart from real cards.</summary>
        public void Request(string cardName, string setCode, Action<Texture2D> onReady, string version = "normal",
                            bool jumpQueue = false, bool token = false)
        {
            if (string.IsNullOrEmpty(cardName)) return;
            string key = Key(cardName, setCode, version, token);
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

        // name|set for the whole card (as it always was, so art saved by earlier versions is still found),
        // name|set|version for the other pictures, and a fourth part "token" for tokens
        static string Key(string name, string set, string version, bool token = false)
        {
            if (string.IsNullOrEmpty(version)) version = "normal";
            if (token) return name + "|" + (set ?? "") + "|" + version + "|token";
            return name + "|" + (set ?? "") + (version == "normal" ? "" : "|" + version);
        }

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
                bool token = parts.Length > 3 && parts[3] == "token";
                string file = FileFor(key);

                Texture2D tex = null;
                if (File.Exists(file))
                {
                    tex = new Texture2D(2, 2);
                    if (!tex.LoadImage(File.ReadAllBytes(file))) tex = null;
                }
                else
                {
                    // Try the exact printing's set first, then any printing of the card. A token is looked
                    // up among Scryfall's tokens first (a token that copies a real card falls back to the card).
                    var urls = new List<string>();
                    if (token)
                    {
                        yield return TokenUrl(name, version, urls);
                        yield return new WaitForSeconds(0.12f);
                    }
                    urls.AddRange(Urls(name, set, version));
                    foreach (string url in urls)
                    {
                        using (var req = UnityWebRequest.Get(url))
                        {
                            req.SetRequestHeader("User-Agent", "BattleForThePlanes/0.1 (free fan project)");
                            req.SetRequestHeader("Accept", "*/*");
                            yield return req.SendWebRequest();
                            if (req.result == UnityWebRequest.Result.Success)
                            {
                                // decoded the same way as a picture read from disk, so it has the smaller
                                // copies (mipmaps) that keep it smooth when drawn small on the table
                                byte[] data = req.downloadHandler.data;
                                tex = new Texture2D(2, 2);
                                if (!tex.LoadImage(data)) tex = null;
                                else try { File.WriteAllBytes(file, data); } catch (Exception) { }
                            }
                        }
                        yield return new WaitForSeconds(0.12f); // stay under Scryfall's 10 requests/second
                        if (tex != null) break;
                    }
                }

                if (tex != null)
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Trilinear;
                    tex.anisoLevel = 4;       // the table is seen at a slant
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

        /// <summary>The pictures fetched ahead of a game: the whole card, and the illustration alone when
        /// the battlefield shows board pieces.</summary>
        static string[] PreloadVersions =>
            Settings.ArtPieces ? new[] { "normal", "art_crop" } : new[] { "normal" };

        bool Have(string key) => memory.ContainsKey(key) || File.Exists(FileFor(key));

        /// <summary>Is this picture of the card on this PC already (so asking for it shows it at once)?</summary>
        public bool Has(string cardName, string setCode, string version = "normal")
        {
            return !string.IsNullOrEmpty(cardName) && Have(Key(cardName, setCode, version));
        }

        /// <summary>How many pictures of these cards (name, set) are not on disk yet.</summary>
        public int Missing(IEnumerable<(string name, string set)> cards)
        {
            var keys = new HashSet<string>();
            var versions = PreloadVersions;
            foreach (var c in cards)
            {
                if (string.IsNullOrEmpty(c.name)) continue;
                foreach (string v in versions)
                {
                    string key = Key(c.name, c.set, v);
                    if (!Have(key)) keys.Add(key);
                }
            }
            return keys.Count;
        }

        /// <summary>Downloads the art of many cards to the disk cache (e.g. both decks before a game), then calls
        /// <paramref name="done"/>. Scryfall's collection endpoint gives the image links 75 cards per request
        /// (well under its rate limit); the images themselves come from its image servers, a few at a time.
        /// versions: which pictures to fetch (default: the ones a game needs); the deck editor asks for
        /// the whole card only.</summary>
        public void Preload(IEnumerable<(string name, string set)> cards, Action<int, int> progress, Action done,
                            string[] versions = null)
        {
            StartCoroutine(PreloadRoutine(new List<(string name, string set)>(cards), progress, done, versions ?? PreloadVersions));
        }

        IEnumerator PreloadRoutine(List<(string name, string set)> cards, Action<int, int> progress, Action done, string[] versions)
        {
            var todo = new List<(string name, string set)>();
            var names = new HashSet<string>();
            int total = 0;
            foreach (var c in cards)
            {
                if (string.IsNullOrEmpty(c.name) || !names.Add(Key(c.name, c.set, "normal"))) continue;
                int missing = 0;
                foreach (string v in versions)
                    if (!Have(Key(c.name, c.set, v))) missing++;
                if (missing == 0) continue;
                total += missing;
                todo.Add(c);
            }
            int finished = 0, running = 0;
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
                foreach (string v in versions)
                {
                    string key = Key(c.name, c.set, v);
                    if (Have(key)) continue;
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
                            var images = ImagesOf(card);
                            if (images == null || (string)images["normal"] == null) continue;
                            string cname = (string)card["name"] ?? "", cset = (string)card["set"] ?? "";
                            foreach (var c in batch)
                            {
                                if (!NameMatches(c.name, cname)) continue;
                                if (withSet && !string.Equals(c.set ?? "", cset, StringComparison.OrdinalIgnoreCase)) continue;
                                foreach (string v in new[] { "normal", "art_crop" })
                                {
                                    string img = (string)images[v];
                                    if (img != null) urls[Key(c.name, c.set, v)] = img;
                                }
                                found.Add(Key(c.name, c.set, "normal"));
                            }
                        }
                }
            }
            foreach (var c in batch)
                if (!found.Contains(Key(c.name, c.set, "normal"))) notFound.Add(c);
        }

        /// <summary>A Scryfall card's image links; a double-faced card keeps them on its front face.</summary>
        static JObject ImagesOf(JObject card)
        {
            var images = card["image_uris"] as JObject;
            if (images == null && card["card_faces"] is JArray faces && faces.Count > 0)
                images = faces[0]["image_uris"] as JObject;
            return images;
        }

        /// <summary>Finds a token's picture. Forge calls it "Soldier Token"; Scryfall lists it as the token
        /// "Soldier", which its name lookup skips, so this searches the tokens. Adds the link to
        /// <paramref name="urls"/> when one is found.</summary>
        IEnumerator TokenUrl(string name, string version, List<string> urls)
        {
            string bare = name.EndsWith(" Token") ? name.Substring(0, name.Length - 6) : name;
            string query = "!\"" + bare.Replace("\"", "") + "\" t:token";
            string url = "https://api.scryfall.com/cards/search?include_extras=true&unique=art&order=released&q=" +
                         UnityWebRequest.EscapeURL(query);
            using (var req = UnityWebRequest.Get(url))
            {
                req.SetRequestHeader("User-Agent", "BattleForThePlanes/0.1 (free fan project)");
                req.SetRequestHeader("Accept", "application/json");
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) yield break;
                try
                {
                    var data = JObject.Parse(req.downloadHandler.text)["data"] as JArray;
                    if (data == null) yield break;
                    foreach (var t in data)
                    {
                        var images = t is JObject card ? ImagesOf(card) : null;
                        string img = images != null ? (string)images[version] : null;
                        if (img == null) continue;
                        urls.Add(img);
                        break;
                    }
                }
                catch (Exception) { }
            }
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
