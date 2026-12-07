using UnityEngine;

// The desk copy is a world prop. The player journal owns opening, turning and closing.
public sealed class DeskBriefing : MonoBehaviour, IInteractable
{
    private Renderer closedBook;
    private JournalScreen reader;
    public string InteractionPrompt => "[E] Read the shift notes";

    private void Awake()
    {
        GameObject model = Resources.Load<GameObject>(JournalBookVisual.ModelResource);
        Transform closed = model != null ? model.transform.Find("BinderClosed") : null;
        if (closed == null) return;

        var cover = Instantiate(closed, transform, false);
        Quaternion flat = Quaternion.Euler(90f, 0f, 0f);
        Bounds bounds = cover.GetComponent<MeshFilter>().sharedMesh.bounds;
        cover.SetLocalPositionAndRotation(Vector3.up * bounds.extents.z - flat * bounds.center, flat);
        closedBook = cover.GetComponent<Renderer>();
        GetComponent<Renderer>().enabled = false;

        var hit = gameObject.AddComponent<BoxCollider>();
        hit.size = new Vector3(bounds.size.x, bounds.size.z + 0.02f, bounds.size.y);
        hit.center = Vector3.up * bounds.extents.z;
    }

    private void LateUpdate()
    {
        if (closedBook != null) closedBook.enabled = reader == null || !reader.IsReading;
    }

    public void Interact(GameObject interactor)
    {
        if (interactor.TryGetComponent(out PlayerJournalController controller) && controller.Open())
            reader = interactor.GetComponent<JournalScreen>();
    }
}
