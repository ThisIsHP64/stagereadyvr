using System;
using System.Collections.Generic;
using UnityEngine;

namespace StageReadyVR.Scoring
{
    /// <summary>
    /// The delivery scores exactly as the project poster defines them, as pure
    /// functions so each rule can be unit tested. Every score is 0 to 100.
    /// CCS and CCI are not computed here: the language model rates them from the
    /// transcript, and they only join the overall score.
    /// </summary>
    public static class PosterScoring
    {
        // pace: 100 inside 120 to 160 wpm, falling linearly to 0 at 80 and at 200
        public const float IdealWpmLow = 120f;
        public const float IdealWpmHigh = 160f;
        public const float ZeroWpmLow = 80f;
        public const float ZeroWpmHigh = 200f;

        // uneven pacing costs up to 20 points, reached at this spread of the 10 second wpm
        public const float MaxUnevenPenalty = 20f;
        public const float UnevenWpmStdForMaxPenalty = 40f;

        // filler control: 10 points per filler per 100 words
        public const float PointsPerFillerPer100Words = 10f;

        // audience facing: the head counts as facing when it points within this angle of a listener
        public const float FacingThresholdDegrees = 30f;

        // volume: rms dbfs of the headset mic while speaking; the band is where normal
        // projected speech lands on the pico 4 mic, and the score fades out over the falloff
        public const float SpeechGateDb = -50f;
        public const float TargetDbLow = -28f;
        public const float TargetDbHigh = -12f;
        public const float LevelFalloffDb = 12f;
        public const float LevelPoints = 70f;
        public const float SteadyPoints = 30f;
        public const float SteadyStdDbForZero = 10f;

        // composure: mean head turning speed; calm delivery with natural glances stays under
        // the baseline, and the score reaches 0 at four times it
        public const float CalmHeadSpeedDegPerSec = 20f;
        public const float ZeroComposureMultiple = 4f;

        public const int MinStars = 1;
        public const int MaxStars = 5;

        public static float PaceBand(float wpm)
        {
            if (float.IsNaN(wpm) || wpm <= ZeroWpmLow || wpm >= ZeroWpmHigh) return 0f;
            if (wpm < IdealWpmLow) return 100f * (wpm - ZeroWpmLow) / (IdealWpmLow - ZeroWpmLow);
            if (wpm > IdealWpmHigh) return 100f * (ZeroWpmHigh - wpm) / (ZeroWpmHigh - IdealWpmHigh);
            return 100f;
        }

        public static float UnevenPacePenalty(float wpmStdDev)
        {
            if (float.IsNaN(wpmStdDev) || wpmStdDev <= 0f) return 0f;
            return MaxUnevenPenalty * Mathf.Clamp01(wpmStdDev / UnevenWpmStdForMaxPenalty);
        }

        public static float Pace(float averageWpm, float wpmStdDev)
        {
            return Mathf.Max(0f, PaceBand(averageWpm) - UnevenPacePenalty(wpmStdDev));
        }

        /// <summary>Fillers per 100 words, 10 points each. With no words there is nothing to judge, so it reads as NaN.</summary>
        public static float FillerControl(int fillerCount, int totalWords)
        {
            if (totalWords <= 0) return float.NaN;
            float per100 = 100f * Mathf.Max(0, fillerCount) / totalWords;
            return Mathf.Max(0f, 100f - PointsPerFillerPer100Words * per100);
        }

        /// <summary>Percent of samples spent facing the audience; NaN without samples.</summary>
        public static float AudienceFacing(int facingSamples, int totalSamples)
        {
            if (totalSamples <= 0) return float.NaN;
            return 100f * Mathf.Clamp01((float)facingSamples / totalSamples);
        }

        /// <summary>Smallest angle between where the head points and the direction to any listener; 180 without listeners.</summary>
        public static float AngleToNearestListener(Vector3 headPosition, Vector3 headForward, IReadOnlyList<Vector3> listeners)
        {
            float best = 180f;
            if (listeners == null || headForward.sqrMagnitude < 1e-6f) return best;
            foreach (Vector3 listener in listeners)
            {
                Vector3 to = listener - headPosition;
                if (to.sqrMagnitude < 1e-6f) continue;
                float angle = Vector3.Angle(headForward, to);
                if (angle < best) best = angle;
            }
            return best;
        }

        public static bool IsFacing(Vector3 headPosition, Vector3 headForward, IReadOnlyList<Vector3> listeners)
        {
            return AngleToNearestListener(headPosition, headForward, listeners) <= FacingThresholdDegrees;
        }

        /// <summary>Up to 70 points for the average level sitting in the target band.</summary>
        public static float VolumeLevelPoints(float averageDb)
        {
            if (float.IsNaN(averageDb)) return 0f;
            float off = averageDb < TargetDbLow ? TargetDbLow - averageDb
                      : averageDb > TargetDbHigh ? averageDb - TargetDbHigh
                      : 0f;
            return LevelPoints * (1f - Mathf.Clamp01(off / LevelFalloffDb));
        }

        /// <summary>Up to 30 points for a steady level, lost as the spread of speaking loudness grows.</summary>
        public static float VolumeSteadyPoints(float stdDevDb)
        {
            if (float.IsNaN(stdDevDb)) return 0f;
            return SteadyPoints * (1f - Mathf.Clamp01(stdDevDb / SteadyStdDbForZero));
        }

        public static float Volume(float averageDb, float stdDevDb)
        {
            return VolumeLevelPoints(averageDb) + VolumeSteadyPoints(stdDevDb);
        }

        /// <summary>Mean and spread of the readings above the speech gate; NaN when nobody spoke.</summary>
        public static void SpeakingLevel(IReadOnlyList<float> samplesDb, out float mean, out float stdDev)
        {
            mean = stdDev = float.NaN;
            if (samplesDb == null) return;

            double sum = 0, sumSq = 0;
            int n = 0;
            foreach (float db in samplesDb)
            {
                if (float.IsNaN(db) || db <= SpeechGateDb) continue;
                sum += db;
                sumSq += (double)db * db;
                n++;
            }
            if (n == 0) return;

            mean = (float)(sum / n);
            stdDev = (float)Math.Sqrt(Math.Max(0, sumSq / n - (sum / n) * (sum / n)));
        }

        public static float Composure(float meanHeadSpeedDegPerSec)
        {
            if (float.IsNaN(meanHeadSpeedDegPerSec)) return float.NaN;
            if (meanHeadSpeedDegPerSec <= CalmHeadSpeedDegPerSec) return 100f;
            float range = CalmHeadSpeedDegPerSec * (ZeroComposureMultiple - 1f);
            return 100f * (1f - Mathf.Clamp01((meanHeadSpeedDegPerSec - CalmHeadSpeedDegPerSec) / range));
        }

        /// <summary>
        /// Average head turning speed in degrees per second. Rotations are compared as
        /// quaternions, so turning through the 180 degree heading never reads as a jump.
        /// </summary>
        public static float MeanAngularSpeed(IReadOnlyList<Quaternion> rotations, IReadOnlyList<float> times)
        {
            if (rotations == null || times == null || rotations.Count < 2 || rotations.Count != times.Count) return float.NaN;

            double turned = 0;
            float elapsed = times[times.Count - 1] - times[0];
            if (elapsed <= 0f) return float.NaN;

            for (int i = 1; i < rotations.Count; i++)
                turned += Quaternion.Angle(rotations[i - 1], rotations[i]);
            return (float)(turned / elapsed);
        }

        /// <summary>
        /// The weighted mean of the scores that exist. A missing score (NaN) drops out
        /// and its weight is shared by the rest, so an unavailable measurement never
        /// counts as a zero. NaN when no score exists.
        /// </summary>
        public static float Overall(IReadOnlyList<WeightedScore> scores)
        {
            if (scores == null) return float.NaN;
            double sum = 0, weight = 0;
            foreach (WeightedScore s in scores)
            {
                if (float.IsNaN(s.Score) || s.Weight <= 0f) continue;
                sum += Mathf.Clamp(s.Score, 0f, 100f) * s.Weight;
                weight += s.Weight;
            }
            return weight > 0 ? (float)(sum / weight) : float.NaN;
        }

        /// <summary>Bands of 20: below 20 is one star, 80 and above is five.</summary>
        public static int Stars(float overall)
        {
            if (float.IsNaN(overall)) return MinStars;
            return Mathf.Clamp(Mathf.FloorToInt(overall / 20f) + 1, MinStars, MaxStars);
        }
    }

    public readonly struct WeightedScore
    {
        public WeightedScore(float score, float weight)
        {
            Score = score;
            Weight = weight;
        }

        public float Score { get; }
        public float Weight { get; }
    }
}
