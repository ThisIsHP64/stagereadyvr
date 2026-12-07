using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace StageReadyVR.Import.Tests
{
    /// <summary>
    /// Listeners are pinned to their seats with root motion off, so any clip that raises
    /// the hips to standing height pushes the body up through the chair.
    /// </summary>
    public class AudienceAnimationTests
    {
        const string ControllerPath = "Assets/state_animations/AudienceStateMachine.controller";

        // seated clips keep the humanoid root below about 0.72; standing ones reach 0.9 or more
        const float SeatedRootHeightLimit = 0.8f;

        static AnimatorStateMachine Machine()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            Assert.IsNotNull(controller, ControllerPath);
            return controller.layers[0].stateMachine;
        }

        static float MaxRootHeight(AnimationClip clip)
        {
            var binding = AnimationUtility.GetCurveBindings(clip).FirstOrDefault(b => b.propertyName == "RootT.y");
            Assert.IsNotNull(binding.propertyName, clip.name + " is not a humanoid clip");
            return AnimationUtility.GetEditorCurve(clip, binding).keys.Max(k => k.value);
        }

        [Test]
        public void EveryAudienceAnimationKeepsTheListenerSeated()
        {
            foreach (var child in Machine().states)
            {
                var clip = child.state.motion as AnimationClip;
                Assert.IsNotNull(clip, child.state.name + " has no clip");
                Assert.Less(MaxRootHeight(clip), SeatedRootHeightLimit,
                    child.state.name + " (" + AssetDatabase.GetAssetPath(clip) + ") stands up");
            }
        }

        static bool Passes(AnimatorCondition c, float score)
        {
            switch (c.mode)
            {
                case AnimatorConditionMode.If: return c.parameter == "SessionEnded";
                case AnimatorConditionMode.Greater: return c.parameter == "PerformanceScore" && score > c.threshold;
                case AnimatorConditionMode.Less: return c.parameter == "PerformanceScore" && score < c.threshold;
                default: return false;
            }
        }

        [Test]
        public void EveryFinalScoreGetsExactlyOneSteadyReaction()
        {
            var reactions = Machine().anyStateTransitions;
            Assert.IsTrue(reactions.All(t => !t.canTransitionToSelf), "a reaction would restart itself every frame");

            // two matching reactions would hand the listener back and forth between them
            for (int overall = 0; overall <= 100; overall++)
            {
                float score = overall / 100f;
                int matches = reactions.Count(t => t.conditions.All(c => Passes(c, score)));
                Assert.AreEqual(1, matches, "score " + overall);
            }
        }

        [Test]
        public void HighScoresGetTheBiggestApplause()
        {
            var reactions = Machine().anyStateTransitions;
            var high = reactions.Single(t => t.conditions.All(c => Passes(c, 0.92f)));
            var low = reactions.Single(t => t.conditions.All(c => Passes(c, 0.2f)));
            Assert.AreEqual("SittingClapHandsHigh", high.destinationState.name);
            Assert.AreEqual("SittingAngry", low.destinationState.name);
        }
    }
}
