using System;
using System.Globalization;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StageReadyVR.Feedback
{
    /// <summary>
    /// Adds two transcript-only AI score rows AFTER the five existing delivery bars.
    /// Clones the Composure row so scene and prefab layouts remain untouched.
    /// The original overall score and AI coaching text are never modified here.
    /// </summary>
    public sealed class TranscriptScoreBars : MonoBehaviour
    {
        private const float RowSpacing = 56f; // Matches DashboardBuilder's five-bar spacing.
        private static readonly string[] Names = { "Conceptual Continuity", "Curiosity Closure" };
        private readonly Image[] fills = new Image[2];
        private readonly TMP_Text[] scoreLabels = new TMP_Text[2];
        private bool initialized;
        private bool warned;

        /// <summary>Called when the existing dashboard opens at session end.</summary>
        public static void Prepare(DashboardPanel dashboard, Image[] existingFills)
        {
            if (dashboard == null) return;
            var display = dashboard.GetComponent<TranscriptScoreBars>();
            if (display == null) display = dashboard.gameObject.AddComponent<TranscriptScoreBars>();
            if (display.EnsureRows(existingFills)) display.Clear();
        }

        /// <summary>Called after the original AI coaching response arrives.</summary>
        public static void UpdateFromCoaching(DashboardPanel dashboard, string coachingSummary)
        {
            if (dashboard == null) return;
            var display = dashboard.GetComponent<TranscriptScoreBars>();
            if (display == null || !display.initialized) return;
            display.SetScore(0, ParseScore(coachingSummary, "CCS (Conceptual Continuity):"));
            display.SetScore(1, ParseScore(coachingSummary, "CCI (Curiosity Closure):"));
        }

        private bool EnsureRows(Image[] originalFills)
        {
            if (initialized) return true;
            if (originalFills == null || originalFills.Length < 5 || originalFills[4] == null)
                return Warn();

            // Composure / Track / Fill is the hierarchy produced by DashboardBuilder.
            Transform track = originalFills[4].transform.parent;
            Transform lastRow = track != null ? track.parent : null;
            RectTransform template = lastRow as RectTransform;
            if (template == null || template.Find("Label") == null ||
                template.Find("Score") == null || template.Find("Track/Fill") == null)
                return Warn();

            for (int i = 0; i < 2; i++)
            {
                // Use a copy of the real styled metric row; do not rebuild the dashboard.
                GameObject clone = Instantiate(template.gameObject, template.parent, false);
                clone.name = i == 0 ? "Bar_ConceptualContinuity" : "Bar_CuriosityClosure";
                RectTransform rect = clone.GetComponent<RectTransform>();
                rect.anchoredPosition = template.anchoredPosition + new Vector2(0f, -RowSpacing * (i + 1));
                rect.SetSiblingIndex(template.GetSiblingIndex() + i + 1);

                TMP_Text name = clone.transform.Find("Label").GetComponent<TMP_Text>();
                scoreLabels[i] = clone.transform.Find("Score").GetComponent<TMP_Text>();
                fills[i] = clone.transform.Find("Track/Fill").GetComponent<Image>();
                if (name == null || scoreLabels[i] == null || fills[i] == null)
                {
                    Destroy(clone);
                    return Warn();
                }
                name.text = Names[i];
                name.enableWordWrapping = false;
                scoreLabels[i].text = "N/A";
                fills[i].fillAmount = 0f;
                fills[i].color = new Color(0.55f, 0.60f, 0.66f, 0.7f);
            }
            initialized = true;
            return true;
        }

        private bool Warn()
        {
            if (!warned) Debug.LogWarning("[CCS/CCI] Could not locate the Composure score row; existing dashboard remains unchanged.");
            warned = true;
            return false;
        }

        private void Clear()
        {
            for (int i = 0; i < 2; i++) SetScore(i, null);
        }

        private void SetScore(int index, int? score)
        {
            if (index < 0 || index >= 2 || fills[index] == null || scoreLabels[index] == null) return;
            if (!score.HasValue)
            {
                scoreLabels[index].text = "N/A";
                fills[index].fillAmount = 0f;
                fills[index].color = new Color(0.55f, 0.60f, 0.66f, 0.7f);
                return;
            }
            int value = score.Value;
            scoreLabels[index].text = value.ToString(CultureInfo.InvariantCulture);
            fills[index].fillAmount = value / 100f;
            fills[index].color = value >= 70 ? new Color(0x26 / 255f, 0x92 / 255f, 0x44 / 255f) :
                                 value >= 40 ? new Color(1f, 0xCC / 255f, 0x33 / 255f) :
                                               new Color(0xF3 / 255f, 0x61 / 255f, 0x53 / 255f);
        }

        /// <summary>
        /// The backend deliberately adds validated metric lines to the beginning of
        /// CoachingFeedback.summary. Only parse that labeled header, never arbitrary
        /// transcript text or the AI's prose recommendations.
        /// </summary>
        private static int? ParseScore(string summary, string metricPrefix)
        {
            const string header = "TRANSCRIPT METRICS (AI estimates)";
            if (string.IsNullOrEmpty(summary) || !summary.StartsWith(header, StringComparison.Ordinal)) return null;
            string block = summary;
            int end = summary.IndexOf("\n\n", StringComparison.Ordinal);
            if (end >= 0) block = summary.Substring(0, end);
            // Require a dedicated score line after the marker; CCI N/A remains N/A.
            string pattern = @"(?m)^" + Regex.Escape(metricPrefix) + @"[ \t]*(?<n>\d{1,3})/100(?:[ \t]|$)";
            Match match = Regex.Match(block, pattern, RegexOptions.CultureInvariant);
            if (!match.Success) return null;
            if (!int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value)) return null;
            return value >= 0 && value <= 100 ? (int?)value : null;
        }
    }
}
