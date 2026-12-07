using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace StageReadyVR.Feedback
{
    /// <summary>
    /// World-space VR results panel. Attach to a Canvas (Render Mode = World Space)
    /// placed ~2m in front of the speaker spot. Wire the serialized fields to the
    /// child UI elements. Renders overall score, color-coded sub-score bars, a
    /// summary, scrollable AI coaching, and retry / next buttons.
    ///
    /// Built by the DashboardBuilder menu tool.
    public class DashboardPanel : MonoBehaviour
    {
        [Header("Overall")]
        [SerializeField] private Image overallFill;       // radial filled image
        [SerializeField] private TMP_Text overallLabel;
        [SerializeField] private TMP_Text gradeLabel;

        [Header("Sub-score bars (order: pace, filler, eye, volume, composure)")]
        [SerializeField] private Image[] barFills = new Image[5];
        [SerializeField] private TMP_Text[] barLabels = new TMP_Text[5];
        [SerializeField] private TMP_Text[] barScoreLabels = new TMP_Text[5];

        [Header("Summary + actions")]
        [SerializeField] private TMP_Text summaryText;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button nextButton;

        [Header("AI Coaching")]
        [SerializeField] private TMP_Text coachingStatus;       // "Generating..." / hidden when done
        [SerializeField] private TMP_Text strengthsText;
        [SerializeField] private TMP_Text recommendationsText;

        [Header("Backdrop")]
        [SerializeField] private DashboardBackdrop backdrop;     // dims scene behind the panel

        [Header("Animation")]
        [SerializeField] private float fillDuration = 0.8f;

        public System.Action OnRetry;
        public System.Action OnNext;

#if UNITY_EDITOR
        /// <summary>
        /// Editor-only wiring entry point used by the DashboardBuilder menu tool
        /// to assign the generated UI references. Not used at runtime.
        /// </summary>
        public void EditorWire(
            Image overallFill, TMP_Text overallLabel, TMP_Text gradeLabel,
            Image[] barFills, TMP_Text[] barLabels, TMP_Text[] barScoreLabels,
            TMP_Text summaryText, Button retryButton, Button nextButton,
            TMP_Text coachingStatus, TMP_Text strengthsText, TMP_Text recommendationsText,
            DashboardBackdrop backdrop)
        {
            this.overallFill = overallFill;
            this.overallLabel = overallLabel;
            this.gradeLabel = gradeLabel;
            this.barFills = barFills;
            this.barLabels = barLabels;
            this.barScoreLabels = barScoreLabels;
            this.summaryText = summaryText;
            this.retryButton = retryButton;
            this.nextButton = nextButton;
            this.coachingStatus = coachingStatus;
            this.strengthsText = strengthsText;
            this.recommendationsText = recommendationsText;
            this.backdrop = backdrop;
        }
#endif

        private void Awake()
        {
            if (retryButton != null) retryButton.onClick.AddListener(() => OnRetry?.Invoke());
            if (nextButton != null) nextButton.onClick.AddListener(() => OnNext?.Invoke());
            SetButtonLabel(retryButton, "Retry (A)");
            SetButtonLabel(nextButton, "Main Menu (B)");
            Hide();
        }

        private static void SetButtonLabel(Button button, string label)
        {
            if (button == null) return;
            TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null) text.text = label;
        }

        public void Hide()
        {
            if (backdrop != null) backdrop.Hide();
            gameObject.SetActive(false);
        }

        public void Show(SessionReport report)
        {
            if (backdrop != null) backdrop.FadeIn();   // dim the scene behind the panel
            gameObject.SetActive(true);

            TranscriptScoreBars.Prepare(this, barFills);
            RenderScores(report, true);
            if (summaryText != null) summaryText.text = BuildSummary(report);

            // coaching starts in a loading state; FeedbackController fills it in
            // when the language model response returns via ShowCoaching()
            if (coachingStatus != null)
            {
                coachingStatus.gameObject.SetActive(true);
                coachingStatus.text = "Generating personalized feedback\u2026";
            }
            if (strengthsText != null) strengthsText.text = "";
            if (recommendationsText != null) recommendationsText.text = "";
        }

        /// <summary>Redraws the scores after the transcript ratings arrive and the overall score is recomputed.</summary>
        // the report on screen, so a failed coaching call can settle the ai bars to n/a
        private SessionReport shownReport;

        public void UpdateScores(SessionReport report)
        {
            if (report == null || !gameObject.activeInHierarchy) return;
            RenderScores(report, false);
        }

        private void RenderScores(SessionReport report, bool coachingPending)
        {
            shownReport = report;
            var s = report.scores;
            if (gradeLabel != null) gradeLabel.text = ScoreCalculator.StarsText(s.stars);
            StarRow.Show(this, gradeLabel, s.stars);

            float[] vals = { s.pace, s.fillerControl, s.eyeContact, s.volume, s.composure };
            string[] names = { "Pace", "Filler control", "Audience facing", "Volume", "Composure" };

            for (int i = 0; i < barFills.Length && i < vals.Length; i++)
            {
                bool demo = (i == 0 && report.hybridPaceSource == "manual_demo") ||
                            (i == 1 && report.hybridFillerSource == "manual_demo") ||
                            (i == 3 && report.hybridVolumeSource == "manual_demo");

                if (barLabels != null && i < barLabels.Length && barLabels[i] != null)
                    barLabels[i].text = names[i] + (demo ? " [DEMO]" : "");
                if (barScoreLabels != null && i < barScoreLabels.Length && barScoreLabels[i] != null)
                    barScoreLabels[i].text = ScoreCalculator.IsAvailable(vals[i]) ? Mathf.RoundToInt(vals[i]).ToString() : "N/A";
            }

            TranscriptScoreBars.Show(this, s.conceptualContinuity, s.curiosityClosure, coachingPending);

            StopAllCoroutines();
            StartCoroutine(AnimateFills(s, vals));
        }

        /// <summary>
        /// Called by FeedbackController when the LLM coaching response returns.
        /// Populates summary/strengths/recommendations and clears loading state.
        /// </summary>
        public void ShowCoaching(StageReadyVR.Coaching.CoachingFeedback fb)
        {
            if (fb == null || !fb.ok)
            {
                if (coachingStatus != null)
                {
                    coachingStatus.gameObject.SetActive(true);
                    coachingStatus.text = CoachingFailureText(fb);
                }
                if (shownReport != null && gameObject.activeInHierarchy) RenderScores(shownReport, false);
                return;
            }

            if (coachingStatus != null) coachingStatus.gameObject.SetActive(false);

            // Summary as a short neutral paragraph.
            if (strengthsText != null)
            {
                string summary = string.IsNullOrEmpty(fb.summary) ? "" : EscapeMarkup(fb.summary) + "\n\n";
                strengthsText.text =
                    summary +
                    "<b><color=#269244>Strengths</color></b>\n" +         // green
                    ColoredBullets(fb.strengths, "#269244");
            }

            if (recommendationsText != null)
                recommendationsText.text =
                    "<b><color=#F36153>To improve</color></b>\n" +         // red (lighter)
                    ColoredBullets(fb.recommendations, "#F36153");
        }

        /// <summary>The line shown when coaching fails, with the reason when one is known.</summary>
        public static string CoachingFailureText(StageReadyVR.Coaching.CoachingFeedback fb)
        {
            const string generic = "Personalized feedback unavailable right now.";
            string reason = fb != null ? fb.error : null;
            if (string.IsNullOrWhiteSpace(reason)) return generic;
            // reasons can come from a network reply, so they are kept short and free of markup
            reason = EscapeMarkup(reason.Trim());
            if (reason.Length > 240) reason = reason.Substring(0, 240) + "...";
            return generic + "\n" + reason;
        }

        private static string ColoredBullets(string[] items, string hex)
        {
            if (items == null || items.Length == 0) return "-";
            var sb = new StringBuilder();
            foreach (var item in items)
                sb.Append("<color=").Append(hex).Append(">\u2022</color> ")
                  .Append(EscapeMarkup(item)).Append('\n');
            return sb.ToString().TrimEnd();
        }

        // Protect TMP rich text from accidental or malicious AI-provided tags.
        private static string EscapeMarkup(string value)
        {
            return (value ?? "").Replace("<", "‹").Replace(">", "›");
        }

        private System.Collections.IEnumerator AnimateFills(SessionScores s, float[] vals)
        {
            float t = 0f;
            while (t < fillDuration)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / fillDuration);

                if (overallFill != null) overallFill.fillAmount = (s.overall / 100f) * k;
                if (overallLabel != null) overallLabel.text = Mathf.RoundToInt(s.overall * k).ToString();

                for (int i = 0; i < barFills.Length && i < vals.Length; i++)
                    if (barFills[i] != null)
                    {
                        float v = Mathf.Max(0f, vals[i]);
                        barFills[i].fillAmount = (v / 100f) * k;
                        barFills[i].color = ScoreColor(v);
                    }

                yield return null;
            }
        }

        // Palette tiers: green (#269244) good, amber (#FFCC33) mid, red (#F36153) poor.
        public static Color ScoreColor(float score)
        {
            if (score >= 70f) return HexColor(0x26, 0x92, 0x44);   // green
            if (score >= 40f) return HexColor(0xFF, 0xCC, 0x33);   // amber
            return HexColor(0xF3, 0x61, 0x53);                     // red (lighter)
        }

        private static Color HexColor(int r, int g, int b)
        {
            return new Color(r / 255f, g / 255f, b / 255f);
        }


        public void ShowReq3Status(SessionReport report)
        {
            if (report == null || summaryText == null) return;
            string status = report.req3AiStatus;
            string detail;
            if (status == "completed" && report.req3AiScores != null)
            {
                var s = report.req3AiScores;
                detail = $"GPT-6 Luna: Eye {s.eyeContact}/100 | Fillers {s.fillerWords}/100 | " +
                         $"Confidence {s.confidence}/100 | Pace {s.speechPacing}/100\n" +
                         (s.feedback ?? "").Replace("<", "‹").Replace(">", "›");
            }
            else if (status == "failed")
                detail = "AI scoring unavailable: " + (report.req3AiError ?? "Please try again.");
            else
                detail = "AI performance scoring in progress...";
            summaryText.text = BuildSummary(report) + "\n" + detail;
        }
        private static string BuildSummary(SessionReport r)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"<b>{r.environmentName}</b>  ·  {Mathf.RoundToInt(r.durationSeconds)}s");
            string paceMarker = r.hybridPaceSource == "manual_demo" ? " [DEMO]" : "";
            string fillerMarker = r.hybridFillerSource == "manual_demo" ? " [DEMO]" : "";
            string volumeMarker = r.hybridVolumeSource == "manual_demo" ? " [DEMO]" : "";
            if (r.hybridPaceSource == "unavailable")
                sb.AppendLine("Speech pace and word count unavailable or incomplete.");
            else sb.AppendLine($"Words: {r.totalWords}{paceMarker}   ·   Avg pace: {Mathf.RoundToInt(r.averageWpm)} wpm{paceMarker}");
            sb.AppendLine($"Filler words: {r.fillerWordCount}{fillerMarker}   ·   Audience facing: {Mathf.RoundToInt(r.eyeContactRatio * 100)}%");
            if (volumeMarker.Length > 0) sb.AppendLine("Volume metric uses a DEMO value.");
            if (r.distractorsFired > 0)
                sb.AppendLine($"Distractors handled: {r.distractorsRecoveredQuickly}/{r.distractorsFired}");
            if (r.hybridPaceSource == "unavailable" || r.hybridFillerSource == "unavailable" || r.hybridAudienceFacingSource == "unavailable")
                sb.AppendLine("Some measurements were unavailable; the score uses the rest.");
            string transcript = r.transcript ?? "";
            if (transcript.Length > 140) transcript = transcript.Substring(0, 140) + "…";
            sb.AppendLine("Transcript: " + (string.IsNullOrWhiteSpace(transcript) ? "Not available" : EscapeMarkup(transcript)));
            return sb.ToString();
        }
    }
}