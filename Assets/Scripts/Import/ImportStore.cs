using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;

namespace StageReadyVR.Import
{
    public sealed class SaveResult
    {
        public bool Success { get; private set; }
        public string Message { get; private set; }
        public ImportedFile File { get; private set; }

        public static SaveResult Fail(string message)
        {
            return new SaveResult { Success = false, Message = message };
        }

        public static SaveResult Ok(ImportedFile file)
        {
            return new SaveResult { Success = true, Message = "Imported " + file.displayName + ".", File = file };
        }
    }

    [Serializable]
    internal sealed class ImportIndex
    {
        // 2 introduced separate teleprompter and held slots; older indexes read as 0
        public const int CurrentVersion = 2;
        public int version;

        public List<ImportedFile> files = new List<ImportedFile>();

        // empty means no deck is projected; JsonUtility writes null strings as empty
        public string activePresentationId = string.Empty;

        // empty means no script scrolls on the teleprompter
        public string activeTeleprompterId = string.Empty;

        // empty means nothing is held in the hand during sessions
        public string activeHeldId = string.Empty;

        // -1 means this setting was not written by an older index.
        public int teleprompterPace = -1;

        // read only to migrate version 0 and 1 indexes, which shared one notes slot
        public string activeNotesId = string.Empty;
        public int scriptDisplay;
        public int teleprompterEnabled = -1;
    }

    /// <summary>Which session aid a file is chosen for.</summary>
    public enum SessionSlot
    {
        Presentation,   // pdf slides projected behind the speaker
        Teleprompter,   // a text script scrolling at eye level
        Held            // index cards or a script held at chest height
    }

    /// <summary>
    /// Keeps imported files in one app-private folder with a json index.
    /// Files are stored under a generated name, so nothing the client sends
    /// can influence a path on disk. Safe to call from any thread.
    /// </summary>
    public sealed class ImportStore
    {
        const string IndexFileName = "index.json";

        // the index is plain json on disk, so entries are re-checked on load
        static readonly Regex StoredNamePattern = new Regex("^[0-9a-f]{32}\\.(txt|pdf)$", RegexOptions.Compiled);

        readonly string root;
        readonly object gate = new object();

        public ImportStore(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory))
                throw new ArgumentException("A storage directory is required.", nameof(rootDirectory));
            root = Path.GetFullPath(rootDirectory);
        }

        /// <summary>Must be called on the main thread because persistentDataPath is a Unity API.</summary>
        public static ImportStore CreateDefault()
        {
            return new ImportStore(Path.Combine(Application.persistentDataPath, "Imports"));
        }

        public string RootDirectory => root;

        public SaveResult Save(byte[] data, string originalName, ImportKind kind)
        {
            ValidationResult check = ImportValidator.Validate(data, originalName, kind);
            if (!check.IsValid) return SaveResult.Fail(check.Message);

            lock (gate)
            {
                string storedPath = null;
                try
                {
                    Directory.CreateDirectory(root);

                    string id = Guid.NewGuid().ToString("N");
                    string storedName = id + (check.IsPdf ? ".pdf" : ".txt");
                    storedPath = Path.Combine(root, storedName);
                    WriteReplacing(storedPath, check.Data);

                    var entry = new ImportedFile
                    {
                        id = id,
                        displayName = check.DisplayName,
                        kind = check.Kind,
                        storedFileName = storedName,
                        sizeBytes = check.Data.LongLength,
                        importedAtUtc = DateTime.UtcNow.ToString("o")
                    };

                    ImportIndex index = LoadIndex();
                    index.files.Add(entry);
                    WriteIndex(index);

                    return SaveResult.Ok(entry);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Debug.LogWarning("[ImportStore] save failed: " + e.Message);
                    TryDelete(storedPath);
                    return SaveResult.Fail("The file could not be saved on this device. Check that there is free storage space.");
                }
            }
        }

        /// <summary>All imports whose file still exists, newest first.</summary>
        public IReadOnlyList<ImportedFile> List()
        {
            lock (gate)
            {
                var result = new List<ImportedFile>();
                foreach (ImportedFile entry in LoadIndex().files)
                {
                    if (File.Exists(Path.Combine(root, entry.storedFileName))) result.Add(entry);
                }
                result.Reverse();
                return result;
            }
        }

        public ImportedFile Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (ImportedFile entry in List())
            {
                if (entry.id == id) return entry;
            }
            return null;
        }

        /// <summary>Reads a stored text script or text index cards. On failure, error holds a message that is safe to show the user.</summary>
        public bool TryReadText(string id, out string text, out string error)
        {
            text = null;
            error = null;

            ImportedFile entry = Get(id);
            if (entry == null || !entry.IsNotes || entry.IsPdf)
            {
                error = "Those notes could not be found. Import them again.";
                return false;
            }

            try
            {
                byte[] bytes;
                lock (gate) bytes = File.ReadAllBytes(Path.Combine(root, entry.storedFileName));

                if (ImportValidator.TryDecodeText(bytes, out text) && text.Trim().Length > 0) return true;
                error = "Those notes are empty or damaged. Import them again.";
                return false;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[ImportStore] read failed: " + e.Message);
                error = "Those notes could not be read. Import them again.";
                return false;
            }
        }

        /// <summary>Full path of a stored presentation for a later renderer, or null if it is missing.</summary>
        public string GetPresentationPath(string id)
        {
            ImportedFile entry = Get(id);
            if (entry == null || entry.kind != ImportKind.Presentation) return null;
            return Path.Combine(root, entry.storedFileName);
        }

        /// <summary>Full path of any stored pdf, such as pdf index cards, or null if it is missing or text.</summary>
        public string GetPdfPath(string id)
        {
            ImportedFile entry = Get(id);
            if (entry == null || !entry.IsPdf) return null;
            return Path.Combine(root, entry.storedFileName);
        }

        /// <summary>True when the file may fill the slot: slides need a pdf deck, the teleprompter a text script, held notes any script or cards.</summary>
        public static bool Accepts(SessionSlot slot, ImportedFile file)
        {
            if (file == null) return false;
            switch (slot)
            {
                case SessionSlot.Presentation: return file.kind == ImportKind.Presentation;
                case SessionSlot.Teleprompter: return file.kind == ImportKind.Script && !file.IsPdf;
                case SessionSlot.Held: return file.IsNotes;
                default: return false;
            }
        }

        /// <summary>
        /// Chooses the file for a session slot. Null or empty clears it.
        /// Returns false when the file cannot fill that slot or the index cannot be written.
        /// </summary>
        public bool SetActive(SessionSlot slot, string id) => SetActive(slot, id, out _);

        /// <summary>
        /// Chooses the file for a session slot, as above. The teleprompter and held notes
        /// share the left stick, so choosing one clears the other; clearedSlot names the
        /// slot that was cleared, or is null when nothing else changed.
        /// </summary>
        public bool SetActive(SessionSlot slot, string id, out SessionSlot? clearedSlot)
        {
            clearedSlot = null;
            lock (gate)
            {
                ImportIndex index = LoadIndex();
                string next = string.Empty;

                if (!string.IsNullOrEmpty(id))
                {
                    ImportedFile entry = index.files.Find(f => f.id == id);
                    if (!Accepts(slot, entry)) return false;
                    if (!File.Exists(Path.Combine(root, entry.storedFileName))) return false;
                    next = id;
                }

                bool choosing = !string.IsNullOrEmpty(next);
                SessionSlot? cleared = null;
                switch (slot)
                {
                    case SessionSlot.Presentation: index.activePresentationId = next; break;
                    case SessionSlot.Teleprompter:
                        index.activeTeleprompterId = next;
                        if (choosing && !string.IsNullOrEmpty(index.activeHeldId)) { index.activeHeldId = string.Empty; cleared = SessionSlot.Held; }
                        break;
                    case SessionSlot.Held:
                        index.activeHeldId = next;
                        if (choosing && !string.IsNullOrEmpty(index.activeTeleprompterId)) { index.activeTeleprompterId = string.Empty; cleared = SessionSlot.Teleprompter; }
                        break;
                    default: return false;
                }
                if (!SaveIndex(index, "selecting " + slot)) return false;
                clearedSlot = cleared;
                return true;
            }
        }

        /// <summary>The file chosen for a slot, or null when none is chosen, its file is gone, or it no longer fits.</summary>
        public ImportedFile GetActive(SessionSlot slot)
        {
            string id;
            lock (gate)
            {
                ImportIndex index = LoadIndex();
                switch (slot)
                {
                    case SessionSlot.Presentation: id = index.activePresentationId; break;
                    case SessionSlot.Teleprompter: id = index.activeTeleprompterId; break;
                    case SessionSlot.Held: id = index.activeHeldId; break;
                    default: return null;
                }
            }
            if (string.IsNullOrEmpty(id)) return null;

            // the lookup only returns entries whose file exists, so a stale id reads as none
            ImportedFile entry = Get(id);
            return Accepts(slot, entry) ? entry : null;
        }

        /// <summary>Chooses the deck projected during sessions. Null or empty clears it.</summary>
        public bool SetActivePresentation(string id) => SetActive(SessionSlot.Presentation, id);

        /// <summary>The deck chosen for sessions, or null when none is chosen or its file is gone.</summary>
        public ImportedFile GetActivePresentation() => GetActive(SessionSlot.Presentation);

        /// <summary>Reads the named setup pace, defaulting to Medium for older imports.</summary>
        public TeleprompterPace GetTeleprompterPace()
        {
            int raw;
            lock (gate) raw = LoadIndex().teleprompterPace;
            return Enum.IsDefined(typeof(TeleprompterPace), raw)
                ? (TeleprompterPace)raw
                : TeleprompterPace.Medium;
        }

        /// <summary>Saves the named teleprompter pace.</summary>
        public bool SetTeleprompterPace(TeleprompterPace pace)
        {
            if (!Enum.IsDefined(typeof(TeleprompterPace), pace)) return false;

            lock (gate)
            {
                ImportIndex index = LoadIndex();
                index.teleprompterPace = (int)pace;
                return SaveIndex(index, "saving teleprompter pace");
            }
        }

        public bool Delete(string id)
        {
            lock (gate)
            {
                ImportIndex index = LoadIndex();
                int at = index.files.FindIndex(f => f.id == id);
                if (at < 0) return false;

                string path = Path.Combine(root, index.files[at].storedFileName);
                index.files.RemoveAt(at);
                if (index.activePresentationId == id) index.activePresentationId = string.Empty;
                if (index.activeTeleprompterId == id) index.activeTeleprompterId = string.Empty;
                if (index.activeHeldId == id) index.activeHeldId = string.Empty;

                try
                {
                    WriteIndex(index);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Debug.LogWarning("[ImportStore] delete failed: " + e.Message);
                    return false;
                }

                TryDelete(path);
                return true;
            }
        }

        string IndexPath => Path.Combine(root, IndexFileName);

        // a missing or damaged index must never block importing, so it reads as empty
        ImportIndex LoadIndex()
        {
            var index = new ImportIndex();
            if (!File.Exists(IndexPath)) return index;

            try
            {
                ImportIndex loaded = JsonUtility.FromJson<ImportIndex>(File.ReadAllText(IndexPath));
                if (loaded?.files == null) return index;

                foreach (ImportedFile entry in loaded.files)
                {
                    bool sane = entry != null
                        && !string.IsNullOrEmpty(entry.id)
                        && !string.IsNullOrEmpty(entry.storedFileName)
                        && StoredNamePattern.IsMatch(entry.storedFileName);
                    if (sane) index.files.Add(entry);
                }

                // only keep ids that still name a surviving entry
                index.activePresentationId = Surviving(index, loaded.activePresentationId);
                index.teleprompterPace = loaded.teleprompterPace;

                if (loaded.version >= 2)
                {
                    index.activeTeleprompterId = Surviving(index, loaded.activeTeleprompterId);
                    index.activeHeldId = Surviving(index, loaded.activeHeldId);
                }
                else
                {
                    MigrateSharedNotesSlot(index, loaded);
                }

                // an index saved before the two became exclusive may hold both; the teleprompter
                // already had the stick then, so it is the one kept
                if (!string.IsNullOrEmpty(index.activeTeleprompterId)) index.activeHeldId = string.Empty;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ImportStore] index unreadable, starting empty: " + e.Message);
            }
            return index;
        }

        static string Surviving(ImportIndex index, string id)
        {
            return !string.IsNullOrEmpty(id) && index.files.Exists(f => f.id == id) ? id : string.Empty;
        }

        // older indexes kept one notes slot plus a held or teleprompter switch; the choice
        // moves to the slot it was shown in so an update never changes what a user sees
        static void MigrateSharedNotesSlot(ImportIndex index, ImportIndex loaded)
        {
            string notes = Surviving(index, loaded.activeNotesId);
            if (string.IsNullOrEmpty(notes)) return;

            ImportedFile entry = index.files.Find(f => f.id == notes);
            bool teleprompterChosen = loaded.teleprompterEnabled < 0
                ? loaded.scriptDisplay == 1
                : loaded.teleprompterEnabled != 0 && loaded.scriptDisplay == 1;

            if (teleprompterChosen && Accepts(SessionSlot.Teleprompter, entry)) index.activeTeleprompterId = notes;
            else if (Accepts(SessionSlot.Held, entry)) index.activeHeldId = notes;
        }

        // every write stores the current layout, so a migrated index is never migrated twice
        void WriteIndex(ImportIndex index)
        {
            index.version = ImportIndex.CurrentVersion;
            index.activeNotesId = string.Empty;
            index.scriptDisplay = 0;
            index.teleprompterEnabled = -1;
            WriteReplacing(IndexPath, System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(index)));
        }

        bool SaveIndex(ImportIndex index, string operation)
        {
            try
            {
                Directory.CreateDirectory(root);
                WriteIndex(index);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[ImportStore] " + operation + " failed: " + e.Message);
                return false;
            }
        }

        // write to a temp file first so a crash never leaves a half written target
        static void WriteReplacing(string path, byte[] bytes)
        {
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        static void TryDelete(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(path + ".tmp")) File.Delete(path + ".tmp");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[ImportStore] cleanup failed: " + e.Message);
            }
        }
    }
}
