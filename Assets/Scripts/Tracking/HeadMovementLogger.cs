using System.Collections.Generic;
using StageReadyVR.Feedback;
using StageReadyVR.Scoring;
using UnityEngine;

/// <summary>
/// Samples the headset camera during a session and derives the two head based
/// poster metrics: audience facing (share of speaking time the head points within
/// 30 degrees of a listener) and composure (how calm the head motion is).
/// Implements IGazeMetricsSource so the feedback module can pull final values.
/// Head direction is a proxy for gaze, the headset has no eye tracking here.
/// </summary>
public class HeadMovementLogger : MonoBehaviour, IGazeMetricsSource
{
    [Header("References")]
    [Tooltip("The head camera transform from the XR rig")]
    public Transform centerEyeAnchor;
    [Tooltip("Tells speaking time from silence; found in the scene when empty")]
    public SpeechAnalyzer speech;

    [Header("Sampling Settings")]
    [Tooltip("How often to capture a head sample in seconds (0.1 = 10 times per second)")]
    public float sampleRate = 0.1f;

    [Header("Gaze Settings")]
    [Tooltip("Tag of the listeners the speaker should face")]
    public string audienceTag = "AudienceNPC";
    [Tooltip("Pitch angle below which the player is considered looking down (at notes/floor)")]
    public float lookDownThreshold = -15f;

    // a seated listener's head sits about this high above their root when no head bone exists
    const float SeatedHeadHeight = 1.15f;

    readonly List<HeadSample> samples = new List<HeadSample>();
    readonly List<Vector3> listeners = new List<Vector3>();
    bool isLogging;
    float sampleTimer;
    float sessionStartTime;
    HeadMetrics cachedMetrics;

    [System.Serializable]
    public class HeadSample
    {
        public float timestamp;     // seconds since session start
        public Quaternion rotation; // world rotation of the head
        public Vector3 position;
        public bool speaking;       // the mic heard speech at this moment
        public bool facing;         // the head pointed within the threshold of a listener
    }

    public class HeadMetrics
    {
        public int totalSamples;
        public int speakingSamples;
        public float sessionDuration;
        public float audienceFacingPercent;     // over speaking time, or all time when speech was never detected
        public float meanHeadSpeedDegPerSec;
        public float headStabilityScore;        // 0-1, kept for reports, 1 = calm
        public float lookingDownPercentage;
        public int gazeDrifts;
    }

    // ── IGazeMetricsSource ────────────────────────────────────────────

    public float EyeContactRatio => cachedMetrics != null ? cachedMetrics.audienceFacingPercent / 100f : 0f;
    public float HeadStability => cachedMetrics != null ? cachedMetrics.headStabilityScore : 0f;
    public float GazeDriftCount => cachedMetrics != null ? cachedMetrics.gazeDrifts : 0f;
    public float MeanHeadSpeedDegPerSec => cachedMetrics != null ? cachedMetrics.meanHeadSpeedDegPerSec : float.NaN;

    /// <summary>True when there are enough samples for the metrics to mean something.</summary>
    public bool HasMetrics => cachedMetrics != null && cachedMetrics.totalSamples >= 2;

    // ── Public API ────────────────────────────────────────────────────

    /// <summary>Begins a new logging session and clears any previous data. Called by SessionManager.</summary>
    public void StartLogging()
    {
        if (centerEyeAnchor == null && Camera.main != null) centerEyeAnchor = Camera.main.transform;
        if (speech == null) speech = FindObjectOfType<SpeechAnalyzer>();

        CollectListeners();
        samples.Clear();
        sampleTimer = 0f;
        cachedMetrics = null;
        sessionStartTime = Time.time;
        isLogging = true;
    }

    /// <summary>Stops logging and caches the metrics so the feedback module can read them at once.</summary>
    public void StopLogging()
    {
        isLogging = false;
        cachedMetrics = ComputeMetrics();
        Debug.Log($"[HeadMovementLogger] Logging stopped. {samples.Count} samples, facing {cachedMetrics.audienceFacingPercent:F0}%, " +
                  $"head speed {cachedMetrics.meanHeadSpeedDegPerSec:F1} deg/s.");
    }

    /// <summary>Replaces the listener positions, for audiences placed after logging started.</summary>
    public void SetListeners(IEnumerable<Vector3> headPositions)
    {
        listeners.Clear();
        if (headPositions != null) listeners.AddRange(headPositions);
    }

    public List<HeadSample> GetSamples() => samples;

    public HeadMetrics ComputeMetrics()
    {
        var metrics = new HeadMetrics { meanHeadSpeedDegPerSec = float.NaN };
        if (samples.Count < 2) return metrics;

        metrics.totalSamples = samples.Count;
        metrics.sessionDuration = samples[samples.Count - 1].timestamp - samples[0].timestamp;

        int speaking = 0, facingWhileSpeaking = 0, facingAll = 0, lookingDown = 0;
        bool wasFacing = true;
        var rotations = new List<Quaternion>(samples.Count);
        var times = new List<float>(samples.Count);

        foreach (HeadSample s in samples)
        {
            rotations.Add(s.rotation);
            times.Add(s.timestamp);
            if (s.facing) facingAll++;
            if (s.speaking)
            {
                speaking++;
                if (s.facing) facingWhileSpeaking++;
            }
            if (wasFacing && !s.facing) metrics.gazeDrifts++;
            wasFacing = s.facing;

            float pitch = s.rotation.eulerAngles.x;
            if (pitch > 180f) pitch -= 360f;
            // unity pitch is positive looking down
            if (-pitch < lookDownThreshold) lookingDown++;
        }

        metrics.speakingSamples = speaking;
        // the poster scores facing over speaking time; with no mic readings at all it falls back to the whole session
        metrics.audienceFacingPercent = speaking > 0
            ? PosterScoring.AudienceFacing(facingWhileSpeaking, speaking)
            : PosterScoring.AudienceFacing(facingAll, samples.Count);
        metrics.lookingDownPercentage = 100f * lookingDown / samples.Count;
        metrics.meanHeadSpeedDegPerSec = PosterScoring.MeanAngularSpeed(rotations, times);

        float composure = PosterScoring.Composure(metrics.meanHeadSpeedDegPerSec);
        metrics.headStabilityScore = float.IsNaN(composure) ? 0f : composure / 100f;
        return metrics;
    }

    void Update()
    {
        if (!isLogging || centerEyeAnchor == null) return;

        sampleTimer += Time.deltaTime;
        if (sampleTimer < sampleRate) return;
        sampleTimer = 0f;
        CaptureSample();
    }

    void CaptureSample()
    {
        Vector3 position = centerEyeAnchor.position;
        Vector3 forward = centerEyeAnchor.forward;
        samples.Add(new HeadSample
        {
            timestamp = Time.time - sessionStartTime,
            rotation = centerEyeAnchor.rotation,
            position = position,
            speaking = speech != null && speech.IsSpeaking,
            facing = listeners.Count > 0
                ? PosterScoring.IsFacing(position, forward, listeners)
                : FacesFallbackDirection(forward)
        });
    }

    // without listeners the best guess is the direction the scene put the speaker in at the start
    bool FacesFallbackDirection(Vector3 forward)
    {
        if (samples.Count == 0) return true;
        Vector3 first = samples[0].rotation * Vector3.forward;
        first.y = 0f;
        forward.y = 0f;
        return Vector3.Angle(first, forward) <= PosterScoring.FacingThresholdDegrees;
    }

    void CollectListeners()
    {
        listeners.Clear();
        GameObject[] tagged;
        try { tagged = GameObject.FindGameObjectsWithTag(audienceTag); }
        catch (UnityException) { tagged = new GameObject[0]; }

        foreach (GameObject npc in tagged)
        {
            if (!npc.activeInHierarchy) continue;
            Animator animator = npc.GetComponentInChildren<Animator>();
            Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            listeners.Add(head != null ? head.position : npc.transform.position + Vector3.up * SeatedHeadHeight);
        }
        if (listeners.Count == 0) Debug.LogWarning("[HeadMovementLogger] No listeners found; facing uses the starting direction.");
    }
}
