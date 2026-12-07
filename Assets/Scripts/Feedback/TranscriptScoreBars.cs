using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StageReadyVR.Feedback
{
    /// <summary>
    /// Adds the two transcript score rows (ccs and cci) after the five delivery bars
    /// by cloning the composure row, so scene and prefab layouts stay untouched.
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

        /// <summary>
        /// Shows the ccs and cci rows. A score below zero reads N/A, or an ellipsis while
        /// the language model is still rating the transcript.
        /// </summary>
        public static void Show(DashboardPanel dashboard, float continuity, float curiosity, bool pending)
        {
            if (dashboard == null) return;
            var display = dashboard.GetComponent<TranscriptScoreBars>();
            if (display == null || !display.initialized) return;
            display.SetScore(0, continuity >= 0f ? (int?)Mathf.RoundToInt(continuity) : null, pending);
            display.SetScore(1, curiosity >= 0f ? (int?)Mathf.RoundToInt(curiosity) : null, pending);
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
            for (int i = 0; i < 2; i++) SetScore(i, null, false);
        }

        private void SetScore(int index, int? score, bool pending)
        {
            if (index < 0 || index >= 2 || fills[index] == null || scoreLabels[index] == null) return;
            if (!score.HasValue)
            {
                scoreLabels[index].text = pending ? "..." : "N/A";
                fills[index].fillAmount = 0f;
                fills[index].color = new Color(0.55f, 0.60f, 0.66f, 0.7f);
                return;
            }
            int value = score.Value;
            scoreLabels[index].text = value.ToString(CultureInfo.InvariantCulture);
            fills[index].fillAmount = value / 100f;
            fills[index].color = DashboardPanel.ScoreColor(value);
        }
    }
}
