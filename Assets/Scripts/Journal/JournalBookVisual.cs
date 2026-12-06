using System;
using UnityEngine;
using UnityEngine.Rendering;

// Owns the book geometry and the page hinge. The canvas and notes are separate.
internal sealed class JournalBookVisual : IDisposable
{
    internal const string ModelResource = "Journal/FieldBinder";
    private const float ViewDistance = 0.50f;
    private const float BookWidth = 0.603f;
    private const float BookHeightWithTabs = 0.36f;
    private const float PaperWidth = 0.212f;
    private const float LeafWidth = 0.222f;
    private const float MaxScale = 1.12f;

    private readonly Camera camera;
    private readonly Transform root;
    private readonly Transform openCover;
    private readonly Transform closedCover;
    private readonly Transform leaf;
    public Transform Pages => root;

    internal static JournalBookVisual Create(Camera camera)
    {
        if (camera == null) return null;
        GameObject model = Resources.Load<GameObject>(ModelResource);
        if (model == null || model.transform.Find("BinderOpen") == null ||
            model.transform.Find("BinderClosed") == null || model.transform.Find("BinderLeaf") == null)
        {
            Debug.LogWarning("FieldBinder is missing one or more journal meshes.");
            return null;
        }

        return new JournalBookVisual(camera, model);
    }

    private JournalBookVisual(Camera camera, GameObject model)
    {
        this.camera = camera;
        root = UnityEngine.Object.Instantiate(model, camera.transform, false).transform;
        root.name = "Полевой журнал";
        openCover = root.Find("BinderOpen");
        closedCover = root.Find("BinderClosed");
        leaf = root.Find("BinderLeaf");
        leaf.localPosition = new Vector3(0.032f, -0.003f, -0.026f);

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        Turn(1f);
        Pose(0f);
    }

    public void AttachPageCanvas(GameObject page)
    {
        var rect = (RectTransform)page.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(448f, 580f);
        rect.SetLocalPositionAndRotation(new Vector3(-0.077f, -0.007f, -0.027f), Quaternion.identity);
        rect.localScale = Vector3.one * (PaperWidth / rect.sizeDelta.x);
    }

    public void Pose(float amount)
    {
        float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 1f, amount));
        // Leave room between the camera near plane and the leaf at the highest point of its turn.
        float distance = Mathf.Max(ViewDistance, camera.nearClipPlane + LeafWidth * MaxScale + 0.04f);
        float viewHeight = 2f * distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
        float fit = Mathf.Min(viewHeight * 0.86f / BookHeightWithTabs,
            viewHeight * camera.aspect * 0.88f / BookWidth);
        root.localScale = Vector3.one * Mathf.Min(fit, MaxScale);
        root.localPosition = Vector3.Lerp(new Vector3(0.085f, -0.57f, distance),
            new Vector3(0f, -0.022f, distance), lift);
        root.localRotation = Quaternion.Euler(Mathf.Lerp(30f, -2f, lift), Mathf.Lerp(-28f, 0f, lift),
            Mathf.Lerp(14f, 0f, lift));

        // Swap the original closed and open meshes while the book is still below the view.
        bool unfolded = amount >= 0.34f;
        openCover.gameObject.SetActive(unfolded);
        closedCover.gameObject.SetActive(!unfolded);
    }

    public void Turn(float progress)
    {
        bool moving = progress > 0f && progress < 1f;
        leaf.gameObject.SetActive(moving);
        if (moving)
        {
            float angle = Mathf.SmoothStep(0f, -262f, progress);
            leaf.localRotation = Quaternion.Euler(0f, angle, 0f);
        }
    }

    public void Dispose()
    {
        if (root == null) return;
        root.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(root.gameObject);
    }
}
