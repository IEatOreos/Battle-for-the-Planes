// Battle for the Planes - card art is never shipped with the game. It is downloaded at runtime
// from the Scryfall API (https://scryfall.com/docs/api), following its guidelines: a descriptive
// User-Agent, within its rate limits (see Wait and Get), results cached on disk, and attribution shown in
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
        readonly Queue<string> later = new Queue<string>();  // fetched to disk when nothing else waits (the next page)
        readonly HashSet<string> busy = new HashSet<string>();                     // being fetched right now
        readonly Dictionary<string, float> failedUntil = new Dictionary<string, float>(); // not found: asked again after this
        readonly Dictionary<string, int> tries = new Dictionary<string, int>();
        // name|set -> where Scryfall keeps that exact printing ("set/number/lang?format=image&version=normal"),
        // as the engine sends it with every card ("img")
        static readonly Dictionary<string, string> paths = new Dictionary<string, string>();
        string cacheDir;
        int running;

        // Scryfall's limits (https://scryfall.com/docs/api/rate-limits): name lookups, searches and the
        // collection endpoint 2 calls a second, its other calls 10 a second, its image servers none. Going
        // over earns "429 Too Many Requests" and a 30-second lock-out.
        const float SlowGap = 0.55f, FastGap = 0.11f, LockOut = 31f;
        const int Parallel = 4;
        enum Gate { Slow, Fast, None }
        enum Outcome { Ok, NotFound, Busy }
        float nextSlow, nextFast, pausedUntil;
        bool warnedBusy;

        void Awake()
        {
            Instance = this;
            cacheDir = Path.Combine(Application.persistentDataPath, "card-images");
            Directory.CreateDirectory(cacheDir);
            StartCoroutine(Worker());
        }

        /// <summary>Remembers where Scryfall keeps the pictures of the cards in an engine message: every
        /// object in it with a name, a set and an "img" path. Asking by that path is five times faster than
        /// asking by name.</summary>
        public static void Learn(JToken t)
        {
            if (t is JObject o)
            {
                if (o["name"] is JValue n && n.Type == JTokenType.String)
                    foreach (string field in new[] { "set", "setCode" })
                        if (o[field] is JValue) { SetOf(o, field); break; }
                foreach (var p in o.Properties())
                    if (p.Value is JContainer) Learn(p.Value);
            }
            else if (t is JArray a)
                foreach (var x in a)
                    if (x is JContainer) Learn(x);
        }

        /// <summary>
        /// The set to ask for a card's picture by: "SET#number" when the engine said which exact printing it is
        /// ("num" with its picture's path "img"), so a full-art or borderless card, or one of a set's several
        /// basic land arts, gets its own picture instead of sharing the set's regular one; else just "SET".
        /// Remembers where that printing's picture is on Scryfall. field: "set" (menus) or "setCode" (games).
        /// </summary>
        public static string SetOf(JObject card, string field = "set")
        {
            if (card == null) return null;
            string set = card.Value<string>(field), name = card.Value<string>("name");
            string img = card["img"] is JValue i && i.Type == JTokenType.String ? (string)i : null;
            string num = card["num"] is JValue v && v.Type != JTokenType.Null ? v.ToString() : null;
            if (string.IsNullOrEmpty(name) || img == null) return set;
            // the plain name|set path is the set's regular card, for a request that doesn't name the version
            string plain = name + "|" + (set ?? "");
            if (card["style"] == null || !paths.ContainsKey(plain)) paths[plain] = img;
            if (string.IsNullOrEmpty(num)) return set;
            string exact = (set ?? "") + "#" + num;
            paths[name + "|" + exact] = img;
            return exact;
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
            if (failedUntil.TryGetValue(key, out float until) && Time.realtimeSinceStartup < until) return;
            if (!waiting.TryGetValue(key, out var list))
            {
                list = new List<Action<Texture2D>>();
                waiting[key] = list;
                queue.Enqueue(key);
            }
            if (jumpQueue) urgent.Enqueue(key);
            list.Add(onReady);
        }

        /// <summary>Fetches these cards' pictures to disk while nothing more urgent is waiting (e.g. the next
        /// page of the card list), so they show at once later. Replaces the previous call's list.</summary>
        public void Prefetch(IEnumerable<(string name, string set)> cards, string version = "normal")
        {
            later.Clear();
            foreach (var c in cards)
            {
                if (string.IsNullOrEmpty(c.name)) continue;
                string key = Key(c.name, c.set, version);
                if (!Have(key)) later.Enqueue(key);
            }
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
            int startedThisFrame = 0;
            while (true)
            {
                // a few per frame: pictures already on disk are decoded at once, and many in one frame would stutter
                if (running >= Parallel || startedThisFrame >= 4 || (queue.Count == 0 && urgent.Count == 0 && later.Count == 0))
                {
                    startedThisFrame = 0;
                    yield return null;
                    continue;
                }
                bool ahead = urgent.Count == 0 && queue.Count == 0;
                string key = urgent.Count > 0 ? urgent.Dequeue() : queue.Count > 0 ? queue.Dequeue() : later.Dequeue();
                if (busy.Contains(key)) continue;                           // being fetched; it is shown when it arrives
                if (ahead ? waiting.ContainsKey(key) || Have(key) : !waiting.ContainsKey(key)) continue;
                busy.Add(key);
                running++;
                startedThisFrame++;
                StartCoroutine(Fetch(key));
            }
        }

        /// <summary>Gets one picture: from disk if it was saved before, otherwise from Scryfall (and saves it).
        /// Shows it to whoever asked for it. A picture Scryfall doesn't have is not asked for again for five
        /// minutes; one it was too busy to send is asked for again.</summary>
        IEnumerator Fetch(string key)
        {
            string[] parts = key.Split('|');
            string name = parts[0], set = parts.Length > 1 ? parts[1] : "";
            string version = parts.Length > 2 ? parts[2] : "normal";
            bool token = parts.Length > 3 && parts[3] == "token";
            string file = FileFor(key);

            byte[] data = null;
            var outcome = Outcome.NotFound;
            if (File.Exists(file))
            {
                try { data = File.ReadAllBytes(file); outcome = Outcome.Ok; } catch (Exception) { }
            }
            else
            {
                // The exact printing by its set and number when the engine said where it is, else by name in
                // its set, then any printing of the card. A token is looked up among Scryfall's tokens first
                // (a token that copies a real card falls back to the card).
                var urls = new List<(string url, Gate gate)>();
                if (token)
                {
                    var found = new List<string>();
                    yield return TokenUrl(name, version, found);
                    foreach (string u in found) urls.Add((u, Gate.None));
                }
                urls.AddRange(Urls(name, set, version));
                foreach (var u in urls)
                {
                    yield return Wait(u.gate);
                    Outcome got = Outcome.NotFound;
                    byte[] bytes = null;
                    yield return Get(u.url, (o, b) => { got = o; bytes = b; });
                    if (got == Outcome.Ok) { data = bytes; outcome = Outcome.Ok; break; }
                    if (got == Outcome.Busy) { outcome = Outcome.Busy; break; }
                }
                if (data != null)
                    try { File.WriteAllBytes(file, data); } catch (Exception) { }
            }

            Texture2D tex = null;
            if (data != null && waiting.ContainsKey(key))
            {
                // decoded the same way as a picture read from disk, so it has the smaller
                // copies (mipmaps) that keep it smooth when drawn small on the table
                tex = new Texture2D(2, 2);
                if (!tex.LoadImage(data)) { tex = null; outcome = Outcome.NotFound; try { File.Delete(file); } catch (Exception) { } }
            }
            busy.Remove(key);
            running--;

            if (tex != null)
            {
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Trilinear;
                tex.anisoLevel = 4;       // the table is seen at a slant
                memory[key] = tex;
                tries.Remove(key);
                if (waiting.TryGetValue(key, out var list))
                {
                    waiting.Remove(key);
                    foreach (var cb in list) cb(tex);
                }
            }
            else if (outcome == Outcome.Busy)
            {
                // Scryfall asked us to slow down, or the connection failed: still wanted, so ask again
                // (right after the pause for the first few times, then every half minute)
                if (waiting.ContainsKey(key))
                {
                    tries.TryGetValue(key, out int n);
                    tries[key] = n + 1;
                    StartCoroutine(AskAgain(key, n < 3 ? 0f : 30f));
                }
            }
            else if (outcome == Outcome.NotFound)
            {
                failedUntil[key] = Time.realtimeSinceStartup + 300f;
                tries.Remove(key);
                waiting.Remove(key);
            }
        }

        IEnumerator AskAgain(string key, float delay)
        {
            if (delay > 0) yield return new WaitForSecondsRealtime(delay);
            if (waiting.ContainsKey(key)) queue.Enqueue(key);
        }

        /// <summary>Waits for a free slot under Scryfall's rate limits (and out any lock-out).</summary>
        IEnumerator Wait(Gate gate)
        {
            if (gate == Gate.None) yield break;
            float now = Time.realtimeSinceStartup;
            float at = Mathf.Max(now, pausedUntil, gate == Gate.Slow ? nextSlow : nextFast);
            if (gate == Gate.Slow) nextSlow = at + SlowGap;
            nextFast = Mathf.Max(nextFast, at) + FastGap;
            while (Time.realtimeSinceStartup < at || Time.realtimeSinceStartup < pausedUntil) yield return null;
        }

        /// <summary>One download. A 429 (too many requests) pauses every call to Scryfall for 30 seconds,
        /// as Scryfall asks; a failed connection pauses them for a few seconds.</summary>
        IEnumerator Get(string url, Action<Outcome, byte[]> result)
        {
            using (var req = UnityWebRequest.Get(url))
            {
                req.SetRequestHeader("User-Agent", "BattleForThePlanes/0.1 (free fan project)");
                req.SetRequestHeader("Accept", "*/*");
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    result(Outcome.Ok, req.downloadHandler.data);
                    yield break;
                }
                long code = req.responseCode;
                if (code == 429)
                {
                    pausedUntil = Mathf.Max(pausedUntil, Time.realtimeSinceStartup + LockOut);
                    if (!warnedBusy) Debug.LogWarning("Scryfall asked the game to slow down; card pictures pause for 30 seconds.");
                    warnedBusy = true;
                    result(Outcome.Busy, null);
                }
                else if (code == 0 || code >= 500)
                {
                    pausedUntil = Mathf.Max(pausedUntil, Time.realtimeSinceStartup + 3f);
                    result(Outcome.Busy, null);
                }
                else result(Outcome.NotFound, null);
            }
        }

        // ------------------------------------------------------------------ download every card's picture

        /// <summary>Sends a message to the rules engine (set by the app once it is connected).</summary>
        public static Action<object> Ask;
        const string AllPref = "planes.artAll";

        public bool DownloadingAll { get; private set; }
        /// <summary>Progress of "download all": pictures done (saved before or just now) out of all cards.</summary>
        public int AllDone { get; private set; }
        public int AllTotal { get; private set; }
        public int AllFailed { get; private set; }
        float allStarted;
        int allFetched;
        Coroutine allRoutine;

        /// <summary>Starts saving every card's picture to this PC, in the background, at Scryfall's pace
        /// (about an hour for all of them). Pictures already saved are skipped, so it picks up where it left
        /// off; it also carries on by itself the next time the game starts, until it has finished.</summary>
        public void DownloadAll()
        {
            if (DownloadingAll || Ask == null) return;
            DownloadingAll = true;
            AllDone = AllTotal = AllFailed = allFetched = 0;
            PlayerPrefs.SetInt(AllPref, 1);
            PlayerPrefs.Save();
            Ask(new JObject { ["type"] = "card_pictures" });
        }

        /// <summary>Stops "download all". What it saved so far stays.</summary>
        public void StopDownloadAll()
        {
            if (allRoutine != null) StopCoroutine(allRoutine);
            allRoutine = null;
            DownloadingAll = false;
            PlayerPrefs.SetInt(AllPref, 0);
            PlayerPrefs.Save();
        }

        /// <summary>Carries on with "download all" if it was running when the game last closed.</summary>
        public void ResumeDownloadAll()
        {
            if (PlayerPrefs.GetInt(AllPref, 0) != 1 || allRoutine != null) return;
            DownloadingAll = false;      // the list was asked for but never came (the engine restarted): ask again
            DownloadAll();
        }

        /// <summary>Minutes left for "download all", from its pace so far (-1 = not known yet).</summary>
        public int AllMinutesLeft()
        {
            float spent = Time.realtimeSinceStartup - allStarted;
            if (!DownloadingAll || allFetched < 20 || spent < 5f) return -1;
            int left = AllTotal - AllDone;
            return Mathf.CeilToInt(left / (allFetched / spent) / 60f);
        }

        /// <summary>The engine's list of every card: [name, set, picture path].</summary>
        public void OnAllCards(JObject msg)
        {
            if (!DownloadingAll || !(msg["cards"] is JArray cards)) return;
            var list = new List<(string name, string set, string path)>();
            foreach (var t in cards)
                if (t is JArray c && c.Count >= 3 && c[0].Type == JTokenType.String)
                    list.Add(((string)c[0], (string)c[1] ?? "", c[2].Type == JTokenType.String ? (string)c[2] : null));
            if (allRoutine != null) StopCoroutine(allRoutine);
            allRoutine = StartCoroutine(AllRoutine(list));
        }

        IEnumerator AllRoutine(List<(string name, string set, string path)> cards)
        {
            AllTotal = cards.Count;
            AllDone = 0;
            var todo = new List<(string key, string url, Gate gate)>();
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                string key = Key(c.name, c.set, "normal");
                if (Have(key)) AllDone++;
                else if (c.path != null) todo.Add((key, ApiUrl(c.path, "normal"), Gate.Fast));
                else todo.Add((key, "https://api.scryfall.com/cards/named?format=image&version=normal&exact=" +
                                    UnityWebRequest.EscapeURL(c.name), Gate.Slow));
                if (i % 500 == 499) yield return null;    // checking 30,000 files takes a moment: keep the game smooth
            }
            allStarted = Time.realtimeSinceStartup;
            int inFlight = 0;
            foreach (var t in todo)
            {
                // the cards on screen come first: wait while any of them are loading
                while (inFlight >= 4 || urgent.Count > 0 || queue.Count > 0 || running > 0) yield return null;
                if (Have(t.key)) { AllDone++; continue; }
                inFlight++;
                StartCoroutine(SaveOne(t.key, t.url, t.gate, ok =>
                {
                    inFlight--;
                    AllDone++;
                    if (ok) allFetched++; else AllFailed++;
                }));
            }
            while (inFlight > 0) yield return null;
            Debug.Log("Download all card pictures: finished. " + AllFailed + " could not be found.");
            allRoutine = null;
            DownloadingAll = false;
            PlayerPrefs.SetInt(AllPref, 0);
            PlayerPrefs.Save();
        }

        IEnumerator SaveOne(string key, string url, Gate gate, Action<bool> done)
        {
            bool ok = false;
            for (int attempt = 0; attempt < 6 && !ok; attempt++)
            {
                yield return Wait(gate);
                Outcome got = Outcome.NotFound;
                byte[] data = null;
                yield return Get(url, (o, b) => { got = o; data = b; });
                if (got == Outcome.Ok)
                {
                    try { File.WriteAllBytes(FileFor(key), data); ok = true; } catch (Exception) { break; }
                }
                else if (got == Outcome.NotFound) break;
            }
            done(ok);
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
            failedUntil.Clear();
            return removed;
        }

        /// <summary>The pictures fetched ahead of a game: the whole card. Board pieces are card tiles cut from
        /// it, so the illustration alone is no longer needed.</summary>
        static string[] PreloadVersions => new[] { "normal" };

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

            // 1. Cards the engine said where to find are fetched by set and number (10 a second). For the
            //    rest, Scryfall's collection endpoint gives the image links, 75 cards per call (2 calls a
            //    second): first the exact printing, then any printing for the cards not found that way.
            var urls = new Dictionary<string, (string url, Gate gate)>();
            var lookUp = new List<(string name, string set)>();
            foreach (var c in todo)
            {
                if (paths.TryGetValue(Key(c.name, c.set, "normal"), out string path))
                    foreach (string v in versions) urls[Key(c.name, c.set, v)] = (ApiUrl(path, v), Gate.Fast);
                else lookUp.Add(c);
            }
            var retry = new List<(string name, string set)>();
            for (int i = 0; i < lookUp.Count; i += 75)
                yield return Collection(lookUp.GetRange(i, Math.Min(75, lookUp.Count - i)), true, urls, retry);
            var unknown = new List<(string name, string set)>();
            for (int i = 0; i < retry.Count; i += 75)
                yield return Collection(retry.GetRange(i, Math.Min(75, retry.Count - i)), false, urls, unknown);

            // 2. the images, six at a time
            foreach (var c in todo)
                foreach (string v in versions)
                {
                    string key = Key(c.name, c.set, v);
                    if (Have(key) || !urls.TryGetValue(key, out var u))
                    {
                        finished++;
                        progress?.Invoke(finished, total);
                        continue;
                    }
                    while (running >= 6) yield return null;
                    running++;
                    StartCoroutine(Download(u.url, u.gate, FileFor(key), () =>
                    {
                        running--;
                        finished++;
                        progress?.Invoke(finished, total);
                    }));
                }
            while (running > 0) yield return null;
            done?.Invoke();
        }

        IEnumerator Collection(List<(string name, string set)> batch, bool withSet, Dictionary<string, (string url, Gate gate)> urls,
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
            for (int attempt = 0; attempt < 3; attempt++)
            {
                yield return Wait(Gate.Slow);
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
                                        if (img != null) urls[Key(c.name, c.set, v)] = (img, Gate.None);
                                    }
                                    found.Add(Key(c.name, c.set, "normal"));
                                }
                            }
                        break;
                    }
                    if (req.responseCode == 429)
                        pausedUntil = Mathf.Max(pausedUntil, Time.realtimeSinceStartup + LockOut);
                    else if (req.responseCode != 0 && req.responseCode < 500) break;   // a real answer: don't ask again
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
            yield return Wait(Gate.Slow);
            using (var req = UnityWebRequest.Get(url))
            {
                req.SetRequestHeader("User-Agent", "BattleForThePlanes/0.1 (free fan project)");
                req.SetRequestHeader("Accept", "application/json");
                yield return req.SendWebRequest();
                if (req.responseCode == 429) pausedUntil = Mathf.Max(pausedUntil, Time.realtimeSinceStartup + LockOut);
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

        IEnumerator Download(string url, Gate gate, string file, Action finished)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                yield return Wait(gate);
                Outcome got = Outcome.NotFound;
                byte[] data = null;
                yield return Get(url, (o, b) => { got = o; data = b; });
                if (got == Outcome.Ok)
                {
                    try { File.WriteAllBytes(file, data); } catch (Exception) { }
                    break;
                }
                if (got == Outcome.NotFound) break;
            }
            finished();
        }

        /// <summary>Scryfall's address for a printing's picture, from the engine's path for the whole card.</summary>
        static string ApiUrl(string path, string version) =>
            "https://api.scryfall.com/cards/" + path.Replace("version=normal", "version=" + version);

        static IEnumerable<(string url, Gate gate)> Urls(string name, string set, string version)
        {
            // Double-faced and split cards are named "A // B" on Scryfall; Forge gives the current face's name, which Scryfall also accepts.
            string n = UnityWebRequest.EscapeURL(name);
            bool found = paths.TryGetValue(name + "|" + (set ?? ""), out string path);
            int hash = set == null ? -1 : set.IndexOf('#');
            if (hash >= 0) set = set.Substring(0, hash);    // "SET#number": by name, the set's own version is next best
            if (found)
                yield return (ApiUrl(path, version), Gate.Fast);
            else if (!string.IsNullOrEmpty(set))
                yield return ("https://api.scryfall.com/cards/named?format=image&version=" + version + "&exact=" + n + "&set=" + UnityWebRequest.EscapeURL(set.ToLowerInvariant()), Gate.Slow);
            yield return ("https://api.scryfall.com/cards/named?format=image&version=" + version + "&exact=" + n, Gate.Slow);
        }

        static string SafeFileName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace('|', '_');
        }
    }
}
