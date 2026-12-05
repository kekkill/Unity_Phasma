using System;
using UnityEngine;
using UnityEngine.Rendering;

// Only owns the physical book and grip markers. JournalState owns its contents.
internal sealed class JournalBookVisual : IDisposable
{
    private const float Width = 0.62f;
    private const float Height = 0.37f;
    private static readonly Vector3 RightGripRest = new Vector3(0.281f, -0.148f, -0.009f);
    private static readonly Quaternion RightGripRotation = Quaternion.Euler(8f, 180f, -23f);
    private readonly Camera camera;
    private readonly PlayerBodyVisual player;
    private readonly Transform root, cover, sheet;
    private readonly Transform leftGrip, rightGrip;
    private readonly GameObject leaf;
    private readonly GameObject leftPaper, rightPaper;
    public Transform Pages => root;

    public JournalBookVisual(Camera camera, PlayerBodyVisual player)
    {
        this.camera = camera;
        this.player = player;
        root = Node(camera.transform, "Полевой журнал");
        cover = Node(root, "Петля обложки");
        sheet = Node(root, "Петля листа");
        sheet.localPosition = new Vector3(0f, 0f, -0.044f);

        Color leather = new Color(0.39f, 0.23f, 0.14f);
        Color edges = new Color(0.77f, 0.68f, 0.51f);
        Piece(root, "Задняя обложка", new Vector3(0.158f, 0f, 0.022f),
            new Vector3(0.328f, 0.385f, 0.013f), leather, MenuUi.Cover);
        Piece(cover, "Лицевая обложка", new Vector3(-0.158f, 0f, 0.014f),
            new Vector3(0.328f, 0.385f, 0.015f), leather, Resources.Load<Texture>("DispatchUI/FieldBookCover"));
        Piece(root, "Корешок", new Vector3(0f, 0f, 0.023f), new Vector3(0.025f, 0.39f, 0.029f), leather);
        Piece(root, "Стопка справа", new Vector3(0.151f, 0f, 0.009f),
            new Vector3(0.303f, Height, 0.015f), edges);
        rightPaper = Piece(root, "Лист справа", new Vector3(0.151f, 0f, 0f),
            new Vector3(0.303f, Height, 0.002f), edges, MenuUi.Paper);
        Piece(cover, "Стопка слева", new Vector3(-0.151f, 0f, 0.009f),
            new Vector3(0.303f, Height, 0.015f), edges);
        leftPaper = Piece(cover, "Лист слева", new Vector3(-0.151f, 0f, 0f),
            new Vector3(0.303f, Height, 0.002f), edges, MenuUi.Paper);

        for (int i = 0; i < 4; i++)
            Piece(root, "Кромка бумаги", new Vector3(0.151f, -0.186f, 0.001f + i * 0.004f),
                new Vector3(0.30f, 0.0015f, 0.0015f), new Color(0.66f, 0.56f, 0.40f));

        leaf = Piece(sheet, "Перелистываемая страница", new Vector3(0.153f, 0f, 0f),
            new Vector3(0.305f, Height - 0.004f, 0.002f), new Color(0.92f, 0.89f, 0.81f), MenuUi.Paper);
        leaf.SetActive(false);

        leftGrip = Node(cover, "Левая кисть");
        leftGrip.localPosition = new Vector3(-0.277f, -0.139f, -0.012f);
        leftGrip.localRotation = Quaternion.Euler(8f, 180f, 24f);
        rightGrip = Node(root, "Правая кисть");
        rightGrip.SetLocalPositionAndRotation(RightGripRest, RightGripRotation);
        Pose(0f);
    }

    public void AttachPageCanvas(GameObject page)
    {
        var rect = (RectTransform)page.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(1240f, 740f);
        rect.SetLocalPositionAndRotation(new Vector3(0f, 0f, -0.027f), Quaternion.identity);
        rect.localScale = Vector3.one * (Width / 1240f);
    }

    public void Pose(float amount)
    {
        float lift = Ease(0f, 0.63f, amount);
        float unfold = Ease(0.40f, 1f, amount);
        float widthAvailable = 1.18f * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f) * camera.aspect;
        root.localScale = Vector3.one * Mathf.Clamp(widthAvailable * 0.80f / Width, 0.40f, 0.94f);
        root.localPosition = Vector3.Lerp(new Vector3(0.14f, -0.55f, 0.31f),
            new Vector3(0.005f, -0.035f, 0.56f), lift);
        root.localRotation = Quaternion.Euler(Mathf.Lerp(53f, -5f, lift), Mathf.Lerp(-28f, 0f, lift),
            Mathf.Lerp(24f, 0f, lift));
        cover.localRotation = Quaternion.Euler(0f, Mathf.Lerp(-175f, 0f, unfold), 0f);
        bool showBlankPages = amount < 0.91f;
        leftPaper.SetActive(showBlankPages);
        rightPaper.SetActive(showBlankPages);
        if (player != null) player.HoldJournal(leftGrip, rightGrip, Ease(0.08f, 0.63f, amount));
    }

    public void Turn(float progress)
    {
        float turn = Ease(0.14f, 0.88f, progress);
        float pinch = Ease(0f, 0.23f, progress) * (1f - Ease(0.61f, 0.97f, progress));
        leaf.SetActive(turn > 0f && turn < 1f);
        sheet.localRotation = Quaternion.Euler(0f, 180f * turn, 0f);

        Vector3 pageCorner = sheet.localPosition + sheet.localRotation * new Vector3(0.277f, -0.137f, -0.003f);
        rightGrip.SetLocalPositionAndRotation(Vector3.Lerp(RightGripRest, pageCorner, pinch),
            Quaternion.Slerp(RightGripRotation, Quaternion.Euler(25f, 146f, -40f), pinch));
    }

    public void Dispose()
    {
        if (player != null) player.HoldJournal(null, null, 0f);
        if (root == null) return;
        root.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(root.gameObject);
    }

    private static float Ease(float from, float to, float t) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

    private static Transform Node(Transform parent, string name)
    {
        var part = new GameObject(name).transform;
        part.SetParent(parent, false);
        return part;
    }

    private static GameObject Piece(Transform parent, string name, Vector3 position, Vector3 size,
        Color tint, Texture texture = null)
    {
        GameObject piece = RuntimeVisuals.Primitive(PrimitiveType.Cube, parent, position, size, tint);
        piece.name = name;
        Renderer renderer = piece.GetComponent<Renderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (texture != null) renderer.sharedMaterial.mainTexture = texture;
        return piece;
    }
}
