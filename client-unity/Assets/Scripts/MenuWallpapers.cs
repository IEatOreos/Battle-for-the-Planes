// Battle for the Planes - the main menu's background pictures, read at runtime from a folder on this PC
// (by default the Wizards of the Coast wallpapers in "OneDrive\Pictures\MTG WOTC BACKGROUNDS").
// Nothing from that folder is copied into the game: the pictures are loaded from disk while it runs.
//
// Three ways to show them, chosen in Settings > Menu background:
//   Random   - a new picture each time the menu opens (the default)
//   Rotating - moves on to the next picture on a timer while the menu is open
//   Static   - always the same picture
// If the folder is missing or has no pictures, the menu keeps the game's own backgrounds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace Planes
{
    public static class MenuWallpapers
    {
        public enum Mode { Random, Rotating, Static }

        public static readonly string[] ModeNames = { "Random", "Rotating", "Static" };
        public static readonly string[] EveryNames = { "15 s", "30 s", "1 min", "2 min", "5 min" };
        static readonly float[] EverySeconds = { 15, 30, 60, 120, 300 };

        const string Prefix = "planes.opt.";
        const string KeyMode = "wallMode", KeyEvery = "wallEvery", KeyFolder = "wallFolder", KeyStatic = "wallStatic", KeyLast = "wallLast";
        /// <summary>The settings keys this file owns, so "Restore" in Settings can clear them.</summary>
        public static readonly string[] Keys = { KeyMode, KeyEvery, KeyFolder, KeyStatic };

        static readonly string[] Extensions = { ".jpg", ".jpeg", ".png" };

        /// <summary>Where the wallpapers are, unless the player picks another folder.</summary>
        public static string DefaultFolder
        {
            get
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                return Path.Combine(home, "OneDrive", "Pictures", "MTG WOTC BACKGROUNDS");
            }
        }

        // ----------------------------------------------------------------- settings

        public static Mode CurrentMode
        {
            get { return (Mode)Mathf.Clamp(PlayerPrefs.GetInt(Prefix + KeyMode, 0), 0, 2); }
            set
            {
                if (value == CurrentMode) return;
                PlayerPrefs.SetInt(Prefix + KeyMode, (int)value);
                // Static keeps whatever is showing now (until a picture is picked from the list)
                if (value == Mode.Static && CurrentFile != null) PlayerPrefs.SetString(Prefix + KeyStatic, CurrentFile);
                PlayerPrefs.Save();
                shownAt = Time.unscaledTime;
                if (value == Mode.Static && CurrentFile == null && visitOpen) PickAndLoad();
                Raise();
            }
        }

        /// <summary>Index into EveryNames: how long each picture stays when rotating.</summary>
        public static int Every
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(Prefix + KeyEvery, 1), 0, EverySeconds.Length - 1); }
            set { PlayerPrefs.SetInt(Prefix + KeyEvery, value); PlayerPrefs.Save(); shownAt = Time.unscaledTime; Raise(); }
        }

        public static string Folder
        {
            get
            {
                string f = PlayerPrefs.GetString(Prefix + KeyFolder, "");
                return string.IsNullOrWhiteSpace(f) ? DefaultFolder : f;
            }
            set
            {
                string f = (value ?? "").Trim().Trim('"');
                if (string.Equals(f, DefaultFolder, StringComparison.OrdinalIgnoreCase)) f = "";
                PlayerPrefs.SetString(Prefix + KeyFolder, f);
                PlayerPrefs.Save();
                Rescan();
                if (visitOpen || Current != null) PickAndLoad();
                Raise();
            }
        }

        /// <summary>The file name (not the path) of the picture Static mode shows.</summary>
        public static string StaticFile
        {
            get { return PlayerPrefs.GetString(Prefix + KeyStatic, ""); }
        }

        // ----------------------------------------------------------------- state

        static List<string> files = new List<string>();   // full paths, sorted by name
        static string scannedFolder;
        static string problem;                              // why there are no pictures, if there are none
        static readonly List<string> bag = new List<string>(); // rotating: the pictures not yet shown this round
        static readonly System.Random rng = new System.Random();

        static Texture2D current, previous;
        static string currentPath, loadingPath;
        static int generation;
        static bool visitOpen;
        static float shownAt;

        /// <summary>Raised when the picture or anything the settings show has changed.</summary>
        public static event Action Changed;

        static void Raise() { if (Changed != null) Changed(); }

        /// <summary>True when the folder has pictures, so the menu shows them instead of its own art.</summary>
        public static bool Active
        {
            get { EnsureScanned(); return files.Count > 0; }
        }

        public static int Count { get { EnsureScanned(); return files.Count; } }

        /// <summary>Every picture's full path, sorted by name.</summary>
        public static IReadOnlyList<string> Files { get { EnsureScanned(); return files; } }

        /// <summary>Why no pictures were found (null when there are some).</summary>
        public static string Problem { get { EnsureScanned(); return problem; } }

        /// <summary>The picture on screen now (null until the first one has loaded).</summary>
        public static Texture2D Current { get { return current; } }

        public static string CurrentFile { get { return currentPath != null ? Path.GetFileName(currentPath) : null; } }

        public static bool Loading { get { return loadingPath != null; } }

        public static string LoadingFile { get { return loadingPath != null ? Path.GetFileName(loadingPath) : null; } }

        // ----------------------------------------------------------------- the menu's comings and goings

        /// <summary>The menu (or the title screen) has opened. In Random mode this picks a new picture,
        /// once per visit: switching pages inside the menu keeps it.</summary>
        public static void BeginVisit()
        {
            if (visitOpen) return;
            visitOpen = true;
            Rescan();   // picks up pictures added since the last visit
            if (files.Count == 0) { Raise(); return; }
            bool keep = current != null && currentPath != null && files.Contains(currentPath);
            switch (CurrentMode)
            {
                case Mode.Static:
                    if (keep && CurrentFile == StaticFile) { Raise(); return; }
                    break;
                case Mode.Rotating:
                    // carry on from where the slideshow was, unless that picture has had its turn
                    if (keep && Time.unscaledTime - shownAt < EverySeconds[Every]) { Raise(); return; }
                    break;
            }
            PickAndLoad();
        }

        /// <summary>A game has started: the next time the menu opens counts as a new visit.</summary>
        public static void EndVisit()
        {
            visitOpen = false;
        }

        /// <summary>Called every frame by a backdrop that shows the menu's picture: runs the Rotating timer.</summary>
        public static void Tick()
        {
            if (CurrentMode != Mode.Rotating || loadingPath != null || files.Count < 2) return;
            if (current == null) return;
            if (Time.unscaledTime - shownAt >= EverySeconds[Every]) Next();
        }

        /// <summary>Shows another picture now (Random and Rotating).</summary>
        public static void Next()
        {
            if (files.Count == 0) return;
            Load(CurrentMode == Mode.Rotating ? FromBag() : RandomPick());
        }

        /// <summary>Makes this picture the Static one and shows it.</summary>
        public static void Choose(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            PlayerPrefs.SetInt(Prefix + KeyMode, (int)Mode.Static);
            PlayerPrefs.SetString(Prefix + KeyStatic, Path.GetFileName(path));
            PlayerPrefs.Save();
            if (path != currentPath) Load(path);
            Raise();
        }

        /// <summary>"Restore" in Settings: back to Random, the default folder and timer.</summary>
        public static void ResetSettings()
        {
            foreach (var key in Keys) PlayerPrefs.DeleteKey(Prefix + key);
            PlayerPrefs.Save();
            scannedFolder = null;
            bag.Clear();
            if (visitOpen || current != null) { Rescan(); if (files.Count > 0) PickAndLoad(); }
            Raise();
        }

        // ----------------------------------------------------------------- names

        /// <summary>"2020 M21 - Teferi, Master Of Time - Yongjae Choi.jpg" -> card, artist and "M21 2020".</summary>
        public static void Describe(string file, out string card, out string artist, out string set)
        {
            string name = Path.GetFileNameWithoutExtension(file ?? "");
            card = name; artist = ""; set = "";
            int first = name.IndexOf(" - ", StringComparison.Ordinal);
            int last = name.LastIndexOf(" - ", StringComparison.Ordinal);
            if (first < 0) return;
            string head = name.Substring(0, first).Trim();
            if (last > first)
            {
                card = name.Substring(first + 3, last - first - 3).Trim();
                artist = name.Substring(last + 3).Trim();
            }
            else card = name.Substring(first + 3).Trim();
            // "2020 M21" -> "M21 2020"
            int sp = head.IndexOf(' ');
            set = sp > 0 && head.Substring(0, sp).All(char.IsDigit) ? head.Substring(sp + 1) + " " + head.Substring(0, sp) : head;
        }

        /// <summary>A one-line credit for a picture: "Teferi, Master Of Time  ·  art by Yongjae Choi  ·  M21 2020".</summary>
        public static string Credit(string file)
        {
            if (string.IsNullOrEmpty(file)) return "";
            Describe(file, out var card, out var artist, out var set);
            string s = card;
            if (artist.Length > 0) s += "  ·  art by " + artist;
            if (set.Length > 0) s += "  ·  " + set;
            return s;
        }

        // ----------------------------------------------------------------- folder

        static void EnsureScanned()
        {
            if (scannedFolder == null) Rescan();
        }

        static void Rescan()
        {
            string folder = Folder;
            scannedFolder = folder;
            problem = null;
            var found = new List<string>();
            try
            {
                if (!Directory.Exists(folder))
                    problem = "Folder not found";
                else
                {
                    foreach (var f in Directory.EnumerateFiles(folder))
                        if (Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())) found.Add(f);
                    if (found.Count == 0) problem = "No pictures in that folder";
                }
            }
            catch (Exception e)
            {
                problem = "Can't read that folder";
                Debug.LogWarning("Menu wallpapers: " + e.Message);
            }
            found.Sort(StringComparer.OrdinalIgnoreCase);
            files = found;
            bag.RemoveAll(p => !files.Contains(p));
        }

        // ----------------------------------------------------------------- picking

        static void PickAndLoad()
        {
            if (files.Count == 0) return;
            string pick = null;
            switch (CurrentMode)
            {
                case Mode.Static:
                    string want = StaticFile;
                    pick = files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), want, StringComparison.OrdinalIgnoreCase));
                    if (pick == null) pick = RandomPick(); // the chosen one was moved or deleted
                    break;
                case Mode.Rotating:
                    pick = FromBag();
                    break;
                default:
                    pick = RandomPick();
                    break;
            }
            Load(pick);
        }

        /// <summary>Any picture except the one on screen and the one shown last time the game ran.</summary>
        static string RandomPick()
        {
            if (files.Count == 1) return files[0];
            string last = PlayerPrefs.GetString(Prefix + KeyLast, "");
            var pool = files.Where(f => f != currentPath && Path.GetFileName(f) != last).ToList();
            if (pool.Count == 0) pool = files.Where(f => f != currentPath).ToList();
            return pool[rng.Next(pool.Count)];
        }

        /// <summary>Rotating: every picture once, in a shuffled order, before any repeats.</summary>
        static string FromBag()
        {
            if (bag.Count == 0)
            {
                bag.AddRange(files);
                for (int i = bag.Count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    var t = bag[i]; bag[i] = bag[j]; bag[j] = t;
                }
                if (bag.Count > 1 && bag[0] == currentPath) { bag.RemoveAt(0); bag.Add(currentPath); }
            }
            var next = bag[0];
            bag.RemoveAt(0);
            return next;
        }

        // ----------------------------------------------------------------- loading

        /// <summary>Reads the file on a background thread, then turns it into a texture.</summary>
        static async void Load(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            int gen = ++generation;
            loadingPath = path;
            Raise();
            byte[] bytes = null;
            try
            {
                bytes = await Task.Run(() => File.ReadAllBytes(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning("Menu wallpapers: can't read " + path + ": " + e.Message);
            }
            if (gen != generation || !Application.isPlaying) return; // a newer pick took over
            loadingPath = null;

            Texture2D tex = null;
            if (bytes != null)
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = Path.GetFileName(path) };
                if (tex.LoadImage(bytes, true))
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Trilinear;
                    tex.anisoLevel = 2;
                }
                else
                {
                    UnityEngine.Object.Destroy(tex);
                    tex = null;
                }
            }
            if (tex == null)
            {
                // a broken file: leave it out and try another
                files.Remove(path);
                bag.Remove(path);
                if (files.Count == 0) problem = "No pictures in that folder could be opened";
                if (files.Count > 0) PickAndLoad(); else Raise();
                return;
            }

            // keep the picture that is fading out, free the one before it
            if (previous != null) UnityEngine.Object.Destroy(previous);
            previous = current;
            current = tex;
            currentPath = path;
            shownAt = Time.unscaledTime;
            PlayerPrefs.SetString(Prefix + KeyLast, Path.GetFileName(path));
            PlayerPrefs.Save();
            Raise();
        }
    }
}
