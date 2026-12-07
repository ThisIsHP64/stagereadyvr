using System.Text;
using StageReadyVR.Config;
using StageReadyVR.Import;
using StageReadyVR.Session;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The main menu flow: home, then venue, then session settings (length, audience
/// size and temperament), then a review screen that begins the session. Files and
/// speaker aids open from home or from the review. Every choice is stored in
/// SessionSettings, which the venue scenes read when they load.
/// Built and wired by MainMenuBuilder.
/// </summary>
public class SceneLoader : MonoBehaviour
{
    [Header("Panels")]
    public GameObject homePanel;
    public GameObject venuePanel;
    public GameObject settingsPanel;
    public GameObject reviewPanel;
    public ImportScreen importScreen;

    [Header("Home")]
    public TMP_Text homeKeysText;

    [Header("Settings")]
    public TMP_Text settingsTitle;
    public TMP_Text durationText;
    public Slider durationSlider;
    public TMP_Text audienceSizeText;
    public Slider audienceSizeSlider;
    public Button[] audienceTypeButtons = new Button[3];   // supportive, mixed, distracting

    [Header("Review")]
    public TMP_Text reviewText;
    public TMP_Text reviewWarningText;

    static readonly Color SelectedColor = new Color(0.149f, 0.573f, 0.267f, 1f);   // accent green
    static readonly Color UnselectedColor = new Color(0.149f, 0.220f, 0.302f, 1f); // card slate

    SessionSettings settings;
    bool syncing;

    void Awake()
    {
        settings = SessionSettings.Current;
    }

    void Start()
    {
        if (durationSlider != null)
        {
            durationSlider.minValue = SessionSettings.MinDurationMinutes;
            durationSlider.maxValue = SessionSettings.MaxDurationMinutes;
            durationSlider.wholeNumbers = true;
            durationSlider.onValueChanged.AddListener(OnDurationSlider);
        }
        if (audienceSizeSlider != null)
        {
            audienceSizeSlider.wholeNumbers = true;
            audienceSizeSlider.onValueChanged.AddListener(OnAudienceSizeSlider);
        }
        if (importScreen != null) importScreen.Closed += RefreshAll;
        ShowHome();
    }

    void OnDestroy()
    {
        if (importScreen != null) importScreen.Closed -= RefreshAll;
    }

    // ── navigation ────────────────────────────────────────────────────

    public void ShowHome() => Show(homePanel);
    public void ShowVenues() => Show(venuePanel);
    public void ShowSettings() => Show(settingsPanel);
    public void ShowReview() => Show(reviewPanel);

    public void OpenFilesFromHome() => OpenFiles(homePanel);
    public void OpenFilesFromReview() => OpenFiles(reviewPanel);

    void OpenFiles(GameObject returnTo)
    {
        if (importScreen == null) return;
        HideAll();
        importScreen.OpenFrom(returnTo);
    }

    void Show(GameObject panel)
    {
        HideAll();
        if (panel != null) panel.SetActive(true);
        RefreshAll();
    }

    void HideAll()
    {
        foreach (GameObject p in new[] { homePanel, venuePanel, settingsPanel, reviewPanel })
            if (p != null) p.SetActive(false);
    }

    // ── venue ─────────────────────────────────────────────────────────

    public void SelectConferenceRoom() => SelectVenue(VenueCatalog.ConferenceRoom);
    public void SelectUniversityClassroom() => SelectVenue(VenueCatalog.UniversityClassroom);
    public void SelectAuditorium() => SelectVenue(VenueCatalog.Auditorium);

    public void SelectVenue(Venue venue)
    {
        if (venue == null) return;
        int previousSize = settings.AudienceSize;
        settings.Venue = venue;
        // carry the size over where it fits, so switching rooms does not reset a choice
        settings.AudienceSize = previousSize;
        ShowSettings();
    }

    // ── settings ──────────────────────────────────────────────────────

    public void SetTwoMinutes() => SetDuration(2);
    public void SetFiveMinutes() => SetDuration(5);
    public void SetTenMinutes() => SetDuration(10);

    public void SetDuration(int minutes)
    {
        settings.DurationMinutes = minutes;
        RefreshSettings();
    }

    void OnDurationSlider(float value)
    {
        if (syncing) return;
        settings.DurationMinutes = Mathf.RoundToInt(value);
        RefreshSettings();
    }

    void OnAudienceSizeSlider(float value)
    {
        if (syncing) return;
        settings.AudienceSize = Mathf.RoundToInt(value);
        RefreshSettings();
    }

    public void SelectSupportive() => SelectAudience(AudienceChoice.Supportive);
    public void SelectMixed() => SelectAudience(AudienceChoice.Mixed);
    public void SelectDistracting() => SelectAudience(AudienceChoice.Distracting);

    public void SelectAudience(AudienceChoice choice)
    {
        settings.AudienceMode = choice;
        RefreshSettings();
    }

    // ── begin ─────────────────────────────────────────────────────────

    public void BeginSession()
    {
        settings.Save();
        SceneManager.LoadScene(settings.Venue.SceneName);
    }

    // ── display ───────────────────────────────────────────────────────

    void RefreshAll()
    {
        if (homeKeysText != null) homeKeysText.text = ImportScreen.FormatKeys(LocalSecrets.Default);
        RefreshSettings();
        RefreshReview();
    }

    void RefreshSettings()
    {
        Venue venue = settings.Venue;
        syncing = true;
        try
        {
            if (settingsTitle != null) settingsTitle.text = venue.DisplayName + " setup";
            if (durationText != null) durationText.text = "Length: " + settings.DurationMinutes + " min";
            if (durationSlider != null) durationSlider.SetValueWithoutNotify(settings.DurationMinutes);

            if (audienceSizeSlider != null)
            {
                audienceSizeSlider.minValue = VenueCatalog.MinAudience;
                audienceSizeSlider.maxValue = venue.MaxAudience;
                audienceSizeSlider.SetValueWithoutNotify(settings.AudienceSize);
            }
            if (audienceSizeText != null)
                audienceSizeText.text = "Audience: " + settings.AudienceSize + " people  (" + VenueCatalog.MinAudience + " to " + venue.MaxAudience + ")";

            AudienceChoice mode = settings.AudienceMode;
            for (int i = 0; i < audienceTypeButtons.Length; i++)
                Highlight(audienceTypeButtons[i], (int)mode == i);
        }
        finally
        {
            syncing = false;
        }
    }

    void RefreshReview()
    {
        if (reviewText != null) reviewText.text = DescribeSession(settings, importScreen != null && importScreen.Controller != null ? importScreen.Controller.Store : null);
        if (reviewWarningText != null)
        {
            LocalSecrets secrets = LocalSecrets.Default;
            reviewWarningText.text = secrets.HasAll
                ? string.Empty
                : "Api keys are missing, so the transcript, pace, fillers and AI coaching will be unavailable. Add them under Files.";
        }
    }

    /// <summary>The review summary shown before a session, one fact per line.</summary>
    public static string DescribeSession(SessionSettings s, ImportStore store)
    {
        var sb = new StringBuilder();
        sb.Append("Venue: ").Append(s.Venue.DisplayName).Append('\n');
        sb.Append("Audience: ").Append(s.AudienceSize).Append(' ').Append(s.AudienceMode.ToString().ToLowerInvariant()).Append(" listeners\n");
        sb.Append("Length: ").Append(s.DurationMinutes).Append(" min\n");
        if (store != null)
        {
            sb.Append(ImportScreen.FormatSlot(SessionSlot.Presentation, store.GetActive(SessionSlot.Presentation))).Append('\n');
            sb.Append(ImportScreen.FormatSlot(SessionSlot.Teleprompter, store.GetActive(SessionSlot.Teleprompter))).Append('\n');
            sb.Append(ImportScreen.FormatSlot(SessionSlot.Held, store.GetActive(SessionSlot.Held)));
        }
        return sb.ToString();
    }

    static void Highlight(Button button, bool selected)
    {
        if (button == null) return;
        ColorBlock colors = button.colors;
        colors.normalColor = selected ? SelectedColor : UnselectedColor;
        colors.selectedColor = colors.normalColor;
        button.colors = colors;
    }
}
