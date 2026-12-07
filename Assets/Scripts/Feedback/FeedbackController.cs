using System;
using System.Collections;
using System.IO;
using UnityEngine.Networking;
using StageReadyVR.HybridScoring;
using UnityEngine;

namespace StageReadyVR.Feedback
{
    /// <summary>
    /// Orchestrates feedback at the end of a session. Hook BeginSession() from
    /// SessionManager when a run starts, AddEvent() during the run for timeline
    /// markers, and EndSession() when the user finishes. It pulls final metrics
    /// from the assigned sources, scores them, persists JSON for the study, and
    /// drives the DashboardPanel.
    /// </summary>
    public class FeedbackController : MonoBehaviour
    {
        [Header("Metric sources (assign your managers in the inspector)")]
        [SerializeField] private MonoBehaviour speechSource;     // ISpeechMetricsSource
        [SerializeField] private MonoBehaviour gazeSource;       // IGazeMetricsSource
        [SerializeField] private MonoBehaviour distractorSource; // IDistractorMetricsSource

        [Header("UI")]
        [SerializeField] private DashboardPanel dashboard;
        [SerializeField] private StageReadyVR.Coaching.CoachingService coachingService;

        [Header("REQ-3 Hybrid (Unity Editor prototype)")]
        [Tooltip("One deterministic score + OpenAI coaching. Disables the old Anthropic coaching path.")]
        [SerializeField] private bool useHybridOpenAiCoaching = true;
        [SerializeField] private HybridManualOverrides manualMetricFallback = new HybridManualOverrides();

        [Header("Logging")]
        [SerializeField] private bool persistJson = true;

        private SessionReport _report;
        private float _startTime;
        private bool _active;

        private ISpeechMetricsSource Speech => speechSource as ISpeechMetricsSource;
        private IGazeMetricsSource Gaze => gazeSource as IGazeMetricsSource;
        private IDistractorMetricsSource Distractors => distractorSource as IDistractorMetricsSource;

        public SessionReport CurrentReport => _report;
        public DashboardPanel Dashboard => dashboard;
        public bool UseHybridOpenAiCoaching => useHybridOpenAiCoaching;
        public void ShowReq3Status(SessionReport report)
        {
            if (report == _report && dashboard != null)
                dashboard.ShowReq3Status(report);
        }

        public void BeginSession(string environmentName, string audienceMode = "", string scenario = "")
        {
            _report = new SessionReport { 
                environmentName = environmentName,
                audienceMode = audienceMode,
                scenario = scenario
            };
            _startTime = Time.time;
            _active = true;
            if (dashboard != null) dashboard.Hide();
        }

        /// <summary>Call from analyzers during the run to drop a timeline marker.</summary>
        public void AddEvent(EventKind kind, string label)
        {
            if (!_active || _report == null) return;
            _report.AddEvent(Time.time - _startTime, kind, label);
        }

        public void BindLiveSources(SpeechAnalyzer speech, HeadMovementLogger gaze, SessionManager session)
        {
            if (speech != null) speechSource = speech;
            if (gaze != null) gazeSource = gaze;
            if (session != null) distractorSource = session;
        }
        public void EndSession() { EndSessionAt(Time.time); }
        public void EndSessionAt(float endedAt)
        {
            if (!_active || _report == null) return;
            _active = false;
            _report.durationSeconds = Mathf.Max(0f, endedAt - _startTime);

            PullMetrics();
            // real presentations never substitute demo numbers; anything not measured is marked unavailable
            var live = speechSource as SpeechAnalyzer;
            if (live == null || !live.SpeechDataComplete || string.IsNullOrWhiteSpace(_report.transcript) || _report.totalWords <= 0)
            {
                _report.hybridPaceSource = "unavailable";
                _report.hybridFillerSource = "unavailable";
            }
            if (live == null || !live.HasVolumeData || _report.averageVolumeDb <= StageReadyVR.Scoring.PosterScoring.SpeechGateDb || _report.averageVolumeDb >= 0f)
            { _report.averageVolumeDb = -80f; _report.hybridVolumeSource = "unavailable"; }
            var head = gazeSource as HeadMovementLogger;
            if (Gaze == null || (head != null && !head.HasMetrics))
            { _report.hybridAudienceFacingSource = "unavailable"; _report.hybridComposureSource = "unavailable"; }
            ScoreCalculator.Calculate(_report);

            if (persistJson) Persist(_report);
            if (dashboard != null) dashboard.Show(_report);

            // Option C: Unity's ScoreCalculator is authoritative. OpenAI may
            // describe the score, but cannot create a competing set of numbers.
            if (useHybridOpenAiCoaching)
            {
                StartCoroutine(GetHybridOpenAiCoaching(_report));
                return;
            }

            // Legacy Anthropic coaching is available only when Hybrid is off.
            if (coachingService != null)
            {
                coachingService.GetCoaching(_report, fb =>
                {
                    if (dashboard != null) dashboard.ShowCoaching(fb);
                    if (!fb.ok) { Debug.LogWarning("[Coaching] Failed: " + fb.error); return; }

                    // store coaching into the report and re-save the file
                    _report.coachingSummary = fb.summary;
                    _report.coachingStrengths = fb.strengths;
                    _report.coachingRecommendations = fb.recommendations;
                    if (persistJson) Persist(_report);
                });
            }
        }

        private IEnumerator GetHybridOpenAiCoaching(SessionReport report)
        {
            // ccs and cci come from the transcript alone, so only missing speech data skips the request
            if (report.hybridPaceSource != "live" || report.hybridFillerSource != "live")
            {
                if (dashboard != null) dashboard.ShowCoaching(HybridOpenAIClient.Failure("No transcript was captured, so AI coaching was skipped."));
                Debug.LogWarning("[LiveSpeech] Incomplete live data; AI coaching skipped.");
                yield break;
            }
            string error;
            UnityWebRequest req = LiveSessionRelay.CreateCoachingRequest(report, out error);
            if (req == null)
            {
                if (dashboard != null) dashboard.ShowCoaching(HybridOpenAIClient.Failure(error));
                Debug.LogWarning("[Hybrid REQ-3] " + error);
                yield break;
            }

            using (req)
            {
                Debug.Log("[Hybrid REQ-3] Requesting OpenAI coaching for score " + report.scores.overall + "/100.");
                yield return req.SendWebRequest();
                var feedback = HybridOpenAIClient.ReadResponse(req);
                if (dashboard != null && report == _report) dashboard.ShowCoaching(feedback);
                if (!feedback.ok)
                {
                    Debug.LogWarning("[Hybrid REQ-3] Coaching failed: " + feedback.error);
                    yield break;
                }
                report.coachingSummary = feedback.summary;
                report.coachingStrengths = feedback.strengths;
                report.coachingRecommendations = feedback.recommendations;

                // the transcript ratings complete the seven poster scores, so the overall score is recomputed
                report.conceptualContinuityScore = feedback.conceptualContinuity != null && feedback.conceptualContinuity.assessable
                    ? Mathf.Clamp(feedback.conceptualContinuity.score, 0, 100) : -1;
                report.conceptualContinuityNote = feedback.conceptualContinuity != null ? feedback.conceptualContinuity.evidence ?? "" : "";
                report.curiosityClosureScore = feedback.curiosityClosure != null && feedback.curiosityClosure.assessable
                    ? Mathf.Clamp(feedback.curiosityClosure.score, 0, 100) : -1;
                report.curiosityClosureNote = feedback.curiosityClosure != null ? feedback.curiosityClosure.evidence ?? "" : "";
                ScoreCalculator.Calculate(report);
                if (dashboard != null && report == _report) dashboard.UpdateScores(report);

                if (persistJson) Persist(report);
                Debug.Log("[Hybrid REQ-3] OpenAI coaching completed. Overall score: " + report.scores.overall + ", stars " + report.scores.stars);
            }

        }

        private void PullMetrics()
        {
            if (Speech != null)
            {
                _report.totalWords = Speech.TotalWords;
                _report.fillerWordCount = Speech.FillerWordCount;
                _report.averageWpm = Speech.AverageWpm;
                _report.wpmStdDev = Speech.WpmStdDev;
                _report.averageVolumeDb = Speech.AverageVolumeDb;
                _report.volumeStdDevDb = Speech.VolumeStdDevDb;
                _report.longPauseCount = Speech.LongPauseCount;
                _report.longestPauseSeconds = Speech.LongestPauseSeconds;
                _report.transcript = Speech.Transcript;
            }
            if (Gaze != null)
            {
                _report.eyeContactRatio = Gaze.EyeContactRatio;
                _report.gazeDriftCount = Gaze.GazeDriftCount;
                _report.headStability = Gaze.HeadStability;
                // json has no nan, and the report is sent as json, so an unmeasured speed is stored as -1
                float speed = Gaze.MeanHeadSpeedDegPerSec;
                _report.meanHeadSpeedDegPerSec = float.IsNaN(speed) || float.IsInfinity(speed) ? -1f : speed;
            }
            if (Distractors != null)
            {
                _report.distractorsFired = Distractors.DistractorsFired;
                _report.distractorsRecoveredQuickly = Distractors.DistractorsRecoveredQuickly;
            }
        }

        private static void Persist(SessionReport report)
        {
            string dir = Path.Combine(Application.persistentDataPath, "sessions");
            Directory.CreateDirectory(dir);
            string stamp = report.startedAt.ToString("yyyy-MM-dd_HH-mm-ss");
            string path = Path.Combine(dir, $"session_{stamp}.json");
            File.WriteAllText(path, JsonUtility.ToJson(report, true));
            Debug.Log($"[Timing] ReportSaved path={path} " +
          $"bytes={new FileInfo(path).Length} " +
          $"totalReports={Directory.GetFiles(dir, "*.json").Length}");
        }

#if UNITY_EDITOR
        // Quick inspector hook for testing without a full run.
        [ContextMenu("Debug: Show Sample Report")]
        private void DebugSample()
        {
            var r = new SessionReport
            {
                environmentName = "Conference Hall",
                durationSeconds = 240f,
                totalWords = 520, fillerWordCount = 9, averageWpm = 148f, wpmStdDev = 22f,
                averageVolumeDb = -20f, volumeStdDevDb = 4f, longPauseCount = 3, longestPauseSeconds = 4.2f,
                eyeContactRatio = 0.72f, gazeDriftCount = 6, headStability = 0.81f, meanHeadSpeedDegPerSec = 18f,
                conceptualContinuityScore = 78, curiosityClosureScore = 64,
                distractorsFired = 2, distractorsRecoveredQuickly = 2
            };
            r.AddEvent(12f, EventKind.FillerWord, "um");
            r.AddEvent(48f, EventKind.Highlight, "Steady eye contact");
            r.AddEvent(95f, EventKind.LongPause, "4.2s pause");
            r.AddEvent(150f, EventKind.Distractor, "Phone rang");
            ScoreCalculator.Calculate(r);
            if (dashboard != null) dashboard.Show(r);
        }
#endif
    }
}
