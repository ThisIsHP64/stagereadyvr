using StageReadyVR.Scoring;
using UnityEngine;

namespace StageReadyVR.Feedback
{
    /// <summary>
    /// Turns a finished SessionReport into the seven poster scores, the overall score
    /// and the 1 to 5 star level. The formulas live in PosterScoring; this class only
    /// decides which measurements are trustworthy enough to score. A score that could
    /// not be measured is stored as -1 and left out of the overall score.
    /// </summary>
    public static class ScoreCalculator
    {
        public const float Unavailable = -1f;

        // weights for the overall score; missing metrics share their weight with the rest
        public const float WPace = 0.15f;
        public const float WFiller = 0.15f;
        public const float WFacing = 0.15f;
        public const float WVolume = 0.10f;
        public const float WComposure = 0.15f;
        public const float WContinuity = 0.15f;
        public const float WCuriosity = 0.15f;

        public static SessionScores Calculate(SessionReport r)
        {
            bool speech = r.hybridPaceSource != "unavailable";
            bool fillers = r.hybridFillerSource != "unavailable";
            bool gaze = r.hybridAudienceFacingSource != "unavailable";
            bool head = r.hybridComposureSource != "unavailable" && r.meanHeadSpeedDegPerSec >= 0f;
            bool volume = r.hybridVolumeSource != "unavailable" && !float.IsNaN(r.averageVolumeDb) && r.averageVolumeDb > PosterScoring.SpeechGateDb;

            float pace = speech ? PosterScoring.Pace(r.averageWpm, r.wpmStdDev) : float.NaN;
            float filler = fillers ? PosterScoring.FillerControl(r.fillerWordCount, r.totalWords) : float.NaN;
            float facing = gaze ? Mathf.Clamp01(r.eyeContactRatio) * 100f : float.NaN;
            float vol = volume ? PosterScoring.Volume(r.averageVolumeDb, r.volumeStdDevDb) : float.NaN;
            float composure = head ? PosterScoring.Composure(r.meanHeadSpeedDegPerSec) : float.NaN;
            float ccs = r.conceptualContinuityScore >= 0 ? Mathf.Clamp(r.conceptualContinuityScore, 0, 100) : float.NaN;
            float cci = r.curiosityClosureScore >= 0 ? Mathf.Clamp(r.curiosityClosureScore, 0, 100) : float.NaN;

            float overall = PosterScoring.Overall(new[]
            {
                new WeightedScore(pace, WPace),
                new WeightedScore(filler, WFiller),
                new WeightedScore(facing, WFacing),
                new WeightedScore(vol, WVolume),
                new WeightedScore(composure, WComposure),
                new WeightedScore(ccs, WContinuity),
                new WeightedScore(cci, WCuriosity)
            });

            var s = new SessionScores
            {
                pace = Stored(pace),
                fillerControl = Stored(filler),
                eyeContact = Stored(facing),
                volume = Stored(vol),
                composure = Stored(composure),
                conceptualContinuity = Stored(ccs),
                curiosityClosure = Stored(cci),
                overall = float.IsNaN(overall) ? 0f : Mathf.Round(overall),
                stars = PosterScoring.Stars(overall)
            };
            r.scores = s;
            return s;
        }

        public static bool IsAvailable(float score) => score >= 0f;

        static float Stored(float score) => float.IsNaN(score) ? Unavailable : Mathf.Round(score);

        /// <summary>Short label for the star level, used by the dashboard and editor tools.</summary>
        public static string Grade(float overall)
        {
            int stars = PosterScoring.Stars(overall);
            return "Level " + stars + " of 5";
        }

        public static string StarsText(int stars)
        {
            stars = Mathf.Clamp(stars, PosterScoring.MinStars, PosterScoring.MaxStars);
            return "Level " + stars + " of 5";
        }
    }
}
