using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>Visual styles used by the flat medieval tower-defense interface.</summary>
public enum FlatButtonStyle
{
    Primary,
    Secondary,
    Ghost
}

/// <summary>
/// Runtime controller for a flat pill/card button. It owns the label and colour states so
/// dynamic screens (turret cards, shop buttons) can change style without touching the sprite.
/// </summary>
public class FlatButtonView : MonoBehaviour
{
    public Button button;
    public Text label;
    public Image background;

    public void SetLabel(string value)
    {
        if (label != null)
            label.text = value;
    }

    public void SetStyle(FlatButtonStyle style)
    {
        FlatUi.ApplyButtonStyle(this, style);
    }

    public void SetInteractable(bool interactable)
    {
        if (button != null)
            button.interactable = interactable;
    }
}

/// <summary>
/// Shared runtime UGUI factory for the flat green / grey interface. All screens are assembled
/// at runtime so the menu scenes and the battle HUD stay in one visual language.
/// </summary>
public static class FlatUi
{
    public static readonly Color Green = Hex("3F6B4F");
    public static readonly Color GreenDeep = Hex("294435");
    public static readonly Color GreenPanel = Hex("2D4B3A");
    public static readonly Color GreenDock = Hex("263F32");
    public static readonly Color Ink = Hex("F3F1EA");
    public static readonly Color InkSoft = Hex("CED9D0");
    public static readonly Color InkMuted = Hex("AFC1B3");
    public static readonly Color DarkInk = Hex("1E2520");
    public static readonly Color DarkSoft = Hex("35453A");
    public static readonly Color LightButton = Hex("A7ABA8");
    public static readonly Color LightButtonHi = Hex("BCC0BD");
    public static readonly Color LightButtonPressed = Hex("828783");
    public static readonly Color DarkButton = Hex("66766E");
    public static readonly Color DarkButtonHi = Hex("7B8C82");
    public static readonly Color DarkButtonPressed = Hex("52635A");
    public static readonly Color DisabledButton = Hex("596860");
    public static readonly Color Gold = Hex("E4CD8B");
    public static readonly Color Dim = new Color(0.055f, 0.1f, 0.075f, 0.8f);

    private static Font cachedFont;
    private static Sprite cachedRoundedSprite;

    public static Font Font
    {
        get
        {
            if (cachedFont == null)
                cachedFont = Resources.Load<Font>("Fonts/NotoSansSC-Bold");
            if (cachedFont == null)
            {
                Font[] loaded = Resources.FindObjectsOfTypeAll<Font>();
                for (int i = 0; i < loaded.Length; i++)
                {
                    if (loaded[i] != null && loaded[i].name.Contains("NotoSansSC"))
                    {
                        cachedFont = loaded[i];
                        break;
                    }
                }
            }
            if (cachedFont == null)
                throw new InvalidOperationException("NotoSansSC-Bold font is missing from Resources/Fonts.");
            return cachedFont;
        }
    }

    public static Sprite RoundedSprite
    {
        get
        {
            if (cachedRoundedSprite == null)
                cachedRoundedSprite = Resources.Load<Sprite>("UI/flat_round_rect");
            if (cachedRoundedSprite == null)
                cachedRoundedSprite = CreateRoundedSprite();
            return cachedRoundedSprite;
        }
    }

    public static void EnsureEventSystem()
    {
        if (EventSystem.current != null)
            return;
        if (FindAnyEventSystem() != null)
            return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    private static EventSystem FindAnyEventSystem()
    {
        EventSystem[] systems = Resources.FindObjectsOfTypeAll<EventSystem>();
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] != null && systems[i].gameObject.scene.IsValid() && systems[i].gameObject.activeInHierarchy)
                return systems[i];
        }
        return null;
    }

    public static Canvas CreateCanvas(string name, int sortingOrder)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.layer = 5; // Built-in UI layer, so render-texture captures and camera canvases include it.
        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.pixelPerfect = false;
        canvas.sortingOrder = sortingOrder;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        scaler.referencePixelsPerUnit = 100f;
        return canvas;
    }

    public static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent != null ? parent.gameObject.layer : 5;
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    public static RectTransform Stretch(string name, Transform parent)
    {
        RectTransform rect = CreateRect(name, parent);
        StretchFull(rect);
        return rect;
    }

    public static void StretchFull(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Vector2.zero;
        rect.localScale = Vector3.one;
    }

    public static void PlaceCenter(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        rect.localScale = Vector3.one;
    }

    public static void PlaceTopLeft(RectTransform rect, float x, float y, Vector2 size)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = size;
        rect.localScale = Vector3.one;
    }

    public static void PlaceTopRight(RectTransform rect, float x, float y, Vector2 size)
    {
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-x, -y);
        rect.sizeDelta = size;
        rect.localScale = Vector3.one;
    }

    public static void PlaceBottomLeft(RectTransform rect, float x, float y, Vector2 size)
    {
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 0f);
        rect.pivot = new Vector2(0f, 0f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = size;
        rect.localScale = Vector3.one;
    }

    public static Image CreateImage(Transform parent, string name, Color color, bool rounded = false, bool raycast = false)
    {
        RectTransform rect = CreateRect(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        if (rounded)
        {
            image.sprite = RoundedSprite;
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.pixelsPerUnitMultiplier = 1f;
        }
        return image;
    }

    public static Image CreateSurface(Transform parent, string name, Vector2 position, Vector2 size, Color color, bool raycast = true)
    {
        Image image = CreateImage(parent, name, color, true, raycast);
        PlaceCenter(image.rectTransform, position, size);
        return image;
    }

    public static Image CreateFullDim(Transform parent, string name, Color? color = null)
    {
        RectTransform rect = Stretch(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color ?? Dim;
        image.sprite = null;
        image.raycastTarget = true;
        return image;
    }

    public static Text CreateText(
        Transform parent,
        string name,
        string content,
        int fontSize,
        Color color,
        TextAnchor alignment = TextAnchor.MiddleCenter,
        Vector2 position = default(Vector2),
        Vector2 size = default(Vector2),
        bool wrap = false,
        float lineSpacing = 1f)
    {
        RectTransform rect = CreateRect(name, parent);
        PlaceCenter(rect, position, size == default(Vector2) ? new Vector2(100f, 40f) : size);
        return ConfigureText(rect, content, fontSize, color, alignment, wrap, lineSpacing);
    }

    public static Text ConfigureText(
        RectTransform rect,
        string content,
        int fontSize,
        Color color,
        TextAnchor alignment = TextAnchor.MiddleCenter,
        bool wrap = false,
        float lineSpacing = 1f)
    {
        Text text = rect.gameObject.AddComponent<Text>();
        text.text = content;
        text.font = Font;
        text.fontSize = fontSize;
        text.fontStyle = FontStyle.Normal;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        text.supportRichText = false;
        text.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.lineSpacing = lineSpacing;
        return text;
    }

    public static FlatButtonView CreateButton(
        Transform parent,
        string name,
        string label,
        Vector2 position,
        Vector2 size,
        int fontSize,
        FlatButtonStyle style,
        Action onClick,
        TextAnchor alignment = TextAnchor.MiddleCenter,
        bool withSound = true)
    {
        RectTransform rect = CreateRect(name, parent);
        PlaceCenter(rect, position, size);

        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = RoundedSprite;
        image.type = Image.Type.Sliced;
        image.fillCenter = true;
        image.color = Color.white;
        image.raycastTarget = true;
        image.pixelsPerUnitMultiplier = 1f;

        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = ColorsForStyle(style);
        button.interactable = true;

        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.Automatic;
        button.navigation = navigation;

        RectTransform labelRect = CreateRect("Label", rect);
        labelRect.anchorMin = new Vector2(0.05f, 0f);
        labelRect.anchorMax = new Vector2(0.95f, 1f);
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;
        Text text = ConfigureText(labelRect, label, fontSize, style == FlatButtonStyle.Primary ? DarkInk : Ink, alignment);
        text.rectTransform.anchoredPosition = Vector2.zero;

        FlatButtonView view = rect.gameObject.AddComponent<FlatButtonView>();
        view.button = button;
        view.label = text;
        view.background = image;
        ApplyButtonStyle(view, style);

        if (onClick != null)
            button.onClick.AddListener(() => onClick());
        if (withSound)
            rect.gameObject.AddComponent<UiSoundTrigger>();

        return view;
    }

    public static Slider CreateSlider(
        Transform parent,
        string name,
        Vector2 position,
        Vector2 size,
        float min,
        float max,
        float value,
        UnityAction<float> onChanged)
    {
        RectTransform root = CreateRect(name, parent);
        PlaceCenter(root, position, size);

        Image bg = CreateImage(root, "Background", Hex("5D7266"), true, true);
        RectTransform bgRect = bg.rectTransform;
        bgRect.anchorMin = new Vector2(0f, 0.5f);
        bgRect.anchorMax = new Vector2(1f, 0.5f);
        bgRect.pivot = new Vector2(0.5f, 0.5f);
        bgRect.offsetMin = new Vector2(0f, -10f);
        bgRect.offsetMax = new Vector2(0f, 10f);

        RectTransform fillArea = CreateRect("Fill Area", root);
        fillArea.anchorMin = new Vector2(0f, 0.5f);
        fillArea.anchorMax = new Vector2(1f, 0.5f);
        fillArea.offsetMin = new Vector2(4f, -6f);
        fillArea.offsetMax = new Vector2(-4f, 6f);

        Image fill = CreateImage(fillArea, "Fill", InkSoft, true, false);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.offsetMin = new Vector2(0f, 0f);
        fill.rectTransform.offsetMax = new Vector2(0f, 0f);

        RectTransform handleArea = CreateRect("Handle Slide Area", root);
        handleArea.anchorMin = new Vector2(0f, 0f);
        handleArea.anchorMax = new Vector2(1f, 1f);
        handleArea.offsetMin = new Vector2(14f, 0f);
        handleArea.offsetMax = new Vector2(-14f, 0f);

        Image handle = CreateImage(handleArea, "Handle", Ink, true, true);
        handle.rectTransform.anchorMin = new Vector2(0f, 0f);
        handle.rectTransform.anchorMax = new Vector2(0f, 1f);
        handle.rectTransform.sizeDelta = new Vector2(32f, 0f);

        Slider slider = root.gameObject.AddComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = slider.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = Hex("E1E5DF");
        colors.pressedColor = Hex("BEC8BE");
        colors.selectedColor = Color.white;
        colors.disabledColor = Hex("6A766D");
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.06f;
        slider.colors = colors;
        slider.navigation = new Navigation { mode = Navigation.Mode.None };
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = false;
        slider.value = Mathf.Clamp(value, min, max);
        if (onChanged != null)
            slider.onValueChanged.AddListener(onChanged);
        root.gameObject.AddComponent<UiSoundTrigger>().playHover = false;
        return slider;
    }

    public static ColorBlock ColorsForStyle(FlatButtonStyle style)
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        switch (style)
        {
            case FlatButtonStyle.Primary:
                colors.normalColor = LightButton;
                colors.highlightedColor = LightButtonHi;
                colors.pressedColor = LightButtonPressed;
                colors.selectedColor = LightButton;
                colors.disabledColor = Hex("6E7D75");
                colors.colorMultiplier = 1f;
                break;
            case FlatButtonStyle.Ghost:
                colors.normalColor = new Color(1f, 1f, 1f, 0f);
                colors.highlightedColor = new Color(1f, 1f, 1f, 0.09f);
                colors.pressedColor = new Color(1f, 1f, 1f, 0.16f);
                colors.selectedColor = new Color(1f, 1f, 1f, 0f);
                colors.disabledColor = new Color(1f, 1f, 1f, 0f);
                colors.colorMultiplier = 1f;
                break;
            default:
                colors.normalColor = DarkButton;
                colors.highlightedColor = DarkButtonHi;
                colors.pressedColor = DarkButtonPressed;
                colors.selectedColor = DarkButton;
                colors.disabledColor = DisabledButton;
                colors.colorMultiplier = 1f;
                break;
        }
        colors.fadeDuration = 0.08f;
        return colors;
    }

    public static void ApplyButtonStyle(FlatButtonView view, FlatButtonStyle style)
    {
        if (view == null || view.button == null)
            return;
        view.button.colors = ColorsForStyle(style);
        if (view.label != null)
            view.label.color = style == FlatButtonStyle.Primary ? DarkInk : Ink;
    }

    private static Sprite CreateRoundedSprite()
    {
        const int size = 80;
        const float radius = 28f;
        const float border = 30f;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "FlatRoundedSprite";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = Mathf.Abs(x + 0.5f - size * 0.5f);
                float py = Mathf.Abs(y + 0.5f - size * 0.5f);
                float qx = Mathf.Max(px - (size * 0.5f - radius), 0f);
                float qy = Mathf.Max(py - (size * 0.5f - radius), 0f);
                float signedDistance = Mathf.Sqrt(qx * qx + qy * qy) - radius;
                float alpha = Mathf.Clamp01(0.5f - signedDistance);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        texture.SetPixels(pixels);
        texture.Apply();
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        sprite.name = "FlatRoundedSprite";
        return sprite;
    }

    public static Color Hex(string hex)
    {
        Color color;
        if (!ColorUtility.TryParseHtmlString("#" + hex, out color))
            throw new ArgumentException("Invalid colour: " + hex);
        return color;
    }
}

/// <summary>A tiny flat hover/click sound feedback trigger. No assets are required.</summary>
public class UiSoundTrigger : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
{
    public bool playHover = true;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!playHover)
            return;
        Selectable selectable = GetComponent<Selectable>();
        if (selectable != null && !selectable.interactable)
            return;
        UiSoundPlayer.PlayHover();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left)
            return;
        Selectable selectable = GetComponent<Selectable>();
        if (selectable != null && !selectable.interactable)
            return;
        UiSoundPlayer.PlayClick();
    }
}

/// <summary>Lazily generated soft UI ticks so volume settings have an immediate audible effect.</summary>
public class UiSoundPlayer : MonoBehaviour
{
    private static UiSoundPlayer instance;
    private AudioSource source;
    private AudioClip clickClip;
    private AudioClip hoverClip;

    public static void PlayClick()
    {
        EnsureInstance();
        if (instance != null)
            instance.Play(instance.clickClip, 0.42f);
    }

    public static void PlayHover()
    {
        EnsureInstance();
        if (instance != null)
            instance.Play(instance.hoverClip, 0.16f);
    }

    private static void EnsureInstance()
    {
        if (instance != null)
            return;
        GameObject go = new GameObject("UiSoundPlayer");
        instance = go.AddComponent<UiSoundPlayer>();
    }

    private void Awake()
    {
        if (instance == null)
            instance = this;
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.ignoreListenerPause = true;
        clickClip = BuildClip("UiClick", 520f, 0.075f, 36f);
        hoverClip = BuildClip("UiHover", 720f, 0.035f, 60f);
    }

    private static AudioClip BuildClip(string clipName, float frequency, float duration, float decay)
    {
        const int sampleRate = 44100;
        int samples = Mathf.Max(1, Mathf.RoundToInt(sampleRate * duration));
        float[] data = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sampleRate;
            float envelope = Mathf.Exp(-t * decay) * Mathf.Clamp01(1f - t / duration);
            data[i] = Mathf.Sin(2f * Mathf.PI * frequency * t * (1f - 0.18f * t / duration)) * envelope;
        }
        AudioClip clip = AudioClip.Create(clipName, samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void Play(AudioClip clip, float volume)
    {
        if (source != null && clip != null)
            source.PlayOneShot(clip, volume);
    }
}
