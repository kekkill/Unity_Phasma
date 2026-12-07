using System;
using UnityEngine;
using UnityEngine.Rendering;

// Owns the book geometry, the moving sheet and the ink printed on it.
internal sealed class JournalBookVisual : IDisposable
{
    internal const string ModelResource = "Journal/FieldBinder";
    internal const float CoverStart = 0.53f;
    private const float ViewDistance = 0.50f;
    private const float BookWidth = 0.603f;
    private const float BookHeightWithTabs = 0.36f;
    private const float PaperWidth = 0.212f;
    private const float LeafWidth = 0.222f;
    private const float MaxScale = 1.12f;
    private const float ClosedCenter = -0.086f;
    private static readonly Vector3 OpenHinge = new Vector3(0.04258f, 0f, -0.003f);

    private readonly Camera camera;
    private readonly Transform root;
    private readonly Transform closed;
    private readonly Transform bookBase;
    private readonly Transform cover;
    private readonly Transform leaf;
    private readonly Mesh paper;
    private readonly Material paperMaterial;
    private readonly Vector3[] flatPaper;
    private readonly Vector3[] bentPaper;
    private readonly JournalPageInk frontInk;
    private readonly JournalPageInk backInk;

    public Transform Pages => root;

    internal static JournalBookVisual Create(Camera camera)
    {
        if (camera == null) return null;
        GameObject model = Resources.Load<GameObject>(ModelResource);
        Mesh sheet = model == null ? null : model.transform.Find("BinderLeaf")?.GetComponent<MeshFilter>()?.sharedMesh;
        if (sheet == null || !sheet.isReadable || model.transform.Find("BinderBase") == null ||
            model.transform.Find("BinderCover") == null || model.transform.Find("BinderClosed") == null)
        {
            Debug.LogWarning("FieldBinder is missing one or more journal meshes, or its leaf is unreadable.");
            return null;
        }

        return new JournalBookVisual(camera, model);
    }

    private JournalBookVisual(Camera camera, GameObject model)
    {
        this.camera = camera;
        root = UnityEngine.Object.Instantiate(model, camera.transform, false).transform;
        root.name = "Полевой журнал";
        closed = root.Find("BinderClosed");
        bookBase = root.Find("BinderBase");
        cover = root.Find("BinderCover");
        leaf = root.Find("BinderLeaf");
        closed.localPosition = Vector3.right * ClosedCenter;
        cover.localPosition = OpenHinge;
        // A fixed sheet lines the cover even while the other sheet is in motion.
        var rightPage = UnityEngine.Object.Instantiate(leaf.gameObject, cover, false).transform;
        rightPage.name = "Right page stack";
        rightPage.SetLocalPositionAndRotation(LeafOrigin(1f) - OpenHinge + Vector3.forward * 0.0045f, Quaternion.identity);
        rightPage.localScale = new Vector3(-1f, 1f, 1f);
        paper = leaf.GetComponent<MeshFilter>().mesh;
        paper.MarkDynamic();
        flatPaper = paper.vertices;
        bentPaper = new Vector3[flatPaper.Length];
        frontInk = new JournalPageInk(leaf, false);
        backInk = new JournalPageInk(leaf, true);
        Shader paperShader = Resources.Load<Shader>("Journal/PagePaper");
        if (paperShader != null)
        {
            var renderer = leaf.GetComponent<MeshRenderer>();
            Material binding = renderer.sharedMaterial;
            paperMaterial = new Material(paperShader);
            paperMaterial.SetTexture("_BaseMap", binding.GetTexture("_BaseMap"));
            paperMaterial.SetColor("_BaseColor", binding.GetColor("_BaseColor"));
            renderer.sharedMaterial = paperMaterial;
            rightPage.GetComponent<MeshRenderer>().sharedMaterial = paperMaterial;
        }

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        SettlePage();
        Pose(0f);
    }

    public void AttachPageCanvas(GameObject page, bool right = false)
    {
        var rect = (RectTransform)page.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(448f, 580f);
        rect.SetLocalPositionAndRotation(new Vector3(right ? 0.141f : -0.077f, -0.007f, right ? -0.037f : -0.027f),
            Quaternion.identity);
        rect.localScale = Vector3.one * (PaperWidth / rect.sizeDelta.x);
    }

    public void Pose(float amount)
    {
        float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.46f, amount));
        float opening = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CoverStart, 0.96f, amount));
        float swing = Mathf.Sin(Mathf.PI * opening);
        // Reserve near-plane clearance for both the swinging cover and the curling sheet.
        float distance = Mathf.Max(ViewDistance, camera.nearClipPlane + 0.27f * MaxScale + 0.035f);
        float viewHeight = 2f * distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
        float fit = Mathf.Min(viewHeight * 0.86f / BookHeightWithTabs,
            viewHeight * camera.aspect * 0.88f / BookWidth);
        float scale = Mathf.Min(fit, MaxScale);
        root.localScale = Vector3.one * scale;
        root.localPosition = new Vector3(-ClosedCenter * scale * (1f - opening),
            Mathf.Lerp(-0.57f, -0.022f, lift), distance + 0.045f * swing);
        root.localRotation = Quaternion.Euler(Mathf.Lerp(32f, -2f, lift), Mathf.Lerp(-22f, 0f, lift),
            Mathf.Lerp(14f, 0f, lift) + 4f * swing);

        // Keep the stock closed model in view before starting the hinge motion.
        bool unfolding = amount > CoverStart;
        closed.gameObject.SetActive(!unfolding);
        bookBase.gameObject.SetActive(unfolding);
        cover.gameObject.SetActive(unfolding);
        cover.SetLocalPositionAndRotation(Vector3.Lerp(new Vector3(OpenHinge.x, 0f, -0.035f), OpenHinge, opening),
            Quaternion.Euler(0f, Mathf.Lerp(175f, 0f, opening), 0f));
    }

    public void CaptureInk(Transform frontPage, RectTransform frontViewport, Transform backPage, RectTransform backViewport)
    {
        // Both page canvases are unrotated here. Mirror the right print into the back of the left-hand sheet.
        leaf.SetLocalPositionAndRotation(LeafOrigin(0f), Quaternion.identity);
        frontInk.Capture(frontPage, frontViewport);
        backInk.Capture(backPage, backViewport);
    }

    public void Turn(float progress)
    {
        leaf.gameObject.SetActive(true);
        leaf.localPosition = LeafOrigin(progress);
        var curl = new PageCurl(progress);
        for (int i = 0; i < flatPaper.Length; i++)
            bentPaper[i] = curl.Bend(flatPaper[i]);
        paper.vertices = bentPaper;
        paper.RecalculateNormals();
        paper.RecalculateBounds();
        frontInk.Bend(curl);
        backInk.Bend(curl);
    }

    public void SettlePage()
    {
        frontInk.Hide();
        backInk.Hide();
        leaf.gameObject.SetActive(false);
    }

    private static Vector3 LeafOrigin(float progress) => new Vector3(0.032f, -0.003f,
        Mathf.Lerp(-0.028f, -0.039f, Mathf.SmoothStep(0f, 1f, progress)));

    public void Dispose()
    {
        if (root == null) return;
        root.gameObject.SetActive(false);
        frontInk.Dispose();
        backInk.Dispose();
        UnityEngine.Object.Destroy(paperMaterial);
        UnityEngine.Object.Destroy(paper);
        UnityEngine.Object.Destroy(root.gameObject);
    }

    internal readonly struct PageCurl
    {
        private readonly float angle;
        private readonly float curvature;

        internal PageCurl(float progress)
        {
            angle = Mathf.PI * Mathf.SmoothStep(0f, 1f, progress);
            curvature = Mathf.Min(1.45f * Mathf.Sin(Mathf.PI * progress), (Mathf.PI - angle) * 0.77f);
        }

        internal Vector3 Bend(Vector3 flat)
        {
            // Integrate the sheet's changing tangent from the rings to the free edge.
            // Paper and glyphs use the same bend, and the arc preserves the sheet's length.
            float across = Mathf.Clamp01(-flat.x / LeafWidth);
            float twist = Mathf.Clamp(flat.y / 0.147f, -1f, 1f);
            float halfBend = curvature * (1f + 0.24f * twist) * across * 0.5f;
            float radiusFactor = Mathf.Abs(halfBend) > 0.0001f ? Mathf.Sin(halfBend) / halfBend : 1f;
            float distance = -flat.x * radiusFactor;
            float middle = angle + halfBend;
            float tangent = angle + 2f * halfBend;
            return new Vector3(-distance * Mathf.Cos(middle) - flat.z * Mathf.Sin(tangent), flat.y,
                -distance * Mathf.Sin(middle) + flat.z * Mathf.Cos(tangent));
        }
    }
}
