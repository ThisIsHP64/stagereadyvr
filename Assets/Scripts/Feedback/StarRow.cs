using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace StageReadyVR.Feedback
{
    /// <summary>
    /// Draws the 1 to 5 star level under the dashboard's grade label. The star shape
    /// is generated once at runtime, so the dashboard prefab needs no new art and no
    /// rebuild to show it.
    /// </summary>
    public static class StarRow
    {
        const string RowName = "StarRow";
        const int StarCount = 5;
        const float StarSize = 34f;
        const float StarGap = 6f;
        const int TextureSize = 64;

        static readonly Color Lit = new Color(1f, 0.8f, 0.2f, 1f);     // amber, the dashboard mid tier colour
        static readonly Color Unlit = new Color(0.23f, 0.31f, 0.40f, 1f);

        static Sprite starSprite;

        public static void Show(Component host, TMP_Text gradeLabel, int stars)
        {
            if (host == null || gradeLabel == null) return;
            RectTransform label = gradeLabel.rectTransform;
            RectTransform row = label.parent.Find(RowName) as RectTransform;
            if (row == null) row = Build(label);

            for (int i = 0; i < row.childCount && i < StarCount; i++)
            {
                var img = row.GetChild(i).GetComponent<Image>();
                if (img != null) img.color = i < stars ? Lit : Unlit;
            }
        }

        static RectTransform Build(RectTransform label)
        {
            var go = new GameObject(RowName, typeof(RectTransform));
            go.layer = label.gameObject.layer;
            var row = (RectTransform)go.transform;
            row.SetParent(label.parent, false);
            row.anchorMin = label.anchorMin;
            row.anchorMax = label.anchorMax;
            row.pivot = label.pivot;
            row.sizeDelta = new Vector2(StarCount * (StarSize + StarGap), StarSize);
            row.anchoredPosition = label.anchoredPosition + new Vector2(0f, -label.sizeDelta.y - 4f);

            Sprite sprite = StarSprite();
            for (int i = 0; i < StarCount; i++)
            {
                var star = new GameObject("Star" + (i + 1), typeof(RectTransform), typeof(Image));
                star.layer = go.layer;
                var rt = (RectTransform)star.transform;
                rt.SetParent(row, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.sizeDelta = new Vector2(StarSize, StarSize);
                rt.anchoredPosition = new Vector2(i * (StarSize + StarGap), 0f);
                var img = star.GetComponent<Image>();
                img.sprite = sprite;
                img.raycastTarget = false;
            }
            return row;
        }

        static Sprite StarSprite()
        {
            if (starSprite != null) return starSprite;

            var tex = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[TextureSize * TextureSize];
            Vector2[] points = StarPoints(TextureSize * 0.5f, TextureSize * 0.48f, TextureSize * 0.2f);

            // 2x2 supersampling keeps the edges smooth at headset distance
            for (int y = 0; y < TextureSize; y++)
            for (int x = 0; x < TextureSize; x++)
            {
                int inside = 0;
                for (int sy = 0; sy < 2; sy++)
                for (int sx = 0; sx < 2; sx++)
                    if (Contains(points, new Vector2(x + 0.25f + sx * 0.5f, y + 0.25f + sy * 0.5f))) inside++;
                pixels[y * TextureSize + x] = new Color32(255, 255, 255, (byte)(inside * 255 / 4));
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            starSprite = Sprite.Create(tex, new Rect(0, 0, TextureSize, TextureSize), new Vector2(0.5f, 0.5f));
            return starSprite;
        }

        static Vector2[] StarPoints(float center, float outer, float inner)
        {
            var pts = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float angle = Mathf.PI / 2f + i * Mathf.PI / 5f;
                float r = i % 2 == 0 ? outer : inner;
                pts[i] = new Vector2(center + r * Mathf.Cos(angle), center + r * Mathf.Sin(angle));
            }
            return pts;
        }

        // even odd ray casting point in polygon test
        static bool Contains(Vector2[] poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            }
            return inside;
        }
    }
}
