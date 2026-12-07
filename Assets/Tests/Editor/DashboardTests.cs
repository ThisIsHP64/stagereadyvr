using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace StageReadyVR.Import.Tests
{
    /// <summary>
    /// The coaching pane must draw on the headset and say why coaching is missing.
    /// The dashboard lives in Assembly-CSharp, so it is reached by reflection.
    /// </summary>
    public class DashboardTests
    {
        const string PrefabPath = "Assets/prefabs_custom_screeens/FeedbackDashboard.prefab";

        [Test]
        public void CoachingPaneClipsWithoutTheStencilBuffer()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, PrefabPath + " is missing");

            ScrollRect scroll = prefab.GetComponentsInChildren<ScrollRect>(true).FirstOrDefault(s => s.name == "CoachingScroll");
            Assert.IsNotNull(scroll, "the dashboard has no CoachingScroll");
            Assert.IsNull(scroll.GetComponent<Mask>(), "a stencil mask hides the coaching text on the headset, run StageReadyVR > Upgrade Feedback Dashboard");
            Assert.IsNotNull(scroll.GetComponent<RectMask2D>(), "the coaching text is not clipped to its pane");
        }

        static string FailureText(string error)
        {
            Type panel = Type.GetType("StageReadyVR.Feedback.DashboardPanel, Assembly-CSharp");
            Type feedback = Type.GetType("StageReadyVR.Coaching.CoachingFeedback, Assembly-CSharp");
            Assert.IsNotNull(panel, "DashboardPanel not found");
            Assert.IsNotNull(feedback, "CoachingFeedback not found");

            object fb = Activator.CreateInstance(feedback);
            feedback.GetField("ok").SetValue(fb, false);
            feedback.GetField("error").SetValue(fb, error);
            MethodInfo text = panel.GetMethod("CoachingFailureText", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(text, "CoachingFailureText not found");
            return (string)text.Invoke(null, new[] { fb });
        }

        [Test]
        public void FailureShowsTheReason()
        {
            string shown = FailureText("No transcript was captured, so AI coaching was skipped.");
            StringAssert.StartsWith("Personalized feedback unavailable right now.", shown);
            StringAssert.Contains("No transcript was captured", shown);
        }

        [Test]
        public void FailureWithoutAReasonStaysGeneric()
        {
            Assert.AreEqual("Personalized feedback unavailable right now.", FailureText(null));
            Assert.AreEqual("Personalized feedback unavailable right now.", FailureText("   "));
        }

        [Test]
        public void FailureReasonCannotRestyleTheDashboardAndIsCapped()
        {
            string shown = FailureText("<color=red>bad</color> " + new string('x', 1000));
            StringAssert.DoesNotContain("<color", shown);
            Assert.Less(shown.Length, 320);
        }
    }
}
