using System;
using System.Collections.Generic;
using System.Text;
using StageReadyVR.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StageReadyVR.Import
{
    /// <summary>
    /// The menu panel for importing files and choosing the session aids: projected
    /// slides, plus either a teleprompter script or one held item (cards or a
    /// script), never both, because both are driven by the left thumbstick. The upload server runs only while this panel is visible, because
    /// it starts in OnEnable and the controller stops it in its own OnDisable.
    /// </summary>
    public class ImportScreen : MonoBehaviour
    {
        // lines of the file list shown around the highlighted file
        public const int ListWindow = 3;

        // seconds a first delete press stays armed waiting for the confirming press
        const float DeleteConfirmSeconds = 4f;

        [SerializeField] ImportController controller;
        [Tooltip("The panel to hide while this one is open and to restore on close")]
        [SerializeField] GameObject menuPanel;

        [Header("Text")]
        [SerializeField] TMP_Text instructionText;
        [SerializeField] TMP_Text urlText;
        [SerializeField] TMP_Text pinText;
        [SerializeField] TMP_Text statusText;
        [SerializeField] TMP_Text filesText;
        [SerializeField] TMP_Text presentationText;
        [SerializeField] TMP_Text teleprompterText;
        [SerializeField] TMP_Text heldText;
        [SerializeField] TMP_Text paceText;
        [SerializeField] TMP_Text keysText;

        [Header("Buttons")]
        [SerializeField] Button deleteButton;

        int selectedFile;
        float deleteArmedUntil = -1f;

        /// <summary>Raised after the panel closes, so a menu can refresh what it shows.</summary>
        public event Action Closed;

        public ImportController Controller => controller;

        // ── slot pickers, one parameterless method per button ─────────

        public void NextPresentation() => Step(SessionSlot.Presentation, 1);
        public void PreviousPresentation() => Step(SessionSlot.Presentation, -1);
        public void NextTeleprompter() => Step(SessionSlot.Teleprompter, 1);
        public void PreviousTeleprompter() => Step(SessionSlot.Teleprompter, -1);
        public void NextHeld() => Step(SessionSlot.Held, 1);
        public void PreviousHeld() => Step(SessionSlot.Held, -1);

        void Step(SessionSlot slot, int direction)
        {
            if (controller == null) return;

            ImportStore store = controller.Store;
            ImportedFile current = store.GetActive(slot);
            string next = StepId(store.List(), slot, current != null ? current.id : null, direction);

            if (!store.SetActive(slot, next, out SessionSlot? cleared))
                SetText(statusText, "That choice could not be saved. Try again.");
            else if (cleared.HasValue)
                SetText(statusText, ClearedMessage(cleared.Value));
            Refresh();
        }

        /// <summary>Why the other notes slot just emptied, since both use the same thumbstick.</summary>
        public static string ClearedMessage(SessionSlot cleared)
        {
            string what = cleared == SessionSlot.Held ? "Held notes" : "Teleprompter";
            return what + " cleared: the teleprompter and held notes can't be used together.";
        }

        /// <summary>
        /// The id one step from currentId in the cycle none, then each file that fits the
        /// slot as listed, then none again. Direction 1 steps forward, -1 back. Null means none.
        /// </summary>
        public static string StepId(IReadOnlyList<ImportedFile> files, SessionSlot slot, string currentId, int direction)
        {
            var ids = new List<string> { null };
            if (files != null)
            {
                foreach (ImportedFile f in files)
                    if (ImportStore.Accepts(slot, f)) ids.Add(f.id);
            }

            // an unknown current id behaves like none so the cycle restarts
            int at = string.IsNullOrEmpty(currentId) ? 0 : Math.Max(0, ids.IndexOf(currentId));
            int count = ids.Count;
            int next = ((at + Math.Sign(direction == 0 ? 1 : direction)) % count + count) % count;
            return ids[next];
        }

        /// <summary>Cycles Slow, Medium, and Fast for a simple menu button.</summary>
        public void CycleTeleprompterPace()
        {
            if (controller == null) return;
            TeleprompterPace next = (TeleprompterPace)(((int)controller.Store.GetTeleprompterPace() + 1) % 3);

            // a setup choice should take effect on the next session instead of
            // being hidden by an older runtime speed saved in PlayerPrefs
            PlayerPrefs.DeleteKey("TeleprompterWpm");
            PlayerPrefs.Save();
            if (!controller.Store.SetTeleprompterPace(next))
                SetText(statusText, "The teleprompter pace could not be saved. Try again.");
            Refresh();
        }

        // ── file list ─────────────────────────────────────────────────

        public void SelectNextFile() => MoveSelection(1);
        public void SelectPreviousFile() => MoveSelection(-1);

        void MoveSelection(int direction)
        {
            if (controller == null) return;
            int count = controller.Store.List().Count;
            if (count == 0) return;
            selectedFile = ((selectedFile + direction) % count + count) % count;
            DisarmDelete();
            Refresh();
        }

        /// <summary>
        /// Deletes the highlighted file on the second press. The first press only arms
        /// it, because a stray ray click in vr must never remove a file on its own.
        /// </summary>
        public void DeleteSelectedFile()
        {
            if (controller == null) return;
            IReadOnlyList<ImportedFile> files = controller.Store.List();
            if (files.Count == 0) return;
            selectedFile = Mathf.Clamp(selectedFile, 0, files.Count - 1);

            if (Time.unscaledTime > deleteArmedUntil)
            {
                deleteArmedUntil = Time.unscaledTime + DeleteConfirmSeconds;
                SetDeleteLabel("Confirm delete");
                SetText(statusText, "Press Confirm delete to remove " + files[selectedFile].displayName + " from the headset.");
                return;
            }

            ImportedFile doomed = files[selectedFile];
            DisarmDelete();
            SetText(statusText, controller.Store.Delete(doomed.id)
                ? "Deleted " + doomed.displayName + "."
                : "That file could not be deleted. Try again.");
            Refresh();
        }

        void DisarmDelete()
        {
            deleteArmedUntil = -1f;
            SetDeleteLabel("Delete file");
        }

        void SetDeleteLabel(string label)
        {
            if (deleteButton == null) return;
            TMP_Text text = deleteButton.GetComponentInChildren<TMP_Text>(true);
            if (text != null) text.text = label;
        }

        // ── open and close ────────────────────────────────────────────

        /// <summary>Shows this screen and hides the given panel, which is restored on close.</summary>
        public void OpenFrom(GameObject returnTo)
        {
            if (returnTo != null) menuPanel = returnTo;
            Open();
        }

        public void Open()
        {
            if (menuPanel != null) menuPanel.SetActive(false);
            gameObject.SetActive(true);
        }

        public void Close()
        {
            if (controller != null) controller.EndImport();
            DisarmDelete();
            gameObject.SetActive(false);
            if (menuPanel != null) menuPanel.SetActive(true);
            Closed?.Invoke();
        }

        void OnEnable()
        {
            SetText(statusText, string.Empty);
            DisarmDelete();
            if (controller == null)
            {
                SetText(statusText, "Import is not available right now.");
                return;
            }

            // subscribe first so a startup failure such as no Wi-Fi is not missed
            controller.Imported += OnImported;
            controller.Failed += OnFailed;
            controller.KeysChanged += OnKeysChanged;
            controller.BeginImport();
            Refresh();
        }

        void OnDisable()
        {
            if (controller == null) return;
            controller.Imported -= OnImported;
            controller.Failed -= OnFailed;
            controller.KeysChanged -= OnKeysChanged;
        }

        void Update()
        {
            // the armed delete quietly expires so a later single press is safe again
            if (deleteArmedUntil > 0f && Time.unscaledTime > deleteArmedUntil) DisarmDelete();
        }

        void OnImported(ImportedFile file)
        {
            SetText(statusText, "Imported " + file.displayName + ".");
            selectedFile = 0;
            Refresh();
        }

        void OnFailed(string message)
        {
            SetText(statusText, message);
            Refresh();
        }

        void OnKeysChanged()
        {
            SetText(statusText, "Api keys saved on the headset.");
            Refresh();
        }

        void Refresh()
        {
            bool running = controller != null && controller.IsImporting;

            if (instructionText != null) instructionText.gameObject.SetActive(running);
            SetText(urlText, running ? controller.Url : string.Empty);
            SetText(pinText, running ? "PIN " + controller.Pin : string.Empty);
            SetText(keysText, FormatKeys(LocalSecrets.Default));
            if (controller == null) return;

            ImportStore store = controller.Store;
            IReadOnlyList<ImportedFile> files = store.List();
            selectedFile = files.Count == 0 ? 0 : Mathf.Clamp(selectedFile, 0, files.Count - 1);

            SetText(filesText, FormatList(files, selectedFile, ListWindow));
            SetText(presentationText, FormatSlot(SessionSlot.Presentation, store.GetActive(SessionSlot.Presentation)));
            SetText(teleprompterText, FormatSlot(SessionSlot.Teleprompter, store.GetActive(SessionSlot.Teleprompter)));
            SetText(heldText, FormatSlot(SessionSlot.Held, store.GetActive(SessionSlot.Held)));
            SetText(paceText, "Teleprompter pace: " + store.GetTeleprompterPace());
        }

        // ── formatting, static so it can be tested without a scene ────

        public static string SlotLabel(SessionSlot slot)
        {
            switch (slot)
            {
                case SessionSlot.Presentation: return "Slides";
                case SessionSlot.Teleprompter: return "Teleprompter";
                default: return "Held";
            }
        }

        public static string FormatSlot(SessionSlot slot, ImportedFile active)
        {
            if (active == null) return SlotLabel(slot) + ": none";
            string detail = slot == SessionSlot.Held ? " (" + KindLabel(active.kind) + ")" : string.Empty;
            return SlotLabel(slot) + ": " + active.displayName + detail;
        }

        public static string FormatKeys(LocalSecrets secrets)
        {
            if (secrets == null) return string.Empty;
            bool speech = secrets.Has(LocalSecrets.AssemblyAi);
            bool coach = secrets.Has(LocalSecrets.OpenAi);
            if (speech && coach) return "Api keys: ready";
            return "Api keys missing: " + (speech ? "" : "AssemblyAI ") + (coach ? "" : "OpenAI ")
                + "(add them on the upload page)";
        }

        /// <summary>Short user facing name for a kind, used in lists and labels.</summary>
        public static string KindLabel(ImportKind kind)
        {
            switch (kind)
            {
                case ImportKind.Presentation: return "slides";
                case ImportKind.IndexCards: return "cards";
                default: return "script";
            }
        }

        /// <summary>
        /// Lists a window of imports around the highlighted one, newest first, marking
        /// the highlighted line and noting how many sit above and below the window.
        /// </summary>
        public static string FormatList(IReadOnlyList<ImportedFile> files, int selected, int window)
        {
            if (files == null || files.Count == 0) return "No files imported yet.";

            window = Math.Max(1, window);
            selected = Mathf.Clamp(selected, 0, files.Count - 1);
            int first = Mathf.Clamp(selected - window / 2, 0, Math.Max(0, files.Count - window));
            int last = Math.Min(files.Count, first + window);

            var sb = new StringBuilder();
            if (first > 0) sb.Append(first).Append(" more above\n");
            for (int i = first; i < last; i++)
            {
                if (i > first) sb.Append('\n');
                ImportedFile f = files[i];
                sb.Append(i == selected ? "> " : "   ")
                  .Append(f.displayName).Append(" (")
                  .Append(KindLabel(f.kind)).Append(", ")
                  .Append(f.IsPdf ? "pdf" : "txt").Append(", ")
                  .Append(FormatSize(f.sizeBytes)).Append(')');
            }
            if (last < files.Count) sb.Append('\n').Append(files.Count - last).Append(" more below");
            return sb.ToString();
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return ((bytes + 1023) / 1024) + " KB";
            return (bytes / (1024f * 1024f)).ToString("0.0") + " MB";
        }

        static void SetText(TMP_Text target, string value)
        {
            if (target != null) target.text = value;
        }
    }
}
