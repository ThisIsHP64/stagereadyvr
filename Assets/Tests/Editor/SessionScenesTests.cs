using System.IO;
using System.Linq;
using NUnit.Framework;
using StageReadyVR.Notes;
using StageReadyVR.Presentation;
using StageReadyVR.Session;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StageReadyVR.Import.Tests
{
    /// <summary>
    /// Checks the saved session scenes, so a builder that was not re-run or a stale
    /// component shows up here rather than on the headset.
    /// </summary>
    public class SessionScenesTests
    {
        // the old teleprompter prototype, replaced by the speaker notes
        const string RemovedPrototypeGuid = "9fb23e2a30b3a4f66be434d0eed52eee";

        static readonly string[] SessionScenes =
        {
            "Assets/Conference Room 01_V2/Conference Room 01_V2.unity",
            "Assets/Lecture hall_Auditorium/Auditorium.unity",
            "Assets/Nimikko_UniversityClassroom/Scenes/UniversityClassroom.unity"
        };

        string previousScene;

        [SetUp]
        public void SetUp()
        {
            previousScene = EditorSceneManager.GetActiveScene().path;
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(previousScene) && File.Exists(previousScene))
                EditorSceneManager.OpenScene(previousScene, OpenSceneMode.Single);
            else
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TestCaseSource(nameof(SessionScenes))]
        public void SpeakerNotesAreWiredToTheSessionManager(string path)
        {
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

            // the session manager lives in Assembly-CSharp, which tests cannot reference, so it is found by name
            MonoBehaviour session = Object.FindObjectsOfType<MonoBehaviour>(true)
                .FirstOrDefault(m => m != null && m.GetType().Name == "SessionManager");
            Assert.IsNotNull(session, path + " has no SessionManager.");

            var so = new SerializedObject(session);
            var held = so.FindProperty("heldNotes").objectReferenceValue as HeldNotes;
            var prompter = so.FindProperty("teleprompter").objectReferenceValue as Teleprompter;
            Assert.IsNotNull(held, "heldNotes is not assigned, run StageReadyVR > Add Speaker Notes To Session Scenes.");
            Assert.IsNotNull(prompter, "teleprompter is not assigned, run StageReadyVR > Add Speaker Notes To Session Scenes.");
            Assert.AreSame(held.gameObject, prompter.gameObject);

            Component input = held.GetComponents<MonoBehaviour>().FirstOrDefault(m => m != null && m.GetType().Name == "NotesInput");
            Assert.IsNotNull(input, "the notes have no stick input");

            Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(session.gameObject),
                "the SessionManager object still carries a removed script");
        }

        [TestCaseSource(nameof(SessionScenes))]
        public void OldPrototypeIsNotReferenced(string path)
        {
            StringAssert.DoesNotContain(RemovedPrototypeGuid, File.ReadAllText(path));
        }

        [TestCaseSource(nameof(SessionScenes))]
        public void SpeakerSpawnIsConfigured(string path)
        {
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            SpeakerSpawn[] spawns = Object.FindObjectsOfType<SpeakerSpawn>(true);
            Assert.AreEqual(1, spawns.Length, path + " should have one SpeakerSpawn, run StageReadyVR > Build Session Scenes.");

            var so = new SerializedObject(spawns[0]);
            Assert.IsNotNull(so.FindProperty("rig").objectReferenceValue, "the spawn has no rig");
            Assert.IsNotNull(so.FindProperty("head").objectReferenceValue, "the spawn has no head");
            Assert.Less(Mathf.Abs(spawns[0].transform.up.y - 1f), 1e-3f, "the spawn must stand upright");
        }

        [TestCaseSource(nameof(SessionScenes))]
        public void AudienceCanReachTheVenueMaximum(string path)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Venue venue = VenueCatalog.ForScene(scene.name);
            Assert.IsNotNull(venue, scene.name + " is not in the venue catalog");

            MonoBehaviour populator = Object.FindObjectsOfType<MonoBehaviour>(true)
                .FirstOrDefault(m => m != null && m.GetType().Name == "AudiencePopulator");
            Assert.IsNotNull(populator, path + " has no AudiencePopulator, run StageReadyVR > Build Session Scenes.");

            var so = new SerializedObject(populator);
            Assert.IsNotNull(so.FindProperty("speakerPoint").objectReferenceValue, "the populator has no speaker point");

            var seater = so.FindProperty("seater").objectReferenceValue as MonoBehaviour;
            if (seater != null)
            {
                // a seater fills real chairs, so it needs at least as many as the venue allows
                var chairs = new SerializedObject(seater).FindProperty("chairParent").objectReferenceValue as Transform;
                Assert.IsNotNull(chairs, "the seater has no chair parent");
                int seats = chairs.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith("Chair_01"));
                Assert.GreaterOrEqual(seats, venue.MaxAudience);
                return;
            }

            int placed = Object.FindObjectsOfType<Transform>(true).Count(t => t.CompareTag("AudienceNPC"));
            var extra = so.FindProperty("extraSeats").objectReferenceValue as Transform;
            int anchors = extra != null ? extra.childCount : 0;
            Assert.GreaterOrEqual(placed + anchors, venue.MaxAudience,
                $"{placed} listeners and {anchors} extra seats cannot seat {venue.MaxAudience}");
        }

        [TestCaseSource(nameof(SessionScenes))]
        public void HeadsetPerformanceSettingsAreApplied(string path)
        {
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            const string rebuild = ", run StageReadyVR > Build Session Scenes.";

            MonoBehaviour manager = Object.FindObjectsOfType<MonoBehaviour>(true)
                .FirstOrDefault(m => m != null && m.GetType().Name == "AudienceManager");
            Assert.IsNotNull(manager, path + " has no AudienceManager");
            Assert.IsNotNull(new SerializedObject(manager).FindProperty("meshLibrary").objectReferenceValue,
                "the audience has no light mesh library" + rebuild);

            foreach (Teleprompter prompter in Object.FindObjectsOfType<Teleprompter>(true))
                Assert.AreEqual(40f, new SerializedObject(prompter).FindProperty("fontSize").floatValue, 0.01f,
                    "teleprompter text is not 40 mm" + rebuild);

            MonoBehaviour[] pico = Object.FindObjectsOfType<MonoBehaviour>(true)
                .Where(m => m != null && m.GetType().FullName == "Unity.XR.PXR.PXR_Manager").ToArray();
            Assert.IsNotEmpty(pico, path + " has no PXR_Manager");
            foreach (MonoBehaviour m in pico)
                Assert.GreaterOrEqual(new SerializedObject(m).FindProperty("foveationLevel").intValue, 0,
                    "foveated rendering is off in the scene" + rebuild);
        }

        const string Rebuild = ", run StageReadyVR > Build Session Scenes.";

        // eye height of a standing adult, as the scene builder assumes
        const float EyeHeight = 1.65f;

        // the venue models carry almost no colliders; the scene is reopened after each test, so these are never saved
        static void AddMeshColliders(Transform ignore)
        {
            foreach (MeshRenderer r in Object.FindObjectsOfType<MeshRenderer>())
            {
                var f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null || r.GetComponent<Collider>() != null) continue;
                if (r.transform.IsChildOf(ignore) || r.transform.root.CompareTag("AudienceNPC")) continue;
                r.gameObject.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
            }
            Physics.SyncTransforms();
        }

        static SpeakerSpawn OpenSpawn(string path, out Transform rig)
        {
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            SpeakerSpawn spawn = Object.FindObjectsOfType<SpeakerSpawn>(true).Single();
            rig = (Transform)new SerializedObject(spawn).FindProperty("rig").objectReferenceValue;
            AddMeshColliders(rig);
            return spawn;
        }

        [TestCaseSource(nameof(SessionScenes))]
        public void SpeakerStartsOnTheFloor(string path)
        {
            SpeakerSpawn spawn = OpenSpawn(path, out Transform rig);
            Vector3 spot = spawn.transform.position;

            // floor tracking puts the eyes the user's real height above the rig, so the rig must stand on the floor
            Assert.AreEqual(spot.y, rig.position.y, 0.01f, "the rig is not at floor height" + Rebuild);
            Assert.IsTrue(Physics.Raycast(spot + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 5f), "nothing under the speaker");
            Assert.AreEqual(spot.y, floor.point.y, 0.02f, "the speaking spot is not on the floor" + Rebuild);
            if (Physics.Raycast(spot + Vector3.up * 0.3f, Vector3.up, out RaycastHit ceiling, 20f))
                Assert.Greater(ceiling.point.y - spot.y, EyeHeight + 0.3f, "a standing speaker's head reaches the ceiling");
        }

        [TestCaseSource(nameof(SessionScenes))]
        public void SlideScreenHangsInsideTheRoom(string path)
        {
            SpeakerSpawn spawn = OpenSpawn(path, out _);
            var screen = Object.FindObjectsOfType<ProjectionScreen>(true).Single();
            var so = new SerializedObject(screen);
            var anchor = so.FindProperty("anchor").objectReferenceValue as Transform;
            float height = so.FindProperty("maxSlideHeight").floatValue + 2f * so.FindProperty("bezel").floatValue;

            Vector3 eye = spawn.transform.position + Vector3.up * EyeHeight;
            Pose pose = anchor != null
                ? new Pose(anchor.position, anchor.rotation)
                : ScreenPlacement.Behind(eye, spawn.transform.forward, so.FindProperty("distanceBehind").floatValue,
                    so.FindProperty("heightAboveHead").floatValue);

            Vector3 toScreen = pose.position - eye;
            bool blocked = Physics.Raycast(eye, toScreen.normalized, out RaycastHit wall, toScreen.magnitude);
            Assert.IsFalse(blocked, "the screen is behind " + (blocked ? wall.collider.name : "") + Rebuild);

            float top = pose.position.y + height * 0.5f;
            if (Physics.Raycast(pose.position, Vector3.up, out RaycastHit ceiling, 20f))
                Assert.Less(top, ceiling.point.y, "the screen goes through the ceiling" + Rebuild);
            Assert.Greater(pose.position.y - height * 0.5f, spawn.transform.position.y, "the screen goes into the floor");
        }
    }
}
