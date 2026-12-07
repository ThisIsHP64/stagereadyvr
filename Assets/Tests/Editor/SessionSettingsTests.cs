using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StageReadyVR.Session;
using UnityEngine;

namespace StageReadyVR.Import.Tests
{
    public class SessionSettingsTests
    {
        SessionSettings settings;

        [SetUp]
        public void SetUp()
        {
            settings = new SessionSettings(new MemorySettingsStore());
        }

        [Test]
        public void VenuesHaveTheAgreedCapacities()
        {
            Assert.AreEqual(10, VenueCatalog.ConferenceRoom.MaxAudience);
            Assert.AreEqual(25, VenueCatalog.UniversityClassroom.MaxAudience);
            Assert.AreEqual(40, VenueCatalog.Auditorium.MaxAudience);
            Assert.AreEqual(5, VenueCatalog.MinAudience);
            foreach (Venue v in VenueCatalog.All)
            {
                Assert.LessOrEqual(v.MaxAudience, VenueCatalog.MaxAudience);
                Assert.That(v.DefaultAudience, Is.InRange(VenueCatalog.MinAudience, v.MaxAudience));
            }
        }

        [Test]
        public void EveryVenueSceneIsInTheBuild()
        {
            var enabled = UnityEditor.EditorBuildSettings.scenes.Where(s => s.enabled)
                .Select(s => System.IO.Path.GetFileNameWithoutExtension(s.path)).ToList();
            Assert.AreEqual("MainMenu", enabled.FirstOrDefault(), "the menu must be the first scene");
            foreach (Venue v in VenueCatalog.All) CollectionAssert.Contains(enabled, v.SceneName);
        }

        [Test]
        public void UnknownOrMissingVenueFallsBackToTheConferenceRoom()
        {
            Assert.AreSame(VenueCatalog.ConferenceRoom, settings.Venue);
            var store = new MemorySettingsStore();
            store.SetString(SessionSettings.VenueKey, "../../evil");
            Assert.AreSame(VenueCatalog.ConferenceRoom, new SessionSettings(store).Venue);
        }

        [TestCase(1, 5)]
        [TestCase(5, 5)]
        [TestCase(8, 8)]
        [TestCase(10, 10)]
        [TestCase(11, 10)]
        [TestCase(40, 10)]
        public void AudienceSizeIsClampedToTheConferenceRoom(int requested, int expected)
        {
            settings.Venue = VenueCatalog.ConferenceRoom;
            settings.AudienceSize = requested;
            Assert.AreEqual(expected, settings.AudienceSize);
        }

        [Test]
        public void SizeChosenForALargeRoomIsLimitedInASmallOne()
        {
            settings.Venue = VenueCatalog.Auditorium;
            settings.AudienceSize = 40;
            settings.Venue = VenueCatalog.ConferenceRoom;
            Assert.AreEqual(10, settings.AudienceSize);
            Assert.AreEqual(40, settings.AudienceSizeFor(VenueCatalog.Auditorium));
            Assert.AreEqual(25, settings.AudienceSizeFor(VenueCatalog.UniversityClassroom));
        }

        [Test]
        public void SizeDefaultsToTheVenueDefaultUntilChosen()
        {
            settings.Venue = VenueCatalog.UniversityClassroom;
            Assert.AreEqual(VenueCatalog.UniversityClassroom.DefaultAudience, settings.AudienceSize);
        }

        [Test]
        public void DurationAndModeAreValidated()
        {
            Assert.AreEqual(5, settings.DurationMinutes);
            settings.DurationMinutes = 0;
            Assert.AreEqual(1, settings.DurationMinutes);
            settings.DurationMinutes = 99;
            Assert.AreEqual(10, settings.DurationMinutes);
            settings.DurationMinutes = 10;
            Assert.AreEqual(10, settings.DurationMinutes);
            settings.DurationMinutes = 11;
            Assert.AreEqual(10, settings.DurationMinutes, "sessions are capped at 10 minutes");

            var store = new MemorySettingsStore();
            store.SetInt(SessionSettings.AudienceModeKey, 7);
            Assert.AreEqual(AudienceChoice.Supportive, new SessionSettings(store).AudienceMode);
            settings.AudienceMode = AudienceChoice.Distracting;
            Assert.AreEqual(AudienceChoice.Distracting, settings.AudienceMode);
        }

        [Test]
        public void PlannerFillsTheFrontAndSpreadsOut()
        {
            var distances = Enumerable.Range(0, 40).Select(i => (float)i).ToList();
            List<int> five = AudiencePlanner.ChooseSeats(distances, 5);
            Assert.AreEqual(5, five.Count);
            Assert.AreEqual(0, five[0], "the nearest seat is always used");
            Assert.AreEqual(5, five.Distinct().Count());
            Assert.Less(five.Max(), 8, "a small audience stays near the front");
            Assert.Greater(five.Max(), 4, "but is not packed into the first seats");

            CollectionAssert.AreEquivalent(Enumerable.Range(0, 40), AudiencePlanner.ChooseSeats(distances, 40));
            Assert.AreEqual(40, AudiencePlanner.ChooseSeats(distances, 99).Count);
            Assert.IsEmpty(AudiencePlanner.ChooseSeats(distances, 0));
            Assert.IsEmpty(AudiencePlanner.ChooseSeats(new List<float>(), 5));
        }

        [Test]
        public void PlannerIsDeterministic()
        {
            var distances = new List<float> { 3f, 1f, 2f, 1f, 5f, 4f, 9f, 7f };
            CollectionAssert.AreEqual(AudiencePlanner.ChooseSeats(distances, 4), AudiencePlanner.ChooseSeats(distances, 4));
        }

        [Test]
        public void SpawnPutsTheHeadOnTheTargetFacingItsForward()
        {
            // the user stands half a metre right of and turned away from the rig centre
            Vector3 rigPos = new Vector3(2f, 0f, 3f);
            Quaternion rigRot = Quaternion.Euler(0, 90, 0);
            Vector3 headLocal = new Vector3(0.5f, 1.6f, 0.2f);
            Quaternion headLocalRot = Quaternion.Euler(10, 40, 0);
            Vector3 headPos = rigPos + rigRot * headLocal;
            Vector3 headFwd = rigRot * headLocalRot * Vector3.forward;

            // the target marks the floor of a raised stage
            Vector3 target = new Vector3(-1f, 0.7f, 7f);
            Vector3 targetFwd = new Vector3(0f, 0f, -1f);

            SpawnMath.AlignRig(rigPos, rigRot, headPos, headFwd, target, targetFwd, out Vector3 newPos, out Quaternion newRot);

            Vector3 newHead = newPos + newRot * headLocal;
            Vector3 newFwd = newRot * headLocalRot * Vector3.forward;
            Assert.AreEqual(target.x, newHead.x, 1e-3f);
            Assert.AreEqual(target.z, newHead.z, 1e-3f);
            Assert.AreEqual(target.y, newPos.y, 1e-3f, "the rig base stands on the target floor");
            Assert.AreEqual(target.y + headLocal.y, newHead.y, 1e-3f, "the eyes keep the tracked height above that floor");
            Assert.IsTrue(SpawnMath.TryYaw(newFwd, out float yaw));
            Assert.AreEqual(0f, Mathf.DeltaAngle(yaw, 180f), 0.05f);
            Assert.AreEqual(0f, newRot.eulerAngles.x, 1e-3f, "the rig stays upright");
        }
    }
}
