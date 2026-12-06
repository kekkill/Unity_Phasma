using UnityEngine;
using UnityEngine.UI;
using TMPro;

[RequireComponent(typeof(PlayerInputReader))]
public class PlayerInteraction : MonoBehaviour
{
    [SerializeField] private Camera playerCamera;
    [SerializeField] private float interactionDistance = 3f;
    [SerializeField] private float interactionRadius = 0.1f;

    [Header("UI")]
    [SerializeField] private TMP_Text interactionText;
    [SerializeField] private Text interactionLabel;
    [SerializeField] private Image crosshair;

    private PlayerInputReader inputReader;
    private IInteractable currentInteractable;
    private PlayerItemHolder itemHolder;

    private void Awake()
    {
        itemHolder = GetComponent<PlayerItemHolder>();
        inputReader =
            GetComponent<PlayerInputReader>();
    }

    private void Start()
    {
        SetInteractionUI(false);
    }

    private void Update()
    {
        if (inputReader.GameplayBlocked)
        {
            currentInteractable = null;
            SetInteractionUI(false);
            return;
        }
        FindInteractable();

        if (currentInteractable != null &&
            inputReader.InteractPressedThisFrame)
        {
            currentInteractable.Interact(gameObject);
        }
    }

    private void FindInteractable()
    {
        currentInteractable = null;

        Ray ray = new Ray(
            playerCamera.transform.position,
            playerCamera.transform.forward
        );

        if (Physics.Raycast(ray, out RaycastHit directHit, interactionDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            currentInteractable = directHit.collider.GetComponentInParent<IInteractable>();
            if (currentInteractable is Door door && !door.IsLeafHit(directHit.collider))
            {
                SetInteractionUI(false);
                currentInteractable = null;
                return;
            }
        }

        if (currentInteractable == null && Physics.SphereCast(
            ray,
            interactionRadius,
            out RaycastHit hit,
            interactionDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            IInteractable nearby = hit.collider.GetComponentInParent<IInteractable>();
            if (!(nearby is BreakerToggle) && !(nearby is Door)) currentInteractable = nearby;
        }

        SetInteractionUI(
            currentInteractable != null
        );
    }

    private void SetInteractionUI(bool canInteract)
    {
        MaskableGraphic label = interactionLabel != null ? interactionLabel : interactionText;
        if (label != null)
        {
            label.gameObject.SetActive(canInteract);

            if (canInteract)
            {
                string prompt = currentInteractable is PickupItem && itemHolder != null && itemHolder.Inventory.IsFull
                    ? "Инвентарь заполнен (3/3). G — выбросить предмет"
                    : currentInteractable.InteractionPrompt;
                if (interactionLabel != null)
                    interactionLabel.text = prompt;
                else
                    interactionText.text = prompt;
            }
        }

        if (crosshair != null)
        {
            crosshair.enabled = !inputReader.GameplayBlocked;
            crosshair.transform.localScale =
                canInteract
                    ? Vector3.one * 1.5f
                    : Vector3.one;
        }
    }
}
