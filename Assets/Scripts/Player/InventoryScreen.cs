using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Read-only local HUD. Does not handle input or change inventory/item state.
[RequireComponent(typeof(PlayerInventory), typeof(PlayerInputReader))]
public class InventoryScreen : MonoBehaviour
{
    private PlayerInventory inventory;
    private PlayerInputReader input;
    private readonly Text[] slotLabels = new Text[PlayerInventory.SlotCount];
    private readonly string[] shownNames = new string[PlayerInventory.SlotCount];
    private Canvas canvas;
    private RectTransform panel;
    private Texture2D slotBackground;
    private Sprite slotSprite;
    private int shownSelection = -1;

    private void Awake()
    {
        inventory = GetComponent<PlayerInventory>();
        input = GetComponent<PlayerInputReader>();
    }

    private void Start() => BuildHud();

    private static string ItemLabel(PickupItem item)
    {
        if (item == null) return "Пусто";
        if (item.TryGetComponent(out CrossItem cross)) return cross.IsBroken ? "Крест · сломан" : "Крест";
        if (item.TryGetComponent(out SaltContainer salt)) return "Соль · " + salt.Portions;
        if (item.TryGetComponent<UVFlashlightItem>(out _)) return "УФ-фонарик";
        if (item.TryGetComponent<FlashlightItem>(out _)) return "Фонарик";
        if (item.TryGetComponent<ThermometerItem>(out _)) return "Термометр";
        if (item.TryGetComponent<EMFReaderItem>(out _)) return "EMF-прибор";
        if (item.TryGetComponent<GhostWritingBook>(out _)) return "Книга";
        if (item.TryGetComponent<MotionSensorItem>(out _)) return "Датчик движения";
        return item.name;
    }

    private void BuildHud()
    {
        var root = new GameObject("Inventory HUD", typeof(RectTransform), typeof(Canvas));
        SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.enabled = false;

        panel = MenuUi.Rect(root.transform, "Inventory panel");
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0f);
        panel.pivot = new Vector2(0.5f, 1f);
        panel.anchoredPosition = new Vector2(0f, 160f);
        panel.sizeDelta = new Vector2(540f, 75f);

        slotBackground = CreateSlotBackground();
        slotSprite = Sprite.Create(slotBackground, new Rect(0f, 0f, slotBackground.width, slotBackground.height),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(5f, 5f, 5f, 5f));
        RectTransform row = MenuUi.Row(panel, 6f);
        row.anchorMin = new Vector2(0f, 1f);
        row.anchorMax = Vector2.one;
        row.offsetMin = new Vector2(0f, -48f);
        row.offsetMax = Vector2.zero;
        for (int i = 0; i < PlayerInventory.SlotCount; i++)
        {
            Image slot = MenuUi.Image(row, "Inventory slot " + (i + 1), Color.white);
            slot.sprite = slotSprite;
            slot.type = Image.Type.Sliced;
            slot.raycastTarget = false;
            MenuUi.Height(slot.gameObject, 48f);
            Text label = MenuUi.Label(slot.transform, "", 15);
            label.alignment = TextAnchor.MiddleCenter;
            MenuUi.Stretch(label.rectTransform, 4f);
            slotLabels[i] = label;
        }

        Text hint = MenuUi.Label(panel, "1 / 2 / 3 — выбрать     E — подобрать     G — выбросить     F — фонарь     ПКМ — использовать", 12);
        hint.alignment = TextAnchor.MiddleCenter;
        hint.color = new Color(0.93f, 0.93f, 0.93f);
        hint.rectTransform.anchorMin = Vector2.zero;
        hint.rectTransform.anchorMax = new Vector2(1f, 0f);
        hint.rectTransform.offsetMin = Vector2.zero;
        hint.rectTransform.offsetMax = new Vector2(0f, 25f);
        var outline = hint.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(1f, -1f);
    }

    private void LateUpdate()
    {
        bool visible = !input.GameplayBlocked && inventory.CanModify;
        if (canvas.enabled != visible) canvas.enabled = visible;
        if (!visible) return;

        float width = Mathf.Clamp(Screen.width - 20f, 1f, 540f);
        if (panel.sizeDelta.x != width) panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);

        int selection = inventory.SelectedSlot;
        for (int i = 0; i < PlayerInventory.SlotCount; i++)
        {
            Text label = slotLabels[i];
            string itemName = ItemLabel(inventory.GetItem(i));
            if (shownNames[i] != itemName)
            {
                shownNames[i] = itemName;
                label.text = (i + 1) + " · " + itemName;
            }
            if (shownSelection != selection)
            {
                bool selected = i == selection;
                label.fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
                label.color = selected ? Color.yellow : new Color(0.88f, 0.88f, 0.88f);
            }
        }
        shownSelection = selection;
    }

    private static Texture2D CreateSlotBackground()
    {
        const int size = 16;
        const float radius = 4f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Inventory slot background" };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var corner = new Vector2(Mathf.Max(0f, radius - Mathf.Min(x + 0.5f, size - x - 0.5f)),
                Mathf.Max(0f, radius - Mathf.Min(y + 0.5f, size - y - 0.5f)));
            float edge = radius - corner.magnitude;
            pixels[y * size + x] = edge < 1f
                ? new Color(0f, 0f, 0f, Mathf.Clamp01(edge + 0.4f) * 0.85f)
                : new Color(0.035f, 0.035f, 0.035f, 0.58f);
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void OnDisable()
    {
        if (canvas != null) canvas.enabled = false;
    }

    private void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
        Destroy(slotSprite);
        Destroy(slotBackground);
    }
}
