using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StageReadyVR.Import.Tests
{
    /// <summary>Checks that the menu flow is built and wired in the main menu scene, as MainMenuBuilder leaves it.</summary>
    public class MainMenuSceneTests
    {
        const string Rebuild = ", run StageReadyVR > Build Main Menu.";

        Scene scene;
        Transform canvas;
        MonoBehaviour loader;

        [SetUp]
        public void SetUp()
        {
            // additive keeps whatever scene the editor already has open
            scene = EditorSceneManager.OpenScene("Assets/MainMenu.unity", OpenSceneMode.Additive);
            canvas = scene.GetRootGameObjects().Select(g => g.transform).First(t => t.name == "Canvas");
            // the menu controller lives in Assembly-CSharp, which tests cannot reference, so it is found by name
            loader = canvas.GetComponents<MonoBehaviour>().FirstOrDefault(m => m != null && m.GetType().Name == "SceneLoader");
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.CloseScene(scene, true);
        }

        static void AssertCalls(Button button, UnityEngine.Object target, string method)
        {
            UnityEvent click = button.onClick;
            Assert.AreEqual(1, click.GetPersistentEventCount(), button.name + " should call exactly one method");
            Assert.AreSame(target, click.GetPersistentTarget(0), button.name);
            Assert.AreEqual(method, click.GetPersistentMethodName(0), button.name);
        }

        Button ButtonAt(string path)
        {
            Transform t = canvas.Find(path);
            Assert.IsNotNull(t, path + " is missing" + Rebuild);
            var b = t.GetComponent<Button>();
            Assert.IsNotNull(b, path + " is not a button");
            return b;
        }

        [Test]
        public void MenuControllerHasEveryReference()
        {
            Assert.IsNotNull(loader, "the Canvas has no SceneLoader" + Rebuild);
            var so = new SerializedObject(loader);
            foreach (string field in new[] { "homePanel", "venuePanel", "settingsPanel", "reviewPanel", "importScreen", "homeKeysText",
                         "settingsTitle", "durationText", "durationSlider", "audienceSizeText", "audienceSizeSlider", "reviewText", "reviewWarningText" })
                Assert.IsNotNull(so.FindProperty(field).objectReferenceValue, field + " is not assigned" + Rebuild);

            SerializedProperty types = so.FindProperty("audienceTypeButtons");
            Assert.AreEqual(3, types.arraySize);
            for (int i = 0; i < 3; i++) Assert.IsNotNull(types.GetArrayElementAtIndex(i).objectReferenceValue);
        }

        [Test]
        public void OnlyHomeStartsVisibleAndOldPanelsAreGone()
        {
            Assert.IsTrue(canvas.Find("HomePanel").gameObject.activeSelf);
            foreach (string hidden in new[] { "VenuePanel", "SettingsPanel", "ReviewPanel", "ImportPanel" })
                Assert.IsFalse(canvas.Find(hidden).gameObject.activeSelf, hidden + " should start hidden");
            foreach (string old in new[] { "EnvironmentPanel", "SessionSettingsPanel", "AudiencePanel" })
                Assert.IsNull(canvas.Find(old), old + " should have been removed" + Rebuild);
        }

        [Test]
        public void EveryMenuButtonIsWired()
        {
            AssertCalls(ButtonAt("HomePanel/StartButton"), loader, "ShowVenues");
            AssertCalls(ButtonAt("HomePanel/FilesButton"), loader, "OpenFilesFromHome");

            AssertCalls(ButtonAt("VenuePanel/ConferenceRoomButton"), loader, "SelectConferenceRoom");
            AssertCalls(ButtonAt("VenuePanel/UniversityClassroomButton"), loader, "SelectUniversityClassroom");
            AssertCalls(ButtonAt("VenuePanel/AuditoriumButton"), loader, "SelectAuditorium");
            AssertCalls(ButtonAt("VenuePanel/BackButton"), loader, "ShowHome");

            AssertCalls(ButtonAt("SettingsPanel/TwoMinutesButton"), loader, "SetTwoMinutes");
            AssertCalls(ButtonAt("SettingsPanel/FiveMinutesButton"), loader, "SetFiveMinutes");
            AssertCalls(ButtonAt("SettingsPanel/TenMinutesButton"), loader, "SetTenMinutes");
            AssertCalls(ButtonAt("SettingsPanel/SupportiveButton"), loader, "SelectSupportive");
            AssertCalls(ButtonAt("SettingsPanel/MixedButton"), loader, "SelectMixed");
            AssertCalls(ButtonAt("SettingsPanel/DistractingButton"), loader, "SelectDistracting");
            AssertCalls(ButtonAt("SettingsPanel/BackButton"), loader, "ShowVenues");
            AssertCalls(ButtonAt("SettingsPanel/NextButton"), loader, "ShowReview");

            AssertCalls(ButtonAt("ReviewPanel/BackButton"), loader, "ShowSettings");
            AssertCalls(ButtonAt("ReviewPanel/ChangeFilesButton"), loader, "OpenFilesFromReview");
            AssertCalls(ButtonAt("ReviewPanel/BeginButton"), loader, "BeginSession");
        }

        [Test]
        public void SlidersCoverTheAllowedRanges()
        {
            Slider size = canvas.Find("SettingsPanel/AudienceSizeSlider").GetComponent<Slider>();
            Assert.AreEqual(Session.VenueCatalog.MinAudience, size.minValue);
            Assert.AreEqual(Session.VenueCatalog.MaxAudience, size.maxValue);

            Slider duration = canvas.Find("SettingsPanel/DurationSlider").GetComponent<Slider>();
            Assert.AreEqual(Session.SessionSettings.MinDurationMinutes, duration.minValue);
            Assert.AreEqual(Session.SessionSettings.MaxDurationMinutes, duration.maxValue);
        }

        [Test]
        public void ImportPanelIsFullyWired()
        {
            Transform panel = canvas.Find("ImportPanel");
            Assert.IsNotNull(panel, "ImportPanel is missing" + Rebuild);
            Assert.IsNotNull(panel.GetComponent<ImportController>());
            var screen = panel.GetComponent<ImportScreen>();
            Assert.IsNotNull(screen);

            var so = new SerializedObject(screen);
            foreach (string field in new[] { "controller", "menuPanel", "instructionText", "urlText", "pinText", "statusText", "filesText",
                         "presentationText", "teleprompterText", "heldText", "paceText", "keysText", "deleteButton" })
                Assert.IsNotNull(so.FindProperty(field).objectReferenceValue, field + " is not assigned" + Rebuild);
            Assert.AreEqual("HomePanel", ((GameObject)so.FindProperty("menuPanel").objectReferenceValue).name);

            AssertCalls(ButtonAt("ImportPanel/PresentationPreviousButton"), screen, "PreviousPresentation");
            AssertCalls(ButtonAt("ImportPanel/PresentationNextButton"), screen, "NextPresentation");
            AssertCalls(ButtonAt("ImportPanel/TeleprompterPreviousButton"), screen, "PreviousTeleprompter");
            AssertCalls(ButtonAt("ImportPanel/TeleprompterNextButton"), screen, "NextTeleprompter");
            AssertCalls(ButtonAt("ImportPanel/HeldPreviousButton"), screen, "PreviousHeld");
            AssertCalls(ButtonAt("ImportPanel/HeldNextButton"), screen, "NextHeld");
            AssertCalls(ButtonAt("ImportPanel/TeleprompterPaceButton"), screen, "CycleTeleprompterPace");
            AssertCalls(ButtonAt("ImportPanel/PreviousFileButton"), screen, "SelectPreviousFile");
            AssertCalls(ButtonAt("ImportPanel/NextFileButton"), screen, "SelectNextFile");
            AssertCalls(ButtonAt("ImportPanel/DeleteFileButton"), screen, "DeleteSelectedFile");
            AssertCalls(ButtonAt("ImportPanel/BackButton"), screen, "Close");
        }

        [Test]
        public void MicrophonePermissionIsAskedInTheMenu()
        {
            Assert.IsTrue(canvas.GetComponents<MonoBehaviour>().Any(m => m != null && m.GetType().Name == "StartupPermissions"));
        }

        static string TextOf(SerializedObject so, string field)
        {
            return ((TMP_Text)so.FindProperty(field).objectReferenceValue).text;
        }

        // drives the real panel from the scene: start it, read what the user would see, upload, read again
        [Test]
        public void ScreenShowsAddressAndListsAnUploadedFile()
        {
            if (NetworkAddress.GetLanIPv4() == null) Assert.Ignore("No network address on this machine.");

            string dir = Path.Combine(Application.temporaryCachePath, "menu-test-" + Guid.NewGuid().ToString("N"));
            Transform panel = canvas.Find("ImportPanel");
            var screen = panel.GetComponent<ImportScreen>();
            var controller = panel.GetComponent<ImportController>();
            var so = new SerializedObject(screen);
            BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic;

            // keep test files out of the real app storage
            typeof(ImportController).GetField("store", any).SetValue(controller, new ImportStore(dir));

            try
            {
                screen.Open();
                typeof(ImportScreen).GetMethod("OnEnable", any).Invoke(screen, null);

                StringAssert.StartsWith("http://", TextOf(so, "urlText"));
                StringAssert.IsMatch("^PIN [0-9]{6}$", TextOf(so, "pinText"));
                Assert.AreEqual("No files imported yet.", TextOf(so, "filesText"));
                Assert.AreEqual("Teleprompter: none", TextOf(so, "teleprompterText"));

                using (var client = new HttpClient())
                {
                    var request = new HttpRequestMessage(HttpMethod.Post,
                        "http://127.0.0.1:" + new Uri(controller.Url).Port + "/upload?name=speech.txt&kind=script")
                    {
                        Content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("Hello everyone."))
                    };
                    request.Headers.Add("X-Import-Pin", controller.Pin);
                    Assert.IsTrue(client.SendAsync(request).GetAwaiter().GetResult().IsSuccessStatusCode);
                }

                // the server reports on a background thread and the controller raises it from Update
                typeof(ImportController).GetMethod("Update", any).Invoke(controller, null);

                Assert.AreEqual("Imported speech.txt.", TextOf(so, "statusText"));
                StringAssert.StartsWith("> speech.txt (script, txt,", TextOf(so, "filesText"));

                screen.NextTeleprompter();
                Assert.AreEqual("Teleprompter: speech.txt", TextOf(so, "teleprompterText"));

                screen.Close();
                Assert.IsFalse(controller.IsImporting);
                Assert.IsTrue(canvas.Find("HomePanel").gameObject.activeSelf);
            }
            finally
            {
                controller.EndImport();
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void MenuIsAtEyeLevel()
        {
            Transform rig = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true))
                .First(m => m != null && m.GetType().Name == "XROrigin").transform;
            Vector3[] corners = new Vector3[4];
            ((RectTransform)canvas).GetWorldCorners(corners);
            float centre = (corners[0].y + corners[1].y) * 0.5f;

            // floor tracking puts a standing adult's eyes about 1.65 m above the rig
            float eye = rig.position.y + 1.65f;
            Assert.That(eye - centre, Is.InRange(0f, 0.2f), "the menu is not straight ahead" + Rebuild);
        }
    }
}
