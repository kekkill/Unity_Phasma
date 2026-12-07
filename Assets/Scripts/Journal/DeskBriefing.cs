using UnityEngine;

// The desk copy is a world prop. The player journal owns opening, turning and closing.
[RequireComponent(typeof(MeshRenderer), typeof(BoxCollider))]
public sealed class DeskBriefing : MonoBehaviour, IInteractable
{
    private Renderer closedBook;
    private JournalScreen reader;
    public string InteractionPrompt => "Take and open the shift notes";

    private void Awake() => closedBook = GetComponent<MeshRenderer>();

    private void LateUpdate()
    {
        closedBook.enabled = reader == null || !reader.IsReading;
    }

    public void Interact(GameObject interactor)
    {
        if (interactor.TryGetComponent(out JournalScreen screen) &&
            interactor.TryGetComponent(out PlayerJournalController controller) && controller.Open())
            reader = screen;
    }
}
