#if UNITY_EDITOR
using System.Linq;
using StageReadyVR.Import;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Builds the Import Files screen under the main menu canvas: upload address and
/// PIN, the three session aid slots, teleprompter pace, the file list with delete,
/// and the api key status. It replaces only its own panel, so running it again is
/// safe. MainMenuBuilder calls it as part of the full menu build.
///
/// Menu: StageReadyVR > Build Import Screen.
/// Batch: Unity -batchmode -nographics -quit -projectPath . -executeMethod ImportScreenBuilder.BuildMainMenu
/// </summary>
public static class ImportScreenBuilder
{
    public const string ScenePath = "Assets/MainMenu.unity";
    public const string PanelName = "ImportPanel";

    [MenuItem("StageReadyVR/Build Import Screen")]
    public static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        BuildMainMenu();
    }

    public static void BuildMainMenu()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Canvas canvas = FindCanvas();
        Build(canvas, null);
        EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
        EditorSceneManager.SaveScene(canvas.gameObject.scene);
        Debug.Log("[ImportScreenBuilder] Rebuilt ImportPanel in MainMenu.");
    }

    public static Canvas FindCanvas()
    {
        Canvas canvas = Object.FindObjectsOfType<Canvas>(true).FirstOrDefault(c => c.name == "Canvas");
        if (canvas == null) throw new System.InvalidOperationException("MainMenu has no object named Canvas.");
        return canvas;
    }

    /// <summary>Creates the panel under the canvas and returns its screen; returnPanel is shown again on Back.</summary>
    public static ImportScreen Build(Canvas canvas, GameObject returnPanel)
    {
        Transform old = canvas.transform.Find(PanelName);
        if (old != null) Object.DestroyImmediate(old.gameObject);

        var panel = new GameObject(PanelName, typeof(RectTransform), typeof(Image));
        panel.layer = canvas.gameObject.layer;
        panel.transform.SetParent(canvas.transform, false);
        var rect = (RectTransform)panel.transform;
        UiStyle.Stretch(rect);
        UiStyle.ApplyPanelLook(panel.GetComponent<Image>(), 96f, 32f);

        UiStyle.Label(rect, "Title", "Files and Speaker Aids", 34, UiStyle.TextHi, FontStyles.Bold, 0, 255, 640, 46);
        TMP_Text instruction = UiStyle.Label(rect, "Instruction",
            "On a laptop or phone on the same Wi-Fi, open this address and enter the PIN:", 18, UiStyle.TextLo, FontStyles.Normal, 0, 215, 680, 28);
        TMP_Text url = UiStyle.Label(rect, "Url", string.Empty, 26, UiStyle.TextHi, FontStyles.Bold, -110, 180, 440, 36);
        TMP_Text pin = UiStyle.Label(rect, "Pin", string.Empty, 26, UiStyle.Amber, FontStyles.Bold, 220, 180, 220, 36);
        TMP_Text status = UiStyle.Label(rect, "Status", string.Empty, 18, UiStyle.TextLo, FontStyles.Italic, 0, 145, 680, 28);

        TMP_Text presentation = SlotRow(rect, "Presentation", 95, out Button prevDeck, out Button nextDeck);
        TMP_Text teleprompter = SlotRow(rect, "Teleprompter", 40, out Button prevPrompt, out Button nextPrompt);
        TMP_Text held = SlotRow(rect, "Held", -15, out Button prevHeld, out Button nextHeld);

        TMP_Text pace = UiStyle.Label(rect, "Pace", "Teleprompter pace: Medium", 22, UiStyle.TextHi, FontStyles.Normal,
            -95, -70, 470, 40, TextAlignmentOptions.Left);
        Button paceButton = UiStyle.AddButton(rect, "TeleprompterPaceButton", "Change pace", 245, -70, 170, 48, 20);

        RectTransform listCard = UiStyle.AddImage(rect, "FilesCard", UiStyle.Card, out Image listImg);
        UiStyle.Rounded(listImg);
        UiStyle.Place(listCard, -95, -150, 490, 100);
        TMP_Text files = UiStyle.Label(listCard, "Files", string.Empty, 17, UiStyle.TextLo, FontStyles.Normal, 0, 0, 470, 92, TextAlignmentOptions.Left);
        files.enableWordWrapping = false;
        files.overflowMode = TextOverflowModes.Ellipsis;
        Button prevFile = UiStyle.AddButton(rect, "PreviousFileButton", "Up", 200, -125, 80, 44, 18);
        Button nextFile = UiStyle.AddButton(rect, "NextFileButton", "Down", 290, -125, 80, 44, 18);
        Button delete = UiStyle.AddButton(rect, "DeleteFileButton", "Delete file", 245, -178, 170, 44, 18);

        TMP_Text keys = UiStyle.Label(rect, "Keys", string.Empty, 17, UiStyle.TextLo, FontStyles.Normal, -95, -225, 490, 28, TextAlignmentOptions.Left);
        Button back = UiStyle.AddButton(rect, "BackButton", "Done", 245, -235, 170, 52, 22);

        var controller = panel.AddComponent<ImportController>();
        var screen = panel.AddComponent<ImportScreen>();

        var so = new SerializedObject(screen);
        so.FindProperty("controller").objectReferenceValue = controller;
        so.FindProperty("menuPanel").objectReferenceValue = returnPanel;
        so.FindProperty("instructionText").objectReferenceValue = instruction;
        so.FindProperty("urlText").objectReferenceValue = url;
        so.FindProperty("pinText").objectReferenceValue = pin;
        so.FindProperty("statusText").objectReferenceValue = status;
        so.FindProperty("filesText").objectReferenceValue = files;
        so.FindProperty("presentationText").objectReferenceValue = presentation;
        so.FindProperty("teleprompterText").objectReferenceValue = teleprompter;
        so.FindProperty("heldText").objectReferenceValue = held;
        so.FindProperty("paceText").objectReferenceValue = pace;
        so.FindProperty("keysText").objectReferenceValue = keys;
        so.FindProperty("deleteButton").objectReferenceValue = delete;
        so.ApplyModifiedPropertiesWithoutUndo();

        Wire(prevDeck, screen.PreviousPresentation);
        Wire(nextDeck, screen.NextPresentation);
        Wire(prevPrompt, screen.PreviousTeleprompter);
        Wire(nextPrompt, screen.NextTeleprompter);
        Wire(prevHeld, screen.PreviousHeld);
        Wire(nextHeld, screen.NextHeld);
        Wire(paceButton, screen.CycleTeleprompterPace);
        Wire(prevFile, screen.SelectPreviousFile);
        Wire(nextFile, screen.SelectNextFile);
        Wire(delete, screen.DeleteSelectedFile);
        Wire(back, screen.Close);

        panel.SetActive(false);
        return screen;
    }

    static TMP_Text SlotRow(RectTransform parent, string slot, float y, out Button previous, out Button next)
    {
        TMP_Text label = UiStyle.Label(parent, slot + "Slot", slot + ": none", 22, UiStyle.TextHi, FontStyles.Normal,
            -95, y, 470, 44, TextAlignmentOptions.Left);
        label.enableAutoSizing = true;
        label.fontSizeMin = 14;
        label.fontSizeMax = 22;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        previous = UiStyle.AddButton(parent, slot + "PreviousButton", "<", 200, y, 80, 46, 26);
        next = UiStyle.AddButton(parent, slot + "NextButton", ">", 290, y, 80, 46, 26);
        return label;
    }

    static void Wire(Button button, UnityAction action)
    {
        UnityEventTools.AddPersistentListener(button.onClick, action);
    }
}
#endif
