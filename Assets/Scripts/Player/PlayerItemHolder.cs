using UnityEngine;

// Presents the selected item and keeps a regular flashlight available beside it.
[RequireComponent(typeof(PlayerInventory))]
public class PlayerItemHolder : MonoBehaviour
{
    [SerializeField] private Transform holdPoint;
    [Header("Throw")]
    [SerializeField] private float throwForce = 4f;
    [SerializeField] private float dropForwardOffset = 0.25f;
    private PlayerInventory inventory;
    private PlayerInputReader input;
    private Transform leftHoldPoint;
    public PlayerInventory Inventory => inventory;
    public PickupItem CurrentItem => inventory != null ? inventory.SelectedItem : null;
    public PickupItem LeftFlashlight { get; private set; }
    public PickupItem RightHandItem => CurrentItem == LeftFlashlight ? null : CurrentItem;
    public bool HasItem => CurrentItem != null;
    internal Transform HoldPoint => holdPoint;
    private bool CanManageItems => inventory != null && inventory.CanModify && isActiveAndEnabled &&
        (input == null || !input.GameplayBlocked);

    private void Awake()
    {
        inventory = GetComponent<PlayerInventory>();
        input = GetComponent<PlayerInputReader>();
        if (holdPoint != null)
        {
            leftHoldPoint = new GameObject("Left flashlight hold point").transform;
            leftHoldPoint.SetParent(holdPoint.parent, false);
            Vector3 right = holdPoint.localPosition;
            leftHoldPoint.SetLocalPositionAndRotation(
                new Vector3(-Mathf.Max(0.1f, Mathf.Abs(right.x) - 0.09f), right.y + 0.095f, right.z),
                holdPoint.localRotation);
        }
    }
    private void OnEnable()
    {
        inventory.Changed += RefreshHand;
        RefreshHand();
    }
    private void OnDisable() { if (inventory != null) inventory.Changed -= RefreshHand; }
    private void RefreshHand()
    {
        if (holdPoint == null) return;
        PickupItem left = FindLeftFlashlight();
        if (LeftFlashlight != left && LeftFlashlight != CurrentItem) inventory.StoreUnheld(LeftFlashlight);
        LeftFlashlight = left;
        AttachIfMoved(RightHandItem, holdPoint);
        AttachIfMoved(LeftFlashlight, leftHoldPoint);
    }

    private PickupItem FindLeftFlashlight()
    {
        if (IsFlashlight(CurrentItem)) return inventory.Count == 1 ? CurrentItem : null;
        for (int i = 0; i < PlayerInventory.SlotCount; i++)
        {
            PickupItem item = inventory.GetItem(i);
            if (IsFlashlight(item)) return item;
        }
        return null;
    }

    private static bool IsFlashlight(PickupItem item) => item != null && item.TryGetComponent<FlashlightItem>(out _);

    private static void AttachIfMoved(PickupItem item, Transform mount)
    {
        if (item != null && (item.transform.parent != mount || item.State != PickupItemState.Held))
            item.AttachTo(mount);
    }

    public bool TryPickup(PickupItem item)
    {
        return CanManageItems && holdPoint != null && inventory.TryAdd(item);
    }

    public void UseItems(GameObject user, bool rightPressed, bool flashlightPressed)
    {
        if (!CanManageItems) return;
        PickupItem rightTarget = RightHandItem != null ? RightHandItem : LeftFlashlight;
        PickupItem flashlight = LeftFlashlight != null ? LeftFlashlight :
            IsFlashlight(RightHandItem) ? RightHandItem : null;
        if (flashlightPressed) UseItem(flashlight, user);
        if (rightPressed && (!flashlightPressed || rightTarget != flashlight)) UseItem(rightTarget, user);
    }

    public void UseCurrentItem(GameObject user) => UseItems(user, true, false);

    private static void UseItem(PickupItem item, GameObject user)
    {
        if (item == null || item.State != PickupItemState.Held) return;
        foreach (MonoBehaviour behaviour in item.GetComponents<MonoBehaviour>())
            if (behaviour is IUsableItem usableItem) { usableItem.Use(user); return; }
    }

    public bool PlaceCurrentItem(Vector3 position, Quaternion rotation)
    {
        if (!CanManageItems || !inventory.TryRemoveSelected(out PickupItem item)) return false;
        item.Place(position, rotation);
        return true;
    }

    public void DropCurrentItem()
    {
        if (!CanManageItems || holdPoint == null) return;
        Transform mount = CurrentItem != null && CurrentItem == LeftFlashlight ? leftHoldPoint : holdPoint;
        if (!inventory.TryRemoveSelected(out PickupItem item)) return;
        Vector3 forward = mount.forward;
        item.Drop(mount.position + forward * dropForwardOffset, forward, throwForce, GetComponent<GhostPerceptionTarget>());
    }

    public void DropAllItems()
    {
        if (inventory == null) return;
        Vector3 origin = holdPoint != null ? holdPoint.position : transform.position + Vector3.up;
        Vector3 forward = holdPoint != null ? holdPoint.forward : transform.forward;
        Vector3 right = holdPoint != null ? holdPoint.right : transform.right;
        PickupItem[] items = inventory.ReleaseAll();
        for (int i = 0; i < items.Length; i++)
            if (items[i] != null)
                items[i].Drop(origin + forward * dropForwardOffset + right * ((i - 1) * 0.25f), forward, 0f);
    }
}
