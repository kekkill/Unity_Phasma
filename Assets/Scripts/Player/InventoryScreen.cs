using UnityEngine;

// Read-only local HUD. Does not handle input or change inventory/item state.
[RequireComponent(typeof(PlayerInventory), typeof(PlayerInputReader))]
public class InventoryScreen : MonoBehaviour
{
    private PlayerInventory inventory;
    private PlayerInputReader input;
    private GUIStyle slotStyle, selectedStyle, hintStyle;
    private Texture2D slotBackground;
    private void Awake()
    {
        inventory = GetComponent<PlayerInventory>();
        input = GetComponent<PlayerInputReader>();
    }
    private static string ItemLabel(PickupItem item)
    {
        if (item == null) return "Пусто";
        CrossItem cross = item.GetComponent<CrossItem>();
        if (cross != null) return cross.IsBroken ? "Крест · сломан" : "Крест";
        SaltContainer salt = item.GetComponent<SaltContainer>();
        if (salt != null) return "Соль · " + salt.Portions;
        if (item.GetComponent<UVFlashlightItem>() != null) return "УФ-фонарик";
        if (item.GetComponent<FlashlightItem>() != null) return "Фонарик";
        if (item.GetComponent<ThermometerItem>() != null) return "Термометр";
        if (item.GetComponent<EMFReaderItem>() != null) return "EMF-прибор";
        if (item.GetComponent<GhostWritingBook>() != null) return "Книга";
        if (item.GetComponent<MotionSensorItem>() != null) return "Датчик движения";
        return item.name;
    }
    private void OnGUI()
    {
        if (input.GameplayBlocked || !inventory.CanModify) return;
        if (slotStyle == null)
        {
            slotBackground = CreateSlotBackground();
            slotStyle = new GUIStyle
            {
                font = GUI.skin.box.font, fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true,
                border = new RectOffset(5, 5, 5, 5), padding = new RectOffset(4, 4, 4, 4)
            };
            slotStyle.normal.background = slotBackground;
            slotStyle.normal.textColor = new Color(0.8f, 0.8f, 0.8f);
            selectedStyle = new GUIStyle(slotStyle) { fontStyle = FontStyle.Bold };
            selectedStyle.normal.textColor = Color.yellow;
            hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            hintStyle.normal.textColor = new Color(0.83f, 0.83f, 0.83f);
        }
        float width = Mathf.Min(540f, Mathf.Max(1f, Screen.width - 20f));
        float slotWidth = (width - 12f) / PlayerInventory.SlotCount;
        float left = (Screen.width - width) * 0.5f;
        float top = Screen.height - 160f;
        Color tint = GUI.color;
        Color textTint = GUI.contentColor;
        Color backgroundTint = GUI.backgroundColor;
        GUI.color = GUI.contentColor = GUI.backgroundColor = Color.white;
        for (int i = 0; i < PlayerInventory.SlotCount; i++)
            GUI.Box(new Rect(left + i * (slotWidth + 6f), top, slotWidth, 48f),
                (i + 1) + " · " + ItemLabel(inventory.GetItem(i)), i == inventory.SelectedSlot ? selectedStyle : slotStyle);
        GUI.Label(new Rect(left, top + 50f, width, 25f), "1 / 2 / 3 — выбрать     E — подобрать     G — выбросить", hintStyle);
        GUI.color = tint;
        GUI.contentColor = textTint;
        GUI.backgroundColor = backgroundTint;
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

    private void OnDestroy() => Destroy(slotBackground);
}
