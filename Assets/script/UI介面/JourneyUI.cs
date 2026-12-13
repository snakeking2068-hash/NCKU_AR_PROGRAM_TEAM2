using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

/// <summary>Small, portrait UI elements. All coordinates use a 720 x 1280 canvas.</summary>
public static class JourneyUI
{
    private static Font font;
    public static Color Ink => new Color(0.17f, 0.19f, 0.16f);
    public static Color Paper => new Color(0.95f, 0.93f, 0.86f, 0.97f);
    private static Font Font
    {
        get
        {
            if (font == null) font = Resources.Load<Font>("JourneyUI/NotoSansCJKtc-Regular");
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font;
        }
    }
    public static Canvas Canvas(string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
        Configure(canvas);
        if (Object.FindFirstObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        return canvas;
    }
    public static void Configure(Canvas canvas)
    {
        var scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(720, 1280); scaler.matchWidthOrHeight = 0.5f;
    }
    public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f); rect.anchoredPosition = position; rect.sizeDelta = size;
        return rect;
    }
    public static Image Panel(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size, Color color)
    {
        var image = Rect(parent, name, anchor, position, size).gameObject.AddComponent<Image>(); image.color = color;
        return image;
    }
    public static Text Label(Transform parent, string value, Vector2 anchor, Vector2 position, Vector2 size, int fontSize = 26)
    {
        var text = Rect(parent, "Text", anchor, position, size).gameObject.AddComponent<Text>();
        text.text = value; text.font = Font; text.fontSize = fontSize; text.color = Ink;
        text.alignment = TextAnchor.MiddleCenter; text.supportRichText = false; text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
        return text;
    }
    public static Button Button(Transform parent, string value, Vector2 anchor, Vector2 position, Vector2 size, UnityAction action)
    {
        var image = Panel(parent, value, anchor, position, size, new Color(0.79f, 0.71f, 0.47f));
        var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image;
        var label = Label(image.transform, value, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(16, 8), 26);
        button.onClick.AddListener(action);
        return button;
    }
    public static Image FullScreen(Transform parent)
    {
        var panel = Panel(parent, "Overlay", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.13f, 0.16f, 0.14f, 0.88f));
        var rect = panel.rectTransform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        return panel;
    }
}
