using System.Collections.Generic;
using NUnit.Framework;
using StageReadyVR.Scoring;
using UnityEngine;

namespace StageReadyVR.Import.Tests
{
    /// <summary>Each poster rule at its edges, so a tweak to a constant shows up here.</summary>
    public class PosterScoringTests
    {
        const float Eps = 0.01f;

        [TestCase(120f, 100f)]
        [TestCase(140f, 100f)]
        [TestCase(160f, 100f)]
        [TestCase(80f, 0f)]
        [TestCase(200f, 0f)]
        [TestCase(60f, 0f)]
        [TestCase(240f, 0f)]
        [TestCase(100f, 50f)]
        [TestCase(180f, 50f)]
        [TestCase(110f, 75f)]
        public void PaceBandIsFullInsideAndLinearToZeroAt80And200(float wpm, float expected)
        {
            Assert.AreEqual(expected, PosterScoring.PaceBand(wpm), Eps);
        }

        [Test]
        public void UnevenPacingCostsAtMostTwentyPoints()
        {
            Assert.AreEqual(0f, PosterScoring.UnevenPacePenalty(0f), Eps);
            Assert.AreEqual(10f, PosterScoring.UnevenPacePenalty(20f), Eps);
            Assert.AreEqual(20f, PosterScoring.UnevenPacePenalty(40f), Eps);
            Assert.AreEqual(20f, PosterScoring.UnevenPacePenalty(400f), Eps);
            Assert.AreEqual(80f, PosterScoring.Pace(140f, 80f), Eps);
            Assert.AreEqual(0f, PosterScoring.Pace(85f, 40f), Eps, "never below zero");
        }

        [TestCase(0, 100, 100f)]
        [TestCase(1, 100, 90f)]
        [TestCase(3, 200, 85f)]
        [TestCase(10, 100, 0f)]
        [TestCase(25, 100, 0f)]
        public void FillerControlLosesTenPointsPerFillerPerHundredWords(int fillers, int words, float expected)
        {
            Assert.AreEqual(expected, PosterScoring.FillerControl(fillers, words), Eps);
        }

        [Test]
        public void FillerControlWithoutWordsIsUnavailable()
        {
            Assert.IsNaN(PosterScoring.FillerControl(0, 0));
        }

        [Test]
        public void FacingIsWithinThirtyDegreesOfTheNearestListener()
        {
            var listeners = new List<Vector3> { new Vector3(0f, 1.2f, 5f), new Vector3(4f, 1.2f, 5f) };
            Vector3 head = new Vector3(0f, 1.6f, 0f);

            Assert.IsTrue(PosterScoring.IsFacing(head, Vector3.forward, listeners));
            // 35 degrees right of straight ahead, but close to the listener on the right
            Assert.IsTrue(PosterScoring.IsFacing(head, Quaternion.Euler(0, 35, 0) * Vector3.forward, listeners));
            Assert.IsFalse(PosterScoring.IsFacing(head, Quaternion.Euler(0, -45, 0) * Vector3.forward, listeners));
            Assert.IsFalse(PosterScoring.IsFacing(head, Vector3.back, listeners));
            Assert.IsFalse(PosterScoring.IsFacing(head, Vector3.forward, new List<Vector3>()));
        }

        [Test]
        public void AudienceFacingIsAPercentOfSamples()
        {
            Assert.AreEqual(75f, PosterScoring.AudienceFacing(3, 4), Eps);
            Assert.IsNaN(PosterScoring.AudienceFacing(0, 0));
        }

        [Test]
        public void VolumeIsSeventyForLevelAndThirtyForSteadiness()
        {
            Assert.AreEqual(100f, PosterScoring.Volume(-20f, 0f), Eps);
            Assert.AreEqual(70f, PosterScoring.VolumeLevelPoints(-12f), Eps);
            Assert.AreEqual(35f, PosterScoring.VolumeLevelPoints(-34f), Eps, "6 dB under the band is half the level points");
            Assert.AreEqual(0f, PosterScoring.VolumeLevelPoints(-45f), Eps);
            Assert.AreEqual(15f, PosterScoring.VolumeSteadyPoints(5f), Eps);
            Assert.AreEqual(0f, PosterScoring.VolumeSteadyPoints(12f), Eps);
        }

        [Test]
        public void SpeakingLevelIgnoresSilence()
        {
            PosterScoring.SpeakingLevel(new List<float> { -80f, -70f, -20f, -24f, -60f }, out float mean, out float std);
            Assert.AreEqual(-22f, mean, Eps);
            Assert.AreEqual(2f, std, Eps);

            PosterScoring.SpeakingLevel(new List<float> { -80f }, out mean, out std);
            Assert.IsNaN(mean);
        }

        [TestCase(0f, 100f)]
        [TestCase(20f, 100f)]
        [TestCase(50f, 50f)]
        [TestCase(80f, 0f)]
        [TestCase(200f, 0f)]
        public void ComposureDropsAboveTheCalmBaseline(float speed, float expected)
        {
            Assert.AreEqual(expected, PosterScoring.Composure(speed), Eps);
        }

        [Test]
        public void HeadSpeedHandlesTurningThroughTheBackOfTheCircle()
        {
            var rotations = new List<Quaternion> { Quaternion.Euler(0, 175, 0), Quaternion.Euler(0, -175, 0) };
            var times = new List<float> { 0f, 1f };
            Assert.AreEqual(10f, PosterScoring.MeanAngularSpeed(rotations, times), 0.1f);
            Assert.IsNaN(PosterScoring.MeanAngularSpeed(new List<Quaternion> { Quaternion.identity }, new List<float> { 0f }));
        }

        [Test]
        public void OverallSkipsMissingScoresAndReweights()
        {
            float overall = PosterScoring.Overall(new[]
            {
                new WeightedScore(80f, 0.5f),
                new WeightedScore(float.NaN, 0.25f),
                new WeightedScore(40f, 0.25f)
            });
            Assert.AreEqual(66.67f, overall, 0.05f);
            Assert.IsNaN(PosterScoring.Overall(new[] { new WeightedScore(float.NaN, 1f) }));
        }

        [TestCase(0f, 1)]
        [TestCase(19.9f, 1)]
        [TestCase(20f, 2)]
        [TestCase(59f, 3)]
        [TestCase(79.9f, 4)]
        [TestCase(80f, 5)]
        [TestCase(100f, 5)]
        public void StarsAreBandsOfTwenty(float overall, int stars)
        {
            Assert.AreEqual(stars, PosterScoring.Stars(overall));
        }
    }
}
