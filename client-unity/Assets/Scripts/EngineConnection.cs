// Battle for the Planes - talks to the Forge engine server (Java) over a local TCP socket.
// One JSON object per line, both directions. See protocol/README.md in the repository.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Debug = UnityEngine.Debug;

namespace Planes
{
    public class EngineConnection : IDisposable
    {
        public const string Host = "127.0.0.1";
        public const int Port = 7777;

        readonly ConcurrentQueue<JObject> inbox = new ConcurrentQueue<JObject>();
        TcpClient client;
        StreamWriter writer;
        Thread readThread;
        volatile bool connected;

        public bool Connected => connected;

        /// <summary>Tries to connect once. Returns true on success.</summary>
        public bool TryConnect()
        {
            try
            {
                var c = new TcpClient();
                var result = c.BeginConnect(Host, Port, null, null);
                if (!result.AsyncWaitHandle.WaitOne(TimeSpan.FromMilliseconds(400)) || !c.Connected)
                {
                    c.Close();
                    return false;
                }
                c.EndConnect(result);
                c.NoDelay = true;
                client = c;
                var stream = c.GetStream();
                writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                var reader = new StreamReader(stream, new UTF8Encoding(false));
                connected = true;
                readThread = new Thread(() => ReadLoop(reader)) { IsBackground = true, Name = "planes-engine-reader" };
                readThread.Start();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        void ReadLoop(StreamReader reader)
        {
            try
            {
                string line;
                while (connected && (line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    try { inbox.Enqueue(JObject.Parse(line)); }
                    catch (Exception e) { Debug.LogWarning("Bad message from engine: " + e.Message); }
                }
            }
            catch (Exception) { /* disconnected */ }
            connected = false;
        }

        /// <summary>Next received message, or null. Call from the main thread (Update).</summary>
        public JObject Poll()
        {
            return inbox.TryDequeue(out var msg) ? msg : null;
        }

        public void Send(object message)
        {
            if (!connected) return;
            try
            {
                lock (writer) writer.WriteLine(JsonConvert.SerializeObject(message, Formatting.None));
            }
            catch (Exception e)
            {
                Debug.LogWarning("Send failed: " + e.Message);
                connected = false;
            }
        }

        public void Dispose()
        {
            connected = false;
            try { client?.Close(); } catch (Exception) { }
        }
    }

    /// <summary>Starts the engine server (java -jar server/target/planes-server.jar) if it isn't running yet.</summary>
    public static class EngineLauncher
    {
        static Process process;
        public static string LastError;

        /// <summary>The repository folder: client-unity/Assets -> client-unity -> repository.</summary>
        public static string RepoRoot =>
            Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", ".."));

        public static string JarPath => Path.Combine(RepoRoot, "server", "target", "planes-server.jar");

        /// <summary>A disposable review sandbox (Tools > Battle for the Planes > Review sandbox, editor only): a folder
        /// for the engine's decks and settings, so a review or a failure injected on purpose never touches the
        /// player's own. The engine then runs with its test hooks on, and with the jar in that folder if there is one.
        /// Null in normal play.</summary>
        public static string Sandbox => Environment.GetEnvironmentVariable("PLANES_REVIEW_SANDBOX");

        public static bool IsRunning => process != null && !process.HasExited;

        public static bool Start()
        {
            if (IsRunning) return true;
            string sandbox = Sandbox;
            string jar = !string.IsNullOrEmpty(sandbox) && File.Exists(Path.Combine(sandbox, "planes-server.jar")) ? Path.Combine(sandbox, "planes-server.jar") : JarPath;
            if (!File.Exists(jar))
            {
                LastError = "Engine not built yet. Run build-server.bat in the repository folder first.\n(" + jar + ")";
                return false;
            }
            string java = FindJava();
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = java,
                    Arguments = string.IsNullOrEmpty(sandbox) ? "-Xmx2g -jar \"" + jar + "\""
                        : "-Xmx2g -Dplanes.testHooks=true -Duser.home=\"" + Path.Combine(sandbox, "home") + "\" -jar \"" + jar + "\"",
                    WorkingDirectory = RepoRoot,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                // Give the engine its own settings folder, so it never touches the settings of a
                // regular Forge installation on this PC (Forge keeps them under %APPDATA%\Forge).
                string appData = Environment.GetEnvironmentVariable("APPDATA");
                string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                if (!string.IsNullOrEmpty(appData))
                    psi.EnvironmentVariables["APPDATA"] = Path.Combine(appData, "BattleForThePlanes", "engine");
                if (!string.IsNullOrEmpty(localAppData))
                    psi.EnvironmentVariables["LOCALAPPDATA"] = Path.Combine(localAppData, "BattleForThePlanes", "engine");
                if (!string.IsNullOrEmpty(sandbox))
                {
                    foreach (var dir in new[] { "appdata", "localappdata", "home" }) Directory.CreateDirectory(Path.Combine(sandbox, dir));
                    psi.EnvironmentVariables["APPDATA"] = Path.Combine(sandbox, "appdata");
                    psi.EnvironmentVariables["LOCALAPPDATA"] = Path.Combine(sandbox, "localappdata");
                }
                process = Process.Start(psi);
                process.OutputDataReceived += (s, e) => { if (e.Data != null && e.Data.StartsWith("[planes]")) Debug.Log("[engine] " + e.Data); };
                process.ErrorDataReceived += (s, e) => { if (e.Data != null && e.Data.Contains("Exception")) Debug.LogWarning("[engine] " + e.Data); };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                return true;
            }
            catch (Exception e)
            {
                LastError = "Could not start Java (" + java + "): " + e.Message +
                            "\nInstall Java 17 or newer (see README), then try again.";
                return false;
            }
        }

        static string FindJava()
        {
            string home = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (!string.IsNullOrEmpty(home))
            {
                string exe = Path.Combine(home, "bin", "java.exe");
                if (File.Exists(exe)) return exe;
                exe = Path.Combine(home, "bin", "java");
                if (File.Exists(exe)) return exe;
            }
            return "java";
        }

        public static void Stop()
        {
            try { if (IsRunning) process.Kill(); } catch (Exception) { }
            process = null;
        }
    }
}
