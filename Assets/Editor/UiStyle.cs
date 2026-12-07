#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The one source of the StageReadyVR menu look: dark slate panels with rounded
/// corners and bright blue corner arcs. Every editor builder creates its ui through
/// these helpers so the feedback dashboard and all menus stay visually identical.
/// </summary>
public static class UiStyle
{
    // palette: https://coolors.co/2e4057-a1b5ce-ffcc33-269244-f36153-fff8f0
    public static readonly Color Bg = Hex(0x2E, 0x40, 0x57, 0.98f);
    public static readonly Color Card = Hex(0x26, 0x38, 0x4D, 1f);
    public static readonly Color Track = Hex(0x3A, 0x4E, 0x66, 1f);
    public static readonly Color Accent = Hex(0x26, 0x92, 0x44, 1f);
    public static readonly Color AccentDim = Hex(0x26, 0x92, 0x44, 0.25f);
    public static readonly Color CornerBlue = Hex(0x61, 0x9B, 0xFF, 1f);
    public static readonly Color Amber = Hex(0xFF, 0xCC, 0x33, 1f);
    public static readonly Color Warn = Hex(0xF3, 0x61, 0x53, 1f);
    public static readonly Color TextHi = Hex(0xFF, 0xF8, 0xF0, 1f);
    public static readonly Color TextLo = Hex(0xA1, 0xB5, 0xCE, 1f);
    public static readonly Color ButtonBorder = Hex(0xD6, 0xDE, 0xE8, 1f);
    public static readonly Color ButtonHover = new Color(0.20f, 0.23f, 0.29f, 1f);
    public static readonly Color Dim = Hex(0x1A, 0x24, 0x31, 1f);

    public const string RoundedPanelSpritePath = "Assets/prefabs_custom_screeens/FeedbackDashboardRounded.png";
    public const string CornerArcSpritePath = "Assets/prefabs_custom_screeens/FeedbackDashboardCornerArc.png";

    // liberation sans sdf, the font the rest of the menus already use
    const string MenuFontGuid = "8f586378b4e144a9851e7b34d9b748ee";

    public static Color Hex(int r, int g, int b, float a) => new Color(r / 255f, g / 255f, b / 255f, a);

    public static TMP_FontAsset Font()
    {
        string path = AssetDatabase.GUIDToAssetPath(MenuFontGuid);
        TMP_FontAsset font = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        return font != null ? font : TMP_Settings.defaultFontAsset;
    }

    public static Sprite RoundedPanelSprite() => LoadRequired(RoundedPanelSpritePath);
    public static Sprite CornerArcSprite() => LoadRequired(CornerArcSpritePath);

    static Sprite LoadRequired(string path)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) throw new System.InvalidOperationException("Missing ui sprite at " + path);
        return sprite;
    }

    /// <summary>Gives a panel the dark rounded background and the four blue corner arcs.</summary>
    public static void ApplyPanelLook(Image background, float cornerSize = 144f, float cornerInset = 48f)
    {
        background.sprite = RoundedPanelSprite();
        background.type = Image.Type.Sliced;
        background.color = Bg;

        var rt = (RectTransform)background.transform;
        Sprite arc = CornerArcSprite();
        AddCorner(rt, new Vector2(cornerInset, -cornerInset), new Vector2(0, 1), new Vector3(1, 1, 1), arc, cornerSize);
        AddCorner(rt, new Vector2(-cornerInset, -cornerInset), new Vector2(1, 1), new Vector3(-1, 1, 1), arc, cornerSize);
        AddCorner(rt, new Vector2(cornerInset, cornerInset), new Vector2(0, 0), new Vector3(1, -1, 1), arc, cornerSize);
        AddCorner(rt, new Vector2(-cornerInset, cornerInset), new Vector2(1, 0), new Vector3(-1, -1, 1), arc, cornerSize);
    }

    public static void AddCorner(RectTransform parent, Vector2 anchoredPos, Vector2 anchor, Vector3 scale, Sprite sprite, float size)
    {
        RectTransform rt = AddImage(parent, "CornerArc", CornerBlue, out Image img);
        img.raycastTarget = false;
        img.sprite = sprite;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = anchoredPos;
        rt.localScale = scale;
    }

    public static RectTransform AddRect(RectTransform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static RectTransform AddImage(RectTransform parent, string name, Color color, out Image img)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        img = go.GetComponent<Image>();
        img.color = color;
        return (RectTransform)go.transform;
    }

    public static RectTransform AddText(RectTransform parent, string name, string text, float size, Color color, FontStyles style, out TMP_Text t)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.fontStyle = style;
        tmp.enableWordWrapping = true;
        tmp.raycastTarget = false;
        tmp.font = Font();
        t = tmp;
        return (RectTransform)go.transform;
    }

    /// <summary>A centered text block at a position relative to the parent's center.</summary>
    public static TMP_Text Label(RectTransform parent, string name, string text, float size, Color color, FontStyles style,
        float x, float y, float width, float height, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        RectTransform rt = AddText(parent, name, text, size, color, style, out TMP_Text t);
        Place(rt, x, y, width, height);
        t.alignment = align;
        return t;
    }

    /// <summary>A rounded, outlined dark button whose label is a child named Label.</summary>
    public static Button AddButton(RectTransform parent, string name, string label, float x, float y, float width, float height = 64f, float fontSize = 26f)
    {
        // a white graphic lets the button colours below show exactly, so runtime highlights read true
        RectTransform rt = AddImage(parent, name, Color.white, out Image img);
        Rounded(img);
        Place(rt, x, y, width, height);

        var outline = img.gameObject.AddComponent<Outline>();
        outline.effectColor = ButtonBorder;
        outline.effectDistance = new Vector2(3f, 3f);
        outline.useGraphicAlpha = false;

        var button = img.gameObject.AddComponent<Button>();
        button.targetGraphic = img;
        ColorBlock colors = button.colors;
        colors.normalColor = Card;
        colors.highlightedColor = ButtonHover;
        colors.selectedColor = Card;
        colors.pressedColor = Accent;
        colors.disabledColor = new Color(Card.r, Card.g, Card.b, 0.4f);
        button.colors = colors;

        RectTransform labelRt = AddText(rt, "Label", label, fontSize, TextHi, FontStyles.Bold, out TMP_Text text);
        Stretch(labelRt);
        labelRt.offsetMin = new Vector2(10f, 0f);
        labelRt.offsetMax = new Vector2(-10f, 0f);
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 14f;
        text.fontSizeMax = fontSize;
        return button;
    }

    /// <summary>A horizontal slider styled with the track and accent colours.</summary>
    public static Slider AddSlider(RectTransform parent, string name, float x, float y, float width, float min, float max, float value)
    {
        RectTransform root = AddRect(parent, name);
        Place(root, x, y, width, 40f);
        var slider = root.gameObject.AddComponent<Slider>();

        RectTransform bg = AddImage(root, "Background", Track, out Image bgImg);
        Rounded(bgImg);
        bg.anchorMin = new Vector2(0f, 0.3f);
        bg.anchorMax = new Vector2(1f, 0.7f);
        bg.offsetMin = bg.offsetMax = Vector2.zero;

        RectTransform fillArea = AddRect(root, "Fill Area");
        fillArea.anchorMin = new Vector2(0f, 0.3f);
        fillArea.anchorMax = new Vector2(1f, 0.7f);
        fillArea.offsetMin = new Vector2(8f, 0f);
        fillArea.offsetMax = new Vector2(-8f, 0f);
        RectTransform fill = AddImage(fillArea, "Fill", CornerBlue, out Image fillImg);
        Rounded(fillImg);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = new Vector2(-8f, 0f);
        fill.offsetMax = new Vector2(8f, 0f);

        RectTransform handleArea = AddRect(root, "Handle Slide Area");
        Stretch(handleArea);
        handleArea.offsetMin = new Vector2(16f, 0f);
        handleArea.offsetMax = new Vector2(-16f, 0f);
        RectTransform handle = AddImage(handleArea, "Handle", TextHi, out Image handleImg);
        handleImg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        handle.anchorMin = handle.anchorMax = new Vector2(0f, 0.5f);
        handle.sizeDelta = new Vector2(36f, 36f);

        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImg;
        slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        slider.wholeNumbers = true;
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = value;
        return slider;
    }

    public static void Place(RectTransform rt, float x, float y, float width, float height)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(width, height);
    }

    public static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    public static void Rounded(Image img)
    {
        var s = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        if (s != null) { img.sprite = s; img.type = UnityEngine.UI.Image.Type.Sliced; }
    }
}
#endif
