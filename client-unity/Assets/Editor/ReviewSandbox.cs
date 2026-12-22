// Battle for the Planes - a disposable review sandbox for Play mode (Step 3.8 review). Tools > Battle for the Planes >
// Review sandbox > Play in a disposable sandbox starts Play with everything the player keeps moved aside:
//   - the profile and the ranked ladder go to a scratch folder (Profile.PathOverride, RankedBots.PathOverride);
//   - the settings (PlayerPrefs) go to another product name, so the player's own registry key is never written;
//   - the engine keeps its decks under the scratch folder, with its test hooks on (failed writes on purpose), and
//     runs the jar from %TEMP%/PlanesReviewSandbox/planes-server.jar when one was put there.
// Leaving Play puts every one of those back and reloads the scripts, so no sandbox state lives on in the editor.
// The scratch folder is %TEMP%/PlanesReviewSandbox/<time>; nothing in it is ever read by normal play.
using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Planes.EditorTools
{
    [InitializeOnLoad]
    public static class ReviewSandbox
    {
        const string KeyRoot = "planes.reviewSandbox.root", KeyProduct = "planes.reviewSandbox.product";
        public const string Suffix = " (review sandbox)";

        static ReviewSandbox()
        {
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.playModeStateChanged += OnPlayMode;
            // the editor reloaded while a sandbox was set up (or it crashed in one): put things back first
            if (!EditorApplication.isPlayingOrWillChangePlaymode && SessionState.GetString(KeyRoot, "") != "") Restore();
        }

        public static bool Active => !string.IsNullOrEmpty(SessionState.GetString(KeyRoot, ""));
        public static string Root => SessionState.GetString(KeyRoot, "");

        /// <summary>The jar the sandbox's engine runs, if one was put there (else the repository's own).</summary>
        public static string JarDrop => Path.Combine(Path.GetTempPath(), "PlanesReviewSandbox", "planes-server.jar");

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Play in a disposable sandbox")]
        public static void PlayInSandbox()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogError("ReviewSandbox: stop Play first."); return; }
            if (Active) Restore();
            StopEngines();
            string root = Path.Combine(Path.GetTempPath(), "PlanesReviewSandbox", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(root);
            if (File.Exists(JarDrop)) File.Copy(JarDrop, Path.Combine(root, "planes-server.jar"), true);
            SessionState.SetString(KeyProduct, PlayerSettings.productName);
            SessionState.SetString(KeyRoot, root);
            Apply(root);
            Debug.Log("ReviewSandbox: Play in " + root + "  (settings under \"" + PlayerSettings.productName + "\", engine jar " +
                      (File.Exists(Path.Combine(root, "planes-server.jar")) ? "from the sandbox" : "from server/target") + ")");
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Tools/Battle for the Planes/Review sandbox/Put everything back")]
        public static void PutBack()
        {
            if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; return; }     // leaving Play puts it back
            Restore();
        }

        static void Apply(string root)
        {
            PlayerSettings.productName = SessionState.GetString(KeyProduct, PlayerSettings.productName) + Suffix;
            Environment.SetEnvironmentVariable("PLANES_REVIEW_SANDBOX", root);
            Profile.PathOverride = Path.Combine(root, "profile.json");
            RankedBots.PathOverride = Path.Combine(root, "ranked_ladder.dat");
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (!Active) return;
            if (change == PlayModeStateChange.ExitingEditMode) Apply(Root);
            if (change == PlayModeStateChange.EnteredEditMode) Restore();
        }

        static void Restore()
        {
            try { EngineLauncher.Stop(); } catch (Exception) { }
            StopEngines();
            string product = SessionState.GetString(KeyProduct, "");
            if (product != "" && PlayerSettings.productName != product) PlayerSettings.productName = product;
            if (PlayerSettings.productName.EndsWith(Suffix)) PlayerSettings.productName = PlayerSettings.productName.Substring(0, PlayerSettings.productName.Length - Suffix.Length);
            Environment.SetEnvironmentVariable("PLANES_REVIEW_SANDBOX", null);
            Profile.PathOverride = null;
            RankedBots.PathOverride = null;
            SessionState.EraseString(KeyRoot);
            SessionState.EraseString(KeyProduct);
            AssetDatabase.SaveAssets();
            Debug.Log("ReviewSandbox: put back (settings under \"" + PlayerSettings.productName + "\"). Reloading the scripts so nothing of the sandbox stays in memory.");
            EditorUtility.RequestScriptReload();
        }

        /// <summary>Closes any engine still running (the same as build-server.bat does), so Play starts its own.</summary>
        public static void StopEngines()
        {
            try
            {
                var psi = new ProcessStartInfo("powershell", "-NoProfile -Command \"Get-CimInstance Win32_Process | Where-Object { $_.Name -like 'java*' -and $_.CommandLine -like '*planes-server*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }\"")
                { UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi)) p.WaitForExit(15000);
            }
            catch (Exception e) { Debug.LogWarning("ReviewSandbox: could not close the engine: " + e.Message); }
        }

        /// <summary>For the checks: where things go now.</summary>
        public static string Describe()
        {
            return "persistentDataPath=" + Application.persistentDataPath + "  product=" + PlayerSettings.productName +
                   "  sandbox=" + Environment.GetEnvironmentVariable("PLANES_REVIEW_SANDBOX") + "  profile=" + Profile.PathOverride;
        }
    }
}
