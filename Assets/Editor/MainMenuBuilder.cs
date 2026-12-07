#if UNITY_EDITOR
using System.Linq;
using StageReadyVR.Import;
using StageReadyVR.Session;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Builds the whole main menu in the shared dark style: home, venue, session
/// settings, review, and the files screen, all wired to SceneLoader. The old menu
/// panels are replaced; the canvas, xr rig and everything else stay as they are.
///
/// Menu: StageReadyVR > Build Main Menu.
/// Batch: Unity -batchmode -nographics -quit -projectPath . -executeMethod MainMenuBuilder.Build
/// </summary>
public static class MainMenuBuilder
{
    public const string HomeName = "HomePanel";
    public const string VenueName = "VenuePanel";
    public const string SettingsName = "SettingsPanel";
    public const string ReviewName = "ReviewPanel";

    // panels from earlier menu versions, removed so only one flow exists
    static readonly string[] LegacyPanels = { "EnvironmentPanel", "SessionSettingsPanel", "AudiencePanel" };

    [MenuItem("StageReadyVR/Build Main Menu")]
    public static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Build();
    }

    public static void Build()
    {
        var scene = EditorSceneManager.OpenScene(ImportScreenBuilder.ScenePath, OpenSceneMode.Single);
        Canvas canvas = ImportScreenBuilder.FindCanvas();
        var root = (RectTransform)canvas.transform;

        foreach (string name in LegacyPanels.Concat(new[] { HomeName, VenueName, SettingsName, ReviewName }))
        {
            Transform old = root.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }

        var loader = canvas.GetComponent<SceneLoader>() ?? canvas.gameObject.AddComponent<SceneLoader>();
        if (canvas.GetComponent<StartupPermissions>() == null) canvas.gameObject.AddComponent<StartupPermissions>();

        GameObject home = BuildHome(root, loader, out TMP_Text keys);
        GameObject venues = BuildVenues(root, loader);
        GameObject settings = BuildSettings(root, loader, out TMP_Text title, out TMP_Text duration, out Slider durationSlider,
            out TMP_Text size, out Slider sizeSlider, out Button[] types);
        GameObject review = BuildReview(root, loader, out TMP_Text summary, out TMP_Text warning);
        ImportScreen import = ImportScreenBuilder.Build(canvas, home);

        loader.homePanel = home;
        loader.venuePanel = venues;
        loader.settingsPanel = settings;
        loader.reviewPanel = review;
        loader.importScreen = import;
        loader.homeKeysText = keys;
        loader.settingsTitle = title;
        loader.durationText = duration;
        loader.durationSlider = durationSlider;
        loader.audienceSizeText = size;
        loader.audienceSizeSlider = sizeSlider;
        loader.audienceTypeButtons = types;
        loader.reviewText = summary;
        loader.reviewWarningText = warning;
        EditorUtility.SetDirty(loader);

        home.SetActive(true);
        venues.SetActive(false);
        settings.SetActive(false);
        review.SetActive(false);

        SessionSceneBuilder.ApplyFoveation();
        LevelRigWithMenu(root);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[MainMenuBuilder] Main menu rebuilt.");
    }

    /// <summary>
    /// The menu floats in open space, so the rig height only sets where the panel sits
    /// in view. Floor tracking puts the eyes at the user's real height above the rig,
    /// so the rig goes that far below the panel centre and the menu reads straight ahead.
    /// </summary>
    public static void LevelRigWithMenu(RectTransform menu)
    {
        MonoBehaviour origin = Object.FindObjectsOfType<MonoBehaviour>(true)
            .FirstOrDefault(m => m != null && m.GetType().Name == "XROrigin");
        if (origin == null) throw new System.InvalidOperationException("The main menu has no XR Origin.");

        Vector3[] corners = new Vector3[4];
        menu.GetWorldCorners(corners);
        float centre = (corners[0].y + corners[1].y) * 0.5f;

        Transform rig = origin.transform;
        rig.position = new Vector3(rig.position.x, centre + MenuEyeAbovePanel - SessionSceneBuilder.TypicalEyeHeight, rig.position.z);
        EditorUtility.SetDirty(rig);
    }

    // eyes a little above the panel centre, so the buttons sit just below the line of sight
    const float MenuEyeAbovePanel = 0.05f;

    static RectTransform Panel(RectTransform canvas, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.layer = canvas.gameObject.layer;
        go.transform.SetParent(canvas, false);
        var rt = (RectTransform)go.transform;
        UiStyle.Stretch(rt);
        UiStyle.ApplyPanelLook(go.GetComponent<Image>(), 96f, 32f);
        return rt;
    }

    static GameObject BuildHome(RectTransform canvas, SceneLoader loader, out TMP_Text keys)
    {
        RectTransform p = Panel(canvas, HomeName);
        UiStyle.Label(p, "Title", "StageReadyVR", 46, UiStyle.TextHi, FontStyles.Bold, 0, 170, 640, 64);
        UiStyle.Label(p, "Subtitle", "Practice public speaking in front of a virtual audience", 21, UiStyle.TextLo, FontStyles.Normal, 0, 118, 640, 32);
        Wire(UiStyle.AddButton(p, "StartButton", "Start Session", 0, 35, 380, 72, 30), loader.ShowVenues);
        Wire(UiStyle.AddButton(p, "FilesButton", "Files and Speaker Aids", 0, -50, 380, 64, 24), loader.OpenFilesFromHome);
        keys = UiStyle.Label(p, "Keys", string.Empty, 18, UiStyle.TextLo, FontStyles.Normal, 0, -135, 640, 28);
        UiStyle.Label(p, "Hint", "Point at a button and pull the trigger", 16, UiStyle.TextLo, FontStyles.Italic, 0, -205, 640, 26);
        return p.gameObject;
    }

    static GameObject BuildVenues(RectTransform canvas, SceneLoader loader)
    {
        RectTransform p = Panel(canvas, VenueName);
        UiStyle.Label(p, "Title", "Choose a venue", 38, UiStyle.TextHi, FontStyles.Bold, 0, 215, 640, 52);
        VenueButton(p, "ConferenceRoomButton", VenueCatalog.ConferenceRoom, 115, loader.SelectConferenceRoom);
        VenueButton(p, "UniversityClassroomButton", VenueCatalog.UniversityClassroom, 20, loader.SelectUniversityClassroom);
        VenueButton(p, "AuditoriumButton", VenueCatalog.Auditorium, -75, loader.SelectAuditorium);
        Wire(UiStyle.AddButton(p, "BackButton", "Back", 0, -200, 200, 56, 22), loader.ShowHome);
        return p.gameObject;
    }

    static void VenueButton(RectTransform p, string name, Venue venue, float y, UnityAction action)
    {
        Button b = UiStyle.AddButton(p, name, venue.DisplayName + "\n<size=65%><color=#A1B5CE>Up to " + venue.MaxAudience + " people</color></size>", 0, y, 520, 82, 28);
        b.GetComponentInChildren<TMP_Text>().enableAutoSizing = false;
        Wire(b, action);
    }

    static GameObject BuildSettings(RectTransform canvas, SceneLoader loader, out TMP_Text title, out TMP_Text duration,
        out Slider durationSlider, out TMP_Text size, out Slider sizeSlider, out Button[] types)
    {
        RectTransform p = Panel(canvas, SettingsName);
        title = UiStyle.Label(p, "Title", "Setup", 34, UiStyle.TextHi, FontStyles.Bold, 0, 235, 640, 48);

        duration = UiStyle.Label(p, "Duration", "Length: 5 min", 24, UiStyle.TextHi, FontStyles.Normal, -150, 180, 360, 40, TextAlignmentOptions.Left);
        Wire(UiStyle.AddButton(p, "TwoMinutesButton", "2", 110, 180, 70, 46, 22), loader.SetTwoMinutes);
        Wire(UiStyle.AddButton(p, "FiveMinutesButton", "5", 195, 180, 70, 46, 22), loader.SetFiveMinutes);
        Wire(UiStyle.AddButton(p, "TenMinutesButton", "10", 280, 180, 70, 46, 22), loader.SetTenMinutes);
        durationSlider = UiStyle.AddSlider(p, "DurationSlider", 0, 128, 620, SessionSettings.MinDurationMinutes, SessionSettings.MaxDurationMinutes, SessionSettings.DefaultDurationMinutes);

        size = UiStyle.Label(p, "AudienceSize", "Audience: 10 people", 24, UiStyle.TextHi, FontStyles.Normal, 0, 70, 620, 40, TextAlignmentOptions.Left);
        sizeSlider = UiStyle.AddSlider(p, "AudienceSizeSlider", 0, 22, 620, VenueCatalog.MinAudience, VenueCatalog.MaxAudience, 10);

        UiStyle.Label(p, "AudienceTypeLabel", "Audience behaviour", 24, UiStyle.TextHi, FontStyles.Normal, 0, -38, 620, 40, TextAlignmentOptions.Left);
        types = new[]
        {
            UiStyle.AddButton(p, "SupportiveButton", "Supportive", -210, -92, 190, 54, 22),
            UiStyle.AddButton(p, "MixedButton", "Mixed", 0, -92, 190, 54, 22),
            UiStyle.AddButton(p, "DistractingButton", "Distracting", 210, -92, 190, 54, 22)
        };
        Wire(types[0], loader.SelectSupportive);
        Wire(types[1], loader.SelectMixed);
        Wire(types[2], loader.SelectDistracting);

        Wire(UiStyle.AddButton(p, "BackButton", "Back", -150, -200, 200, 56, 22), loader.ShowVenues);
        Wire(UiStyle.AddButton(p, "NextButton", "Next", 150, -200, 200, 56, 22), loader.ShowReview);
        return p.gameObject;
    }

    static GameObject BuildReview(RectTransform canvas, SceneLoader loader, out TMP_Text summary, out TMP_Text warning)
    {
        RectTransform p = Panel(canvas, ReviewName);
        UiStyle.Label(p, "Title", "Ready to begin", 36, UiStyle.TextHi, FontStyles.Bold, 0, 235, 640, 50);

        RectTransform card = UiStyle.AddImage(p, "SummaryCard", UiStyle.Card, out Image cardImg);
        UiStyle.Rounded(cardImg);
        UiStyle.Place(card, 0, 50, 640, 250);
        summary = UiStyle.Label(card, "Summary", string.Empty, 22, UiStyle.TextHi, FontStyles.Normal, 0, 0, 600, 230, TextAlignmentOptions.TopLeft);
        summary.overflowMode = TextOverflowModes.Ellipsis;

        warning = UiStyle.Label(p, "Warning", string.Empty, 17, UiStyle.Amber, FontStyles.Normal, 0, -115, 640, 48);

        Wire(UiStyle.AddButton(p, "BackButton", "Back", -225, -200, 190, 56, 22), loader.ShowSettings);
        Wire(UiStyle.AddButton(p, "ChangeFilesButton", "Change files", 0, -200, 190, 56, 22), loader.OpenFilesFromReview);
        Wire(UiStyle.AddButton(p, "BeginButton", "Begin", 225, -200, 190, 56, 26), loader.BeginSession);
        return p.gameObject;
    }

    static void Wire(Button button, UnityAction action)
    {
        UnityEventTools.AddPersistentListener(button.onClick, action);
    }
}
#endif
