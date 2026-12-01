using UnityEngine;

public class GhostWritingBook : MonoBehaviour, IGhostInteractionTarget
{
    [Header("Writing")]
    [SerializeField] private GameObject writingVisual;
    [SerializeField] private BookWritingVisual presentation;

    [Range(0f, 1f)]
    [SerializeField] private float writingChance = 1f;

    [Header("Debug")]
    [SerializeField] private bool hasWriting;

    public Vector3 GhostInteractionPosition =>
        transform.position;

    private void Awake()
    {
        if (writingVisual != null)
        {
            writingVisual.SetActive(
                hasWriting
            );
        }
    }

    public bool HasWriting => hasWriting;
    public bool CanGhostInteract(GhostInteractionContext context)
    {
        PickupItem pickup = GetComponent<PickupItem>();
        return isActiveAndEnabled && !context.IsHunting && !hasWriting && context.Profile != null &&
            context.Profile.HasWritingEvidence && (pickup == null || pickup.State == PickupItemState.Placed);
    }
    public bool TryGhostInteract(GhostInteractionContext context)
    {
        if (!CanGhostInteract(context) || Random.value > writingChance) return false;
        hasWriting = true;
        if (presentation != null)
        {
            float anger = context.Controller != null ? context.Controller.CurrentAnger : context.Profile.InitialAnger;
            presentation.Write(anger);
        }
        else if (writingVisual != null) writingVisual.SetActive(true);
        WorldAudio.Play(SoundCue.WritingScratch, transform.position, 0.47f);
        Debug.Log("Ghost wrote in the book.");
        return true;
    }
    public void GhostInteract(GhostInteractionContext context) => TryGhostInteract(context);
}
