using System.Collections.Generic;
using UnityEngine;
using StageReadyVR.Feedback;

/// <summary>
/// Continuous speech analysis for a practice session. Transcription comes from
/// a SpeechTranscriber (currently the AssemblyTranscriber stub). Accumulates
/// transcription, tracks words
/// per minute over a sliding window, counts filler words and long pauses, and
/// measures microphone RMS volume. Implements ISpeechMetricsSource so the
/// feedback module can pull final values at session end.
///
/// Scene setup:
///   1. Add a SpeechTranscriber component (AssemblyTranscriber) to the scene.
///   2. Drag it into 'transcriber' below.
///   3. Optionally wire FeedbackController so AddEvent markers appear.
/// Because a transcriber may stop listening after silence, this component
/// re-activates it whenever it stops while a session is active, giving a
/// continuous transcription stream across the whole talk.
/// </summary>
public class SpeechAnalyzer : MonoBehaviour, ISpeechMetricsSource
{
    [Header("Transcription")]
    [Tooltip("Speech-to-text source; AssemblyTranscriber is the current stub")]
    public SpeechTranscriber transcriber;

    [Header("Feedback (optional)")]
    [Tooltip("Drops timeline markers for fillers / pauses if assigned")]
    public FeedbackController feedbackController;

    [Header("Volume Sampling")]
    [Tooltip("Microphone device name; empty = system default")]
    public string microphoneDevice = "";
    [Tooltip("How often to sample mic RMS in seconds")]
    public float volumeSampleRate = 0.1f;

    [Header("Pace Window")]
    [Tooltip("Sliding window (seconds) used to compute instantaneous WPM")]
    public float wpmWindowSeconds = 10f;

    [Header("Pause Detection")]
    [Tooltip("Silence longer than this (seconds) counts as a long pause")]
    public float pauseThreshold = 2.5f;

    // only true disfluencies count; words such as like, so or well are usually real
    // words in a sentence, and counting them would punish ordinary speech
    public static readonly string[] FillerWords =
    {
        "um", "umm", "uh", "uhh", "uhm", "er", "erm", "ah", "hmm", "mm", "you know", "i mean"
    };

    // seconds after the last loud mic reading that still count as speaking
    const float SpeakingHoldSeconds = 0.5f;

    // a partial transcript arrives roughly this long after the speaker starts a turn
    const float PartialLatencySeconds = 0.5f;

    // used to spread a turn's words when its start was not seen, about 150 wpm
    const float FallbackSecondsPerWord = 0.4f;

    // ── Internal state ────────────────────────────────────────────────
    private bool isAnalyzing = false;
    private bool finishingSpeech;
    private float speechEndedAt = -1f;
    public bool SpeechDataComplete { get; private set; }
    public string LiveCaption => (committedTranscript + " " + lastPartial).Trim();
    public string LiveSpeechStatus => transcriber is AssemblyTranscriber a ? a.Status : "Speech source not available";
    public bool LiveSpeechStartupFinished => transcriber is AssemblyTranscriber a && a.StartupFinished;
    public bool LiveSpeechReady => transcriber is AssemblyTranscriber a && a.CaptureReady;
    public void MarkPresentationStarted()
    {
        if (!isAnalyzing) return;
        ResetState();
        sessionStartTime = lastWordTime = Time.time;
    }
    private float sessionStartTime = 0f;
    private float lastWordTime = 0f;

    private int totalWords = 0;
    private int fillerCount = 0;
    private int longPauseCount = 0;
    private float longestPause = 0f;

    private string committedTranscript = "";   // accumulated finalized text
    private string lastPartial = "";

    // pace tracking: timestamp of each word for sliding-window WPM
    private readonly List<float> wordTimestamps = new List<float>();
    private readonly List<float> wpmSamples = new List<float>();

    // volume tracking
    private AudioClip micClip;
    private float volumeTimer = 0f;
    private readonly List<float> volumeSamplesDb = new List<float>();
    private const int MicSampleWindow = 256;

    // [TIMING] transcription-lag measurement.
    // _lastStoppedTime marks when the SDK stopped listening (utterance end);
    // OnFull logs the delta to the finalized transcript. Values are collected
    // in _lagSamples and summarized at StopAnalysis for the paper's
    // latency reporting (mean / min / max / n).
    private float _lastStoppedTime = -1f;
    private float turnStartedAt = -1f;
    private float lastLoudAt = -100f;
    private readonly List<float> _lagSamples = new List<float>();

    // ── ISpeechMetricsSource implementation ───────────────────────────

    public int TotalWords => totalWords;
    public int FillerWordCount => fillerCount;
    public float AverageWpm => ComputeAverageWpm();
    public float WpmStdDev => ComputeWpmStdDev();
    public float AverageVolumeDb => ComputeAverageVolumeDb();
    public float VolumeStdDevDb => ComputeVolumeStdDevDb();

    /// <summary>True while the mic hears speech, so gaze can be judged over speaking time only.</summary>
    public bool IsSpeaking => isAnalyzing && Time.time - lastLoudAt <= SpeakingHoldSeconds;

    /// <summary>True once any mic level was measured, so a silent mic is not mistaken for silence.</summary>
    public bool HasVolumeData => volumeSamplesDb.Count > 0;
    public int LongPauseCount => longPauseCount;
    public float LongestPauseSeconds => longestPause;
    public string Transcript => GetTranscript();

    // ── Public API ────────────────────────────────────────────────────

    public void StartAnalysis()
    {
        ResetState();
        finishingSpeech = false;
        speechEndedAt = -1f;
        SpeechDataComplete = false;
        // Preserve a configured AssemblyAI instance; repair missing/legacy scene wiring.
        if (!(transcriber is AssemblyTranscriber))
        {
            transcriber = GetComponent<AssemblyTranscriber>();
            if (transcriber == null) transcriber = gameObject.AddComponent<AssemblyTranscriber>();
        }
        if (feedbackController == null) feedbackController = FindObjectOfType<FeedbackController>();
        isAnalyzing = true;
        sessionStartTime = Time.time;
        lastWordTime = Time.time;

        SubscribeTranscriber();
        //StartMicrophone();
        ActivateTranscriber();

        Debug.Log("[SpeechAnalyzer] Analysis started.");
    }

    public System.Collections.IEnumerator StopAnalysisGracefully()
    {
        if (!isAnalyzing || finishingSpeech) yield break;
        finishingSpeech = true;
        speechEndedAt = Time.time;
        if (transcriber is AssemblyTranscriber assembly)
        {
            yield return assembly.FinishGracefully();
            SpeechDataComplete = assembly.CompletedSuccessfully && string.IsNullOrWhiteSpace(lastPartial);
        }
        StopAnalysis();
    }

    private void CaptureSharedVolume(float db)
    {
        if (!isAnalyzing) return;
        volumeSamplesDb.Add(db);
        if (db > StageReadyVR.Scoring.PosterScoring.SpeechGateDb) lastLoudAt = Time.time;
    }

    public void StopAnalysis()
    {
        if (speechEndedAt < 0f) speechEndedAt = Time.time;
        isAnalyzing = false;

        UnsubscribeTranscriber();
        if (transcriber != null) transcriber.Deactivate();
        //StopMicrophone();

        Debug.Log($"[SpeechAnalyzer] Analysis stopped. Words: {totalWords}, " +
                  $"Fillers: {fillerCount}, Avg WPM: {AverageWpm:F0}");

        // [TIMING] Summarize transcription lag for this session.
        LogLagSummary();
    }

    // ── Transcriber wiring ────────────────────────────────────────────

    private void SubscribeTranscriber()
    {
        if (transcriber == null)
        {
            Debug.LogError("[SpeechAnalyzer] No SpeechTranscriber assigned.");
            return;
        }
        // unsubscribe first so a repeated StartAnalysis can't double-register
        UnsubscribeTranscriber();
        transcriber.OnPartialTranscription += OnPartial;
        transcriber.OnFullTranscription += OnFull;
        transcriber.OnStoppedListening += OnStoppedListening;
        if (transcriber is AssemblyTranscriber assembly) assembly.OnVolumeDb += CaptureSharedVolume;
    }

    private void UnsubscribeTranscriber()
    {
        if (transcriber == null) return;
        transcriber.OnPartialTranscription -= OnPartial;
        transcriber.OnFullTranscription -= OnFull;
        transcriber.OnStoppedListening -= OnStoppedListening;
        if (transcriber is AssemblyTranscriber assembly) assembly.OnVolumeDb -= CaptureSharedVolume;
    }

    private void ActivateTranscriber()
    {
        if (transcriber != null && isAnalyzing)
            transcriber.Activate();
    }

    // Transcribers can drop out after each finalized utterance / silence. To keep
    // a continuous transcription across a whole speech, restart it, but on a
    // short delay so the service finishes its stop cycle first, and guarded so
    // multiple OnStoppedListening callbacks don't queue several restarts.
    private bool _reactivateQueued;

    private void OnStoppedListening()
    {
        // [TIMING] Mark utterance end before any guard, so every stop event
        // stamps the reference time even if a reactivation is already queued.
        _lastStoppedTime = Time.realtimeSinceStartup;

        if (!isAnalyzing || finishingSpeech || _reactivateQueued) return;
        _reactivateQueued = true;
        StartCoroutine(ReactivateAfterDelay());
    }

    private System.Collections.IEnumerator ReactivateAfterDelay()
    {
        // Small gap lets the service fully release before we re-activate.
        yield return new WaitForSeconds(0.15f);
        _reactivateQueued = false;
        if (isAnalyzing && !finishingSpeech)
            ActivateTranscriber();
    }

    private void OnPartial(string text)
    {
        // the first partial of a turn marks roughly when the speaker began it
        if (turnStartedAt < 0f && !string.IsNullOrWhiteSpace(text)) turnStartedAt = Time.time - PartialLatencySeconds;
        lastPartial = text;
    }

    // Full transcription is the finalized chunk for an utterance. We append
    // each chunk rather than trusting a single end-of-session string, which
    // some services truncate.
    private void OnFull(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        // [TIMING] Lag from utterance end (OnStoppedListening) to finalized
        // transcript arrival. Only logged when a stop was stamped and the
        // delta is sane (>0, < 30 s); a final chunk can occasionally arrive
        // before the stop event, which would give a meaningless value.
        if (_lastStoppedTime > 0f)
        {
            float lag = Time.realtimeSinceStartup - _lastStoppedTime;
            if (lag > 0f && lag < 30f)
            {
                _lagSamples.Add(lag);
                Debug.Log($"[Timing] TranscriptFinal lag={lag:F2}s " +
                          $"words={TokenizeLower(text).Length}");
            }
            _lastStoppedTime = -1f;
        }

        ProcessFinalizedChunk(text);
        committedTranscript += " " + text;
        lastPartial = "";
    }

    // [TIMING] Per-session summary line, grep logcat for "[Timing] TranscriptLagSummary".
    private void LogLagSummary()
    {
        if (_lagSamples.Count == 0)
        {
            Debug.Log("[Timing] TranscriptLagSummary n=0");
            return;
        }
        float sum = 0f, min = float.MaxValue, max = 0f;
        foreach (var s in _lagSamples)
        {
            sum += s;
            if (s < min) min = s;
            if (s > max) max = s;
        }
        Debug.Log($"[Timing] TranscriptLagSummary n={_lagSamples.Count} " +
                  $"mean={sum / _lagSamples.Count:F2}s min={min:F2}s max={max:F2}s");
    }

    // ── Transcript processing ─────────────────────────────────────────

    private void ProcessFinalizedChunk(string chunk)
    {
        string[] words = TokenizeLower(chunk);
        if (words.Length == 0) { turnStartedAt = -1f; return; }

        float now = speechEndedAt >= 0f ? speechEndedAt : Time.time;

        // a final turn arrives all at once, so its words are spread across the time it
        // was spoken; stamping them all at arrival would make pace look jumpy
        float spokenFrom = turnStartedAt >= 0f ? turnStartedAt : now - words.Length * FallbackSecondsPerWord;
        spokenFrom = Mathf.Clamp(spokenFrom, lastWordTime, now);
        turnStartedAt = -1f;

        // pause detection: silence between the previous turn and this one
        float gap = spokenFrom - lastWordTime;
        if (gap >= pauseThreshold)
        {
            longPauseCount++;
            if (gap > longestPause) longestPause = gap;
            feedbackController?.AddEvent(EventKind.LongPause, $"{gap:F1}s pause");
        }

        // multi-word filler phrases first, then single tokens
        int i = 0;
        while (i < words.Length)
        {
            bool matchedPhrase = false;

            foreach (var filler in FillerWords)
            {
                if (!filler.Contains(" ")) continue;
                string[] parts = filler.Split(' ');
                if (i + parts.Length > words.Length) continue;

                bool all = true;
                for (int k = 0; k < parts.Length; k++)
                    if (words[i + k] != parts[k]) { all = false; break; }

                if (all)
                {
                    RegisterFiller(filler);
                    i += parts.Length;
                    matchedPhrase = true;
                    break;
                }
            }
            if (matchedPhrase) continue;

            if (System.Array.IndexOf(FillerWords, words[i]) >= 0)
                RegisterFiller(words[i]);

            i++;
        }

        for (int w = 0; w < words.Length; w++)
            wordTimestamps.Add(Mathf.Lerp(spokenFrom, now, words.Length == 1 ? 1f : (float)w / (words.Length - 1)));

        totalWords += words.Length;
        lastWordTime = now;
    }

    private void RegisterFiller(string filler)
    {
        fillerCount++;
        feedbackController?.AddEvent(EventKind.FillerWord, filler);
    }

    private static string[] TokenizeLower(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new string[0];
        string cleaned = "";
        foreach (char c in text.ToLowerInvariant())
            cleaned += char.IsLetterOrDigit(c) || c == ' ' ? c : ' ';
        return cleaned.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
    }

    // ── Pace computation ──────────────────────────────────────────────

    private bool _inPaceSpike;

    private void SampleSlidingWpm()
    {
        float now = Time.time;
        float cutoff = now - wpmWindowSeconds;

        int inWindow = 0;
        for (int i = wordTimestamps.Count - 1; i >= 0; i--)
        {
            if (wordTimestamps[i] < cutoff) break;
            inWindow++;
        }

        float windowMinutes = wpmWindowSeconds / 60f;
        float wpm = inWindow / windowMinutes;

        // only full windows with speech in them measure pace; silence is a pause, not slow speech
        if (inWindow > 0 && now - sessionStartTime >= wpmWindowSeconds) wpmSamples.Add(wpm);

        if (wpm > 200f)
        {
            if (!_inPaceSpike)
            {
                _inPaceSpike = true;
                feedbackController?.AddEvent(EventKind.PaceSpike, $"{wpm:F0} wpm");
            }
        }
        else
        {
            _inPaceSpike = false;
        }
    }

    private float ComputeAverageWpm()
    {
        float elapsed = (speechEndedAt >= 0f ? speechEndedAt : Time.time) - sessionStartTime;
        float minutes = Mathf.Max(elapsed / 60f, 0.01f);
        return totalWords / minutes;
    }

    private float ComputeWpmStdDev()
    {
        if (wpmSamples.Count < 2) return 0f;
        float mean = 0f;
        foreach (var s in wpmSamples) mean += s;
        mean /= wpmSamples.Count;

        float sumSq = 0f;
        foreach (var s in wpmSamples) sumSq += (s - mean) * (s - mean);
        return Mathf.Sqrt(sumSq / wpmSamples.Count);
    }

    // ── Volume (microphone RMS) ───────────────────────────────────────

    private void StartMicrophone()
    {
        if (Microphone.devices.Length == 0)
        {
            Debug.LogWarning("[SpeechAnalyzer] No microphone detected; volume disabled.");
            return;
        }
        string device = string.IsNullOrEmpty(microphoneDevice) ? null : microphoneDevice;
        micClip = Microphone.Start(device, true, 1, AudioSettings.outputSampleRate);
    }

    private void StopMicrophone()
    {
        if (Microphone.IsRecording(string.IsNullOrEmpty(microphoneDevice) ? null : microphoneDevice))
            Microphone.End(string.IsNullOrEmpty(microphoneDevice) ? null : microphoneDevice);
        micClip = null;
    }

    private void SampleVolume()
    {
        if (micClip == null) return;

        string device = string.IsNullOrEmpty(microphoneDevice) ? null : microphoneDevice;
        int pos = Microphone.GetPosition(device) - MicSampleWindow;
        if (pos < 0) return;

        float[] buffer = new float[MicSampleWindow];
        micClip.GetData(buffer, pos);

        float sumSq = 0f;
        foreach (float sample in buffer) sumSq += sample * sample;
        float rms = Mathf.Sqrt(sumSq / MicSampleWindow);
        float db = rms > 0.0001f ? 20f * Mathf.Log10(rms) : -80f;

        volumeSamplesDb.Add(db);
    }

    private float ComputeAverageVolumeDb()
    {
        StageReadyVR.Scoring.PosterScoring.SpeakingLevel(volumeSamplesDb, out float mean, out _);
        return float.IsNaN(mean) ? -80f : mean;
    }

    private float ComputeVolumeStdDevDb()
    {
        StageReadyVR.Scoring.PosterScoring.SpeakingLevel(volumeSamplesDb, out _, out float std);
        return float.IsNaN(std) ? 0f : std;
    }

    // ── Unity lifecycle ───────────────────────────────────────────────

    void Update()
    {
        if (!isAnalyzing || finishingSpeech) return;

        volumeTimer += Time.deltaTime;
        if (volumeTimer >= volumeSampleRate)
        {
            volumeTimer = 0f;
            //SampleVolume();
            SampleSlidingWpm();
        }
    }

    void OnDestroy()
    {
        UnsubscribeTranscriber();
        if (transcriber != null) transcriber.Deactivate();
    }

    // ── Helpers ───────────────────────────────────────────────────────

    private void ResetState()
    {
        totalWords = 0;
        fillerCount = 0;
        longPauseCount = 0;
        longestPause = 0f;
        committedTranscript = "";
        lastPartial = "";
        wordTimestamps.Clear();
        wpmSamples.Clear();
        volumeSamplesDb.Clear();
        volumeTimer = 0f;
        _inPaceSpike = false;
        // [TIMING] reset lag capture per session
        _lastStoppedTime = -1f;
        _lagSamples.Clear();
        turnStartedAt = -1f;
        lastLoudAt = -100f;
    }

    public string GetTranscript() => committedTranscript.Trim();
}