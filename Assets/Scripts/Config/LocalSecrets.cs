using System;
using System.IO;
using UnityEngine;

namespace StageReadyVR.Config
{
    /// <summary>
    /// The api keys the app uses, kept in one json file in app-private storage
    /// (persistentDataPath), so they are entered once and survive restarts, but
    /// are never part of the project, git, or the apk. A value saved in the file
    /// wins; otherwise the matching environment variable is used, which keeps
    /// editor setups that export keys in the shell working. Thread safe.
    /// </summary>
    public sealed class LocalSecrets
    {
        public const string AssemblyAi = "assemblyai";
        public const string OpenAi = "openai";

        public static readonly string[] KnownNames = { AssemblyAi, OpenAi };

        const string FileName = "api_keys.json";
        const int MinKeyLength = 16;
        const int MaxKeyLength = 512;

        [Serializable]
        sealed class SecretsFile
        {
            public string assemblyai = string.Empty;
            public string openai = string.Empty;
        }

        static LocalSecrets shared;
        static readonly object SharedGate = new object();

        readonly string path;
        readonly object gate = new object();

        public LocalSecrets(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("A storage directory is required.", nameof(directory));
            path = Path.Combine(Path.GetFullPath(directory), FileName);
        }

        /// <summary>The app-wide instance. The first call must be on the main thread because persistentDataPath is a Unity API.</summary>
        public static LocalSecrets Default
        {
            get
            {
                lock (SharedGate)
                {
                    return shared ?? (shared = new LocalSecrets(Path.Combine(Application.persistentDataPath, "config")));
                }
            }
        }

        public string FilePath => path;

        public static bool IsKnown(string name) => Array.IndexOf(KnownNames, name) >= 0;

        public static string EnvironmentVariableFor(string name)
        {
            switch (name)
            {
                case AssemblyAi: return "ASSEMBLYAI_API_KEY";
                case OpenAi: return "OPENAI_API_KEY";
                default: return null;
            }
        }

        /// <summary>The stored key, else the environment variable, else null.</summary>
        public string Get(string name)
        {
            if (!IsKnown(name)) return null;

            string stored;
            lock (gate) stored = Read(Load(), name);
            if (!string.IsNullOrWhiteSpace(stored)) return stored.Trim();

            string env = Environment.GetEnvironmentVariable(EnvironmentVariableFor(name));
            return string.IsNullOrWhiteSpace(env) ? null : env.Trim();
        }

        public bool Has(string name) => Get(name) != null;

        public bool HasAll
        {
            get
            {
                foreach (string name in KnownNames)
                    if (!Has(name)) return false;
                return true;
            }
        }

        /// <summary>
        /// Saves a key. An empty value clears it. Returns false with a message that is
        /// safe to show when the name is unknown, the value looks wrong, or the write fails.
        /// The message never contains the key itself.
        /// </summary>
        public bool Set(string name, string value, out string error)
        {
            error = null;
            if (!IsKnown(name)) { error = "Unknown key name."; return false; }

            string trimmed = (value ?? string.Empty).Trim();
            if (trimmed.Length > 0 && !LooksLikeKey(trimmed))
            {
                error = "That does not look like an api key. Paste the whole key without spaces.";
                return false;
            }

            lock (gate)
            {
                SecretsFile file = Load();
                Write(file, name, trimmed);
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    string temp = path + ".tmp";
                    File.WriteAllText(temp, JsonUtility.ToJson(file));
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(temp, path);
                    return true;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Debug.LogWarning("[LocalSecrets] saving failed: " + e.GetType().Name);
                    error = "The key could not be saved on this device.";
                    return false;
                }
            }
        }

        /// <summary>Printable characters only and a plausible length, so pasted whitespace or a pasted sentence is refused.</summary>
        public static bool LooksLikeKey(string value)
        {
            if (value == null || value.Length < MinKeyLength || value.Length > MaxKeyLength) return false;
            foreach (char c in value)
                if (c <= ' ' || c > '~') return false;
            return true;
        }

        SecretsFile Load()
        {
            if (!File.Exists(path)) return new SecretsFile();
            try
            {
                return JsonUtility.FromJson<SecretsFile>(File.ReadAllText(path)) ?? new SecretsFile();
            }
            catch (Exception e)
            {
                // never log the exception message, it may quote file content
                Debug.LogWarning("[LocalSecrets] key file unreadable, treating as empty: " + e.GetType().Name);
                return new SecretsFile();
            }
        }

        static string Read(SecretsFile file, string name)
        {
            switch (name)
            {
                case AssemblyAi: return file.assemblyai;
                case OpenAi: return file.openai;
                default: return null;
            }
        }

        static void Write(SecretsFile file, string name, string value)
        {
            switch (name)
            {
                case AssemblyAi: file.assemblyai = value; break;
                case OpenAi: file.openai = value; break;
            }
        }
    }
}
