using System;
using System.Collections.Generic;
using UnityEngine;

namespace StageReadyVR.Feedback
{
    /// <summary>
    /// A single notable moment during a session (filler word, long pause,
    /// gaze drift, distractor event). Rendered as a marker on the timeline.
    /// </summary>
    [Serializable]
    public struct TimelineEvent
    {
        public float timeSeconds;     // offset from session start
        public EventKind kind;
        public string label;          // short human-readable note

        public TimelineEvent(float t, EventKind kind, string label)
        {
            this.timeSeconds = t;
            this.kind = kind;
            this.label = label;
        }
    }

    public enum EventKind
    {
        FillerWord,
        LongPause,
        GazeDrift,      // looked away from audience too long
        Distractor,     // an external distractor fired
        PaceSpike,      // spoke too fast
        Highlight       // a good moment (sustained eye contact, steady pace)
    }

    /// <summary>
    /// Raw metrics for one practice session. Populated by SpeechAnalyzer,
    /// HeadMovementLogger and SessionManager during the run, then handed to
    /// ScoreCalculator and the dashboard at the end.
    /// </summary>
    [Serializable]
    public class SessionReport
    {
        public string sessionId = Guid.NewGuid().ToString("N");
        public DateTime startedAt = DateTime.Now;
        public string environmentName = "Boardroom";

        public string audienceMode = "";     // Supportive / Distracting / Mixed
        public string scenario = "";          // e.g. "job interview", "conference talk"

        // --- duration ---
        public float durationSeconds;

        // --- speech (from SpeechAnalyzer) ---
        public int totalWords;
        public int fillerWordCount;
        public float averageWpm;
        public float wpmStdDev;             // pace consistency; lower is steadier
        public float averageVolumeDb;       // mic RMS in dBFS while speaking, negative
        public float volumeStdDevDb;        // spread of speaking loudness; lower is steadier
        public int longPauseCount;          // pauses over PauseThreshold
        public float longestPauseSeconds;

        // --- gaze / posture (from HeadMovementLogger) ---
        public float eyeContactRatio;       // 0..1, time facing audience
        public float gazeDriftCount;        // distinct look-away episodes
        public float headStability;         // 0..1, 1 = very still (jitter low)
        public float meanHeadSpeedDegPerSec = -1f; // average head turning speed, drives composure; -1 when not measured

        // --- distractors (from SessionManager) ---
        public int distractorsFired;
        public int distractorsRecoveredQuickly;

        public string transcript = "";

        // --- transcript ratings from the language model, -1 until rated or when not assessable ---
        public int conceptualContinuityScore = -1;
        public string conceptualContinuityNote = "";
        public int curiosityClosureScore = -1;
        public string curiosityClosureNote = "";

        // REQ-3 Hybrid: source labels prevent simulated values being presented as
        // measurements from a real VR presentation ("live", "manual_demo", "demo").
        public string hybridPaceSource = "live";
        public string hybridFillerSource = "live";
        public string hybridVolumeSource = "live";
        public string hybridAudienceFacingSource = "live";
        public string hybridComposureSource = "live";

        // --- LLM coaching (populated after the API responds) ---
        public string coachingSummary = "";
        public string[] coachingStrengths;
        public string[] coachingRecommendations;

        // --- computed by ScoreCalculator (filled in post-session) ---
        public SessionScores scores;
        // REQ-3 AI scores are separate from the existing calculated scores.
        public StageReadyVR.PerformanceScoring.PerformanceScores req3AiScores;
        public string req3AiStatus = "not_requested";
        public string req3AiError = "";

        public List<TimelineEvent> events = new List<TimelineEvent>();

        public void AddEvent(float t, EventKind kind, string label)
            => events.Add(new TimelineEvent(t, kind, label));
    }

    /// <summary>
    /// The poster scores, each 0..100 or -1 when it could not be measured. Overall is
    /// the weighted blend of the available scores and stars its 1 to 5 level.
    /// </summary>
    [Serializable]
    public struct SessionScores
    {
        public float overall;
        public int stars;
        public float pace;
        public float fillerControl;
        public float eyeContact;            // audience facing, by head direction
        public float volume;
        public float composure;
        public float conceptualContinuity;  // ccs, rated by the language model
        public float curiosityClosure;      // cci, rated by the language model
    }
}
