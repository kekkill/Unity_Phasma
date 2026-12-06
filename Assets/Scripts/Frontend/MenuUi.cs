using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Presentation helpers only; these controls do not own mission or inventory state.
public static class MenuUi
{
    internal static readonly Color TextColor = new Color(0.92f, 0.88f, 0.79f);
    internal static readonly Color Ink = new Color(0.16f, 0.14f, 0.12f);
    internal static readonly Color Brass = new Color(0.68f, 0.53f, 0.32f);
    internal static readonly Color Rust = new Color(0.37f, 0.17f, 0.15f);
    private static readonly Color Steel = new Color(0.16f, 0.19f, 0.17f);
    private static readonly Color Dark = new Color(0.075f, 0.086f, 0.075f);
    private static Font Font => Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    internal static Font NotebookFont => Resources.Load<Font>("DispatchUI/PTSerif-Regular") ?? Font;
    internal static Texture Paper => Resources.Load<Texture>("DispatchUI/NotebookPaper");
    internal static Texture Cover => Resources.Load<Texture>("DispatchUI/DispatchCover");
    public static GameObject Create(Transform owner, string title, out RectTransform content, out CanvasGroup controls, bool dispatchOverlay = false)
        => Create(owner, title, out content, out controls, out _, dispatchOverlay, false);

    internal static GameObject Create(Transform owner, string title, out RectTransform content, out CanvasGroup controls,
        out RectTransform toolbar, bool dispatchOverlay, bool notebook, Camera pageCamera = null)
    {
        EnsureEventSystem();
        var root = new GameObject(title, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        root.transform.SetParent(owner, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = pageCamera == null ? RenderMode.ScreenSpaceOverlay : RenderMode.WorldSpace;
        canvas.worldCamera = pageCamera;
        canvas.sortingOrder = notebook ? 190 : 200;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.matchWidthOrHeight = 0.5f;
        controls = root.GetComponent<CanvasGroup>();
        RectTransform safe = Rect(root.transform, "Safe area");
        if (pageCamera == null)
        {
            Image background = Image(root.transform, "Background", new Color(0.026f, 0.031f, 0.028f, dispatchOverlay ? 0.75f : 0.98f));
            background.transform.SetAsFirstSibling();
            Stretch(background.rectTransform);
            if (!dispatchOverlay) PutTexture(background.transform, Cover, new Color(0.45f, 0.48f, 0.43f));
            safe.gameObject.AddComponent<MenuSafeArea>();
        }
        else Stretch(safe);
        RectTransform frame = Rect(safe, "Panel");
        float margin = Screen.width >= Screen.height * 1.5f ? (notebook ? 0.08f : 0.15f) : 0.035f;
        frame.anchorMin = pageCamera == null ? new Vector2(margin, 0.04f) : Vector2.zero;
        frame.anchorMax = pageCamera == null ? new Vector2(1f - margin, 0.96f) : Vector2.one;
        frame.offsetMin = frame.offsetMax = Vector2.zero;
        RectTransform liner = frame;
        if (pageCamera == null)
        {
            var caseImage = Image(frame, notebook ? "Переплёт" : "Корпус",
                notebook ? new Color(0.22f, 0.11f, 0.075f) : Brass);
            Stretch(caseImage.rectTransform);
            var backing = Image(frame, "Подложка", notebook ? new Color(0.60f, 0.46f, 0.32f) : Dark);
            liner = backing.rectTransform;
            Stretch(liner, 2f);
            PutTexture(liner, notebook ? Paper : Cover, notebook ? new Color(0.72f, 0.61f, 0.49f) : Color.white);
        }
        toolbar = Row(liner, 7f);
        toolbar.anchorMin = new Vector2(0, 1); toolbar.anchorMax = Vector2.one;
        toolbar.pivot = new Vector2(0.5f, 1); toolbar.anchoredPosition = new Vector2(0f, -8f);
        toolbar.sizeDelta = new Vector2(-26f, notebook ? 74f : 54f);
        if (!notebook)
        {
            Text heading = Label(toolbar, title, 30);
            heading.font = NotebookFont;
            heading.fontStyle = FontStyle.Bold;
            heading.color = TextColor;
            toolbar.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var titleLayout = heading.gameObject.AddComponent<LayoutElement>();
            titleLayout.minHeight = 43;
            titleLayout.flexibleWidth = 1;
        }
        RectTransform scrollFrame = Rect(liner, "Страница");
        Stretch(scrollFrame, 10f);
        scrollFrame.offsetMax = new Vector2(-10f, pageCamera != null ? -3f : notebook ? -86f : -66f);
        Color pageColor = notebook ? new Color(0.96f, 0.88f, 0.73f) : Dark;
        var viewportImage = Image(scrollFrame, "Viewport", pageCamera == null ? pageColor : Color.clear);
        Stretch(viewportImage.rectTransform);
        viewportImage.rectTransform.offsetMax = new Vector2(-12, 0);
        if (pageCamera == null) PutTexture(viewportImage.transform, notebook ? Paper : Cover, Color.white);
        viewportImage.gameObject.AddComponent<RectMask2D>();
        content = Rect(viewportImage.transform, "Content");
        content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1);
        content.anchoredPosition = Vector2.zero; content.sizeDelta = Vector2.zero;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = pageCamera != null ? new RectOffset(6, 8, 8, 14) : new RectOffset(20, 20, 12, 16);
        layout.spacing = 9; layout.childControlWidth = true; layout.childControlHeight = true;
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = scrollFrame.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewportImage.rectTransform; scroll.content = content;
        scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped;
        Image bar = Image(scrollFrame, "Scroll bar", Dark);
        bar.rectTransform.anchorMin = new Vector2(1, 0); bar.rectTransform.anchorMax = Vector2.one;
        bar.rectTransform.sizeDelta = new Vector2(8, -8); bar.rectTransform.anchoredPosition = new Vector2(-4, 0);
        Image thumb = Image(bar.transform, "Handle", Brass);
        Stretch(thumb.rectTransform);
        var scrollbar = bar.gameObject.AddComponent<Scrollbar>();
        scrollbar.handleRect = thumb.rectTransform; scrollbar.targetGraphic = thumb;
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar = scrollbar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        return root;
    }
    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        var events = new GameObject("Menu EventSystem", typeof(EventSystem));
        events.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
    }
    public static Text Label(Transform parent, string value, int size = 22)
    {
        var rect = Rect(parent, "Text");
        var text = rect.gameObject.AddComponent<Text>();
        text.font = Font; text.text = value; text.fontSize = size; text.color = TextColor;
        text.supportRichText = false; text.raycastTarget = false;
        text.alignment = TextAnchor.MiddleLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }
    public static Button Button(Transform parent, string label, UnityAction action)
    {
        var image = Image(parent, label, Steel);
        Height(image.gameObject, 43);
        var button = image.gameObject.AddComponent<Button>();
        button.gameObject.AddComponent<MenuFocusReveal>();
        button.targetGraphic = image; button.onClick.AddListener(action);
        button.colors = ControlColors();
        Text text = Label(image.transform, label, 19);
        Stretch(text.rectTransform, 6); text.alignment = TextAnchor.MiddleCenter;
        return button;
    }
    public static Toggle Toggle(Transform parent, string label, bool selected, UnityAction<bool> action)
    {
        var row = Image(parent, label, Steel);
        Height(row.gameObject, 46);
        var toggle = row.gameObject.AddComponent<Toggle>();
        toggle.gameObject.AddComponent<MenuFocusReveal>();
        toggle.targetGraphic = row;
        toggle.colors = ControlColors();
        Image box = Image(row.transform, "Box", Dark);
        box.rectTransform.anchorMin = box.rectTransform.anchorMax = new Vector2(0, 0.5f);
        box.rectTransform.sizeDelta = new Vector2(26, 26); box.rectTransform.anchoredPosition = new Vector2(24, 0);
        Image check = Image(box.transform, "Selected", Brass);
        Stretch(check.rectTransform, 5); toggle.graphic = check;
        Text text = Label(row.transform, label, 19); Stretch(text.rectTransform, 8);
        text.rectTransform.offsetMin = new Vector2(50, 8);
        toggle.SetIsOnWithoutNotify(selected); toggle.onValueChanged.AddListener(action);
        return toggle;
    }
    public static Slider Slider(Transform parent, float value, float min, float max, UnityAction<float> action)
    {
        RectTransform row = Rect(parent, "Slider"); Height(row.gameObject, 36);
        Image track = Image(row, "Track", Steel);
        Stretch(track.rectTransform, 12);
        RectTransform handleArea = Rect(row, "Handle area"); Stretch(handleArea, 12);
        Image handle = Image(handleArea, "Handle", Brass);
        handle.rectTransform.sizeDelta = new Vector2(28, 0);
        var slider = row.gameObject.AddComponent<Slider>();
        slider.gameObject.AddComponent<MenuFocusReveal>();
        slider.targetGraphic = handle; slider.handleRect = handle.rectTransform;
        slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        slider.minValue = min; slider.maxValue = max; slider.SetValueWithoutNotify(value);
        slider.onValueChanged.AddListener(action);
        return slider;
    }
    public static void Select(Selectable control)
    {
        if (EventSystem.current != null && control != null) EventSystem.current.SetSelectedGameObject(control.gameObject);
    }
    internal static RectTransform Row(Transform parent, float spacing = 8f)
    {
        var row = Rect(parent, "Ряд");
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing; layout.childControlHeight = true; layout.childControlWidth = true;
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        return row;
    }

    internal static RectTransform Column(Transform parent, string name, float spacing = 6f)
    {
        var column = Rect(parent, name);
        var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = spacing; layout.childControlHeight = true; layout.childControlWidth = true;
        layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        return column;
    }

    internal static RawImage PutTexture(Transform parent, Texture texture, Color tint)
    {
        if (texture == null) return null;
        var art = Rect(parent, "Текстура").gameObject.AddComponent<RawImage>();
        art.texture = texture; art.color = tint; art.raycastTarget = false;
        Stretch(art.rectTransform);
        return art;
    }

    internal static Button PhotoCard(Transform parent, string label, Texture preview, float height, UnityAction action)
    {
        Button button = Button(parent, label, action);
        Height(button.gameObject, height);
        if (preview == null) return button;
        RectTransform slot = Rect(button.transform, "Фото");
        slot.SetAsFirstSibling();
        slot.anchorMin = new Vector2(0f, 0.31f); slot.anchorMax = Vector2.one;
        slot.offsetMin = new Vector2(5f, 1f); slot.offsetMax = new Vector2(-5f, -5f);
        RawImage art = PutTexture(slot, preview, Color.white);
        var fitter = art.gameObject.AddComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = (float)preview.width / preview.height;
        Text caption = button.GetComponentInChildren<Text>();
        caption.rectTransform.anchorMax = new Vector2(1f, 0.30f);
        caption.fontSize = 17;
        return button;
    }

    internal static void Mark(Button button, bool selected, string title)
    {
        ((Image)button.targetGraphic).color = selected ? Rust : Steel;
        button.GetComponentInChildren<Text>().text = selected ? "✓ " + title : title;
    }

    internal static void Width(GameObject element, float width)
    {
        var layout = element.GetComponent<LayoutElement>() ?? element.AddComponent<LayoutElement>();
        layout.minWidth = layout.preferredWidth = width;
        layout.flexibleWidth = 0f;
    }

    internal static ColorBlock ControlColors()
    {
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.highlightedColor = new Color(1f, 0.91f, 0.77f);
        colors.selectedColor = new Color(1f, 0.89f, 0.64f);
        colors.pressedColor = new Color(0.82f, 0.73f, 0.56f);
        colors.disabledColor = new Color(0.75f, 0.75f, 0.70f);
        return colors;
    }

    internal static RectTransform Rect(Transform parent, string name)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false); return rect;
    }
    internal static Image Image(Transform parent, string name, Color color)
    {
        Image image = Rect(parent, name).gameObject.AddComponent<Image>(); image.color = color; return image;
    }
    internal static void Stretch(RectTransform rect, float inset = 0)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, inset); rect.offsetMax = new Vector2(-inset, -inset);
    }
    internal static void Height(GameObject element, float height)
    {
        var layout = element.GetComponent<LayoutElement>() ?? element.AddComponent<LayoutElement>();
        layout.minHeight = height; layout.preferredHeight = height;
    }
}
