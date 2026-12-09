// Battle for the Planes - card art is never shipped with the game. It is downloaded at runtime
// from the Scryfall API (https://scryfall.com/docs/api), following its guidelines: a descriptive
// User-Agent, at most ~10 requests per second, results cached on disk, and attribution shown in
// the game. Images are not altered and are never put behind any paywall.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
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
        readonly HashSet<string> failed = new HashSet<string>();
        string cacheDir;

        void Awake()
        {
            Instance = this;
            cacheDir = Path.Combine(Application.persistentDataPath, "card-images");
            Directory.CreateDirectory(cacheDir);
            StartCoroutine(Worker());
        }

        /// <summary>Asks for the art of a card. The callback runs once the image is available (maybe immediately).</summary>
        public void Request(string cardName, string setCode, Action<Texture2D> onReady)
        {
            if (string.IsNullOrEmpty(cardName)) return;
            string key = Key(cardName, setCode);
            if (memory.TryGetValue(key, out var tex)) { onReady(tex); return; }
            if (failed.Contains(key)) return;
            if (!waiting.TryGetValue(key, out var list))
            {
                list = new List<Action<Texture2D>>();
                waiting[key] = list;
                queue.Enqueue(key);
            }
            list.Add(onReady);
        }

        static string Key(string name, string set) => name + "|" + (set ?? "");

        IEnumerator Worker()
        {
            while (true)
            {
                if (queue.Count == 0) { yield return null; continue; }
                string key = queue.Dequeue();
                string[] parts = key.Split('|');
                string name = parts[0], set = parts.Length > 1 ? parts[1] : "";
                string file = Path.Combine(cacheDir, SafeFileName(key) + ".jpg");

                Texture2D tex = null;
                if (File.Exists(file))
                {
                    tex = new Texture2D(2, 2);
                    if (!tex.LoadImage(File.ReadAllBytes(file))) tex = null;
                }
                else
                {
                    // Try the exact printing's set first, then any printing of the card.
                    foreach (string url in Urls(name, set))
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

        static IEnumerable<string> Urls(string name, string set)
        {
            // Double-faced and split cards are named "A // B" on Scryfall; Forge gives the current face's name, which Scryfall also accepts.
            string n = UnityWebRequest.EscapeURL(name);
            if (!string.IsNullOrEmpty(set))
                yield return "https://api.scryfall.com/cards/named?format=image&version=normal&exact=" + n + "&set=" + UnityWebRequest.EscapeURL(set.ToLowerInvariant());
            yield return "https://api.scryfall.com/cards/named?format=image&version=normal&exact=" + n;
        }

        static string SafeFileName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace('|', '_');
        }
    }
}
