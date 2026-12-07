using System.Collections;
using TMPro;
using UnityEngine;
using StageReadyVR.Controllers;
using StageReadyVR.Feedback;
using StageReadyVR.Notes;
using StageReadyVR.Presentation;
using StageReadyVR.Session;

/// <summary>
/// Manages the full session lifecycle:
/// scene load → "Get Ready" countdown → active session (with left peripheral
/// HUD showing time remaining) → session end → feedback dashboard.
/// Coordinates HeadMovementLogger, SpeechAnalyzer, and FeedbackController.
/// Implements IDistractorMetricsSource so the feedback module can pull
/// distractor handling stats.
/// </summary>
public class SessionManager : MonoBehaviour, IDistractorMetricsSource
{
    [Header("Tracking & Analysis")]
    public HeadMovementLogger headLogger;
    public SpeechAnalyzer speechAnalyzer;

    [Header("Feedback")]
    public FeedbackController feedbackController;

    [Header("UI - Countdown")]
    public GameObject countdownPanel;
    public TextMeshProUGUI countdownText;

    [Header("UI - Session HUD")]
    [Tooltip("World Space canvas above the teleprompter, or to the player's left without one")]
    public GameObject sessionHUD;
    public TextMeshProUGUI timerText;
    [Tooltip("CenterEyeAnchor; HUD is positioned relative to this")]
    public Transform centerEyeAnchor;
    [Tooltip("How far left of the player's view the HUD sits")]
    public float hudLeftOffset = 0.5f;
    [Tooltip("How far in front the HUD sits")]
    public float hudForwardOffset = 1.2f;
    [Tooltip("Vertical offset so the HUD sits slightly below eye level")]
    public float hudVerticalOffset = -0.25f;
    [Tooltip("Metres between the top of the teleprompter and the timer above it")]
    public float hudGapAboveTeleprompter = 0.03f;

    [Header("Session")]
    public int sessionDuration;                 // seconds, read from PlayerPrefs
    public float countdownStartDelay = 1.5f;    // breath before "Get Ready"

    [Header("Environment")]
    [Tooltip("Display name used on the report; e.g. Conference Room")]

    [Header("Audience")]
    public AudienceManager audienceManager;

    [Header("Presentation")]
    [Tooltip("Optional projector screen; placed behind the player when the session starts")]
    public ProjectionScreen projectionScreen;
    [Tooltip("Optional index cards or script held at chest height during the session")]
    public HeldNotes heldNotes;
    [Tooltip("Optional scrolling script placed at eye level toward the audience")]
    public Teleprompter teleprompter;

    public string environmentName = "Conference Room";

    private float timeRemaining;
    
    private bool sessionActive = false;
    private bool sessionEnded = false;
    private float resultsInputFrom = float.MaxValue;
    private PauseManager pauseManager;

    // the press that ends a session must not also click a results button
    private const float ResultsInputDelay = 1.5f;
    private LiveSpeechHud liveSpeechHud;

    /// <summary>True between the end of the countdown and the end of the session.</summary>
    public bool IsSessionActive => sessionActive && !sessionEnded;

    // distractor tracking (wire your distractor system to these)
    private int distractorsFired = 0;
    private int distractorsRecoveredQuickly = 0;

    // ── IDistractorMetricsSource ──────────────────────────────────────
    public int DistractorsFired => distractorsFired;
    public int DistractorsRecoveredQuickly => distractorsRecoveredQuickly;

    /// <summary>Call from your distractor system when a distractor triggers.</summary>
    public void RegisterDistractor(bool recoveredQuickly)
    {
        distractorsFired++;
        if (recoveredQuickly) distractorsRecoveredQuickly++;
        feedbackController?.AddEvent(EventKind.Distractor, "Distractor fired");
    }

    // ── Lifecycle ─────────────────────────────────────────────────────

    void Start()
    {
        SessionSettings settings = SessionSettings.Current;
        sessionDuration = settings.DurationMinutes * 60;
        timeRemaining = sessionDuration;

        // the report names the venue the menu chose, falling back to the scene's own label
        Venue venue = VenueCatalog.ForScene(gameObject.scene.name);
        if (venue != null) environmentName = venue.DisplayName;

        if (feedbackController == null) feedbackController = FindObjectOfType<FeedbackController>();
        if (feedbackController != null && feedbackController.Dashboard != null)
        {
            feedbackController.Dashboard.OnRetry = RestartSession;
            feedbackController.Dashboard.OnNext = ReturnToMainMenu;
        }

        if (countdownPanel != null) countdownPanel.SetActive(false);
        if (sessionHUD != null) sessionHUD.SetActive(false);

        // no marker, the countdown begins once the scene is up
        StartCoroutine(Countdown());
    }

    IEnumerator Countdown()
    {
        if (countdownPanel != null) countdownPanel.SetActive(true);

        if (countdownText != null) countdownText.text = "Get Ready!";
        yield return new WaitForSeconds(countdownStartDelay);

        if (countdownText != null) countdownText.text = "Your speech starts in...";
        yield return new WaitForSeconds(1f);

        if (countdownText != null) countdownText.text = "3";
        yield return new WaitForSeconds(1f);
        if (countdownText != null) countdownText.text = "2";
        yield return new WaitForSeconds(1f);
        if (countdownText != null) countdownText.text = "1";
        yield return new WaitForSeconds(1f);
        if (countdownText != null) countdownText.text = "Preparing microphone… Please wait.";
        if (speechAnalyzer == null) speechAnalyzer = FindObjectOfType<SpeechAnalyzer>();
        if (speechAnalyzer == null) speechAnalyzer = gameObject.AddComponent<SpeechAnalyzer>();
        speechAnalyzer.StartAnalysis();
        float speechDeadline = Time.realtimeSinceStartup + 45f;
        while (!speechAnalyzer.LiveSpeechStartupFinished && Time.realtimeSinceStartup < speechDeadline)
            yield return null;
        if (!speechAnalyzer.LiveSpeechReady)
        {
            speechAnalyzer.StopAnalysis();
            Debug.LogWarning("[LiveSpeech] Microphone unavailable; presentation may continue but AI coaching requires complete live data.");
        }
        if (countdownText != null) countdownText.text = "GO!";

        StartSession();
        yield return new WaitForSeconds(0.5f);
        if (countdownPanel != null) countdownPanel.SetActive(false);
    }

    void StartSession()
    {
        Debug.Log("[SessionManager] StartSession reached");
        sessionActive = true;
        sessionEnded = false;

        // placed now rather than at scene load because the head pose is only reliable once tracking settles
        if (projectionScreen != null && centerEyeAnchor != null)
            projectionScreen.Place(centerEyeAnchor);
        if (heldNotes != null && centerEyeAnchor != null)
            heldNotes.Begin(centerEyeAnchor);
        if (teleprompter != null && centerEyeAnchor != null)
            teleprompter.Begin(centerEyeAnchor);

        // after the teleprompter, so the timer can sit on top of it
        if (sessionHUD != null)
        {
            sessionHUD.SetActive(true);
            PositionHUD();
        }

        if (feedbackController == null) feedbackController = FindObjectOfType<FeedbackController>();
        if (headLogger == null) headLogger = FindObjectOfType<HeadMovementLogger>();
        Debug.Log("[SessionManager] about to BeginSession, feedbackController null? " + (feedbackController == null));
        feedbackController?.BeginSession(environmentName, audienceManager != null ? audienceManager.audienceMode.ToString() : "",
    "");

        Debug.Log("[SessionManager] about to StartLogging, headLogger null? " + (headLogger == null));
        if (headLogger != null) headLogger.StartLogging();

        if (speechAnalyzer == null) speechAnalyzer = FindObjectOfType<SpeechAnalyzer>();
        if (speechAnalyzer == null) speechAnalyzer = gameObject.AddComponent<SpeechAnalyzer>();
        if (feedbackController != null) feedbackController.BindLiveSources(speechAnalyzer, headLogger, this);
        speechAnalyzer.MarkPresentationStarted();
        liveSpeechHud = gameObject.AddComponent<LiveSpeechHud>();
        liveSpeechHud.Begin(speechAnalyzer, centerEyeAnchor, timerText != null ? timerText.font : null);
    }

    void Update()
    {
        if (sessionEnded)
        {
            // results shortcuts for when the controller ray is not on the dashboard
            if (Time.time < resultsInputFrom) return;
            if (pauseManager == null) pauseManager = FindObjectOfType<PauseManager>();
            if (pauseManager != null && pauseManager.IsPaused) return;
            if (XRControllerInput.GetDown(ControllerButton.RightPrimary)) RestartSession();
            else if (XRControllerInput.GetDown(ControllerButton.RightSecondary)) ReturnToMainMenu();
            return;
        }
        if (!sessionActive) return;

        timeRemaining -= Time.deltaTime;
        UpdateTimerUI();

        // Manual end with A button.
        if (XRControllerInput.GetDown(ControllerButton.AnyPrimary))
            EndSession();

        if (timeRemaining <= 0f)
        {
            timeRemaining = 0f;
            EndSession();
        }
    }

    // ── HUD ───────────────────────────────────────────────────────────

    /// <summary>
    /// Places the HUD once at session start, at a fixed spot in world space so it
    /// does not follow head jitter: above the teleprompter when one is shown,
    /// otherwise to the player's left.
    /// </summary>
    void PositionHUD()
    {
        if (sessionHUD == null || centerEyeAnchor == null) return;

        // with a teleprompter the timer sits just above it, where the eyes already are
        if (teleprompter != null && teleprompter.TryGetTopEdge(out Vector3 edge, out Quaternion facing))
        {
            Vector3 above = StageReadyVR.Notes.HeldPose.StackAbove(edge, facing, hudGapAboveTeleprompter, HudHeight());
            sessionHUD.transform.SetPositionAndRotation(above, facing);
            return;
        }

        Vector3 forward = centerEyeAnchor.forward;
        forward.y = 0f;
        forward.Normalize();

        Vector3 left = -centerEyeAnchor.right;
        left.y = 0f;
        left.Normalize();

        Vector3 pos = centerEyeAnchor.position
                      + forward * hudForwardOffset
                      + left * hudLeftOffset
                      + Vector3.up * hudVerticalOffset;

        sessionHUD.transform.position = pos;

        // Face the player.
        Vector3 lookDir = sessionHUD.transform.position - centerEyeAnchor.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.001f)
            sessionHUD.transform.rotation = Quaternion.LookRotation(lookDir);
    }

    // world height of the hud canvas, so it can be stacked without overlapping
    float HudHeight()
    {
        var rect = sessionHUD.transform as RectTransform;
        return rect != null ? rect.rect.height * rect.lossyScale.y : 0f;
    }

    void UpdateTimerUI()
    {
        if (timerText == null) return;
        int minutes = Mathf.FloorToInt(timeRemaining / 60f);
        int seconds = Mathf.FloorToInt(timeRemaining % 60f);
        timerText.text = string.Format("{0:00}:{1:00} left", minutes, seconds);
    }

    // ── End of session ────────────────────────────────────────────────

    public void EndSession()
    {
        if (sessionEnded) return;
        sessionActive = false;
        sessionEnded = true;

        if (sessionHUD != null) sessionHUD.SetActive(false);

        // notes would otherwise sit in front of the feedback dashboard
        if (heldNotes != null) heldNotes.Hide();
        if (teleprompter != null) teleprompter.Hide();

        if (headLogger != null) headLogger.StopLogging();
        if (liveSpeechHud != null) liveSpeechHud.BeginFinalizing();
        StartCoroutine(FinishSessionAfterSpeech(Time.time));
    }

    private IEnumerator FinishSessionAfterSpeech(float endedAt)
    {
        if (speechAnalyzer != null) yield return speechAnalyzer.StopAnalysisGracefully();
        if (liveSpeechHud != null) liveSpeechHud.ShowFinal();

        feedbackController?.EndSessionAt(endedAt);
        resultsInputFrom = Time.time + ResultsInputDelay;

        // the audience reacts to the overall score
        if (audienceManager != null && feedbackController != null && feedbackController.CurrentReport != null)
            audienceManager.OnSessionEnded(Mathf.Clamp01(feedbackController.CurrentReport.scores.overall / 100f));
        // Only run the old AI-generated scores when explicitly using legacy mode.
        // Hybrid Option C uses ScoreCalculator and OpenAI coaching in FeedbackController.
        if (feedbackController != null && !feedbackController.UseHybridOpenAiCoaching)
            StageReadyVR.PerformanceScoring.REQ3SessionScoringBridge.OnSessionEnded(
                feedbackController.CurrentReport, feedbackController);

        Debug.Log("[SessionManager] Session ended.");
    }

    // Hook these to the HUD buttons (or A/B controller buttons).
    public void RestartSession()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
    }

    public void ReturnToMainMenu()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
    }
}