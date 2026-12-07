using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

internal sealed class JournalPageInk : IDisposable
{
    private const float InkOffset = 0.001f;
    private readonly bool backFace;
    private readonly Mesh mesh;
    private readonly MeshRenderer renderer;
    private readonly Material material;
    private readonly List<Vector3> flat = new();
    private Vector3[] bent = Array.Empty<Vector3>();

    public JournalPageInk(Transform sheet, bool backFace)
    {
        this.backFace = backFace;
        Shader shader = Resources.Load<Shader>("Journal/PageInk");
        if (shader == null) return;

        var print = new GameObject("Ink on turning page", typeof(MeshFilter), typeof(MeshRenderer));
        print.transform.SetParent(sheet, false);
        mesh = new Mesh { name = "Journal glyphs" };
        mesh.MarkDynamic();
        print.GetComponent<MeshFilter>().sharedMesh = mesh;
        renderer = print.GetComponent<MeshRenderer>();
        renderer.enabled = false;
        material = new Material(shader);
        renderer.sharedMaterial = material;
    }

    public void Capture(Transform page, RectTransform viewport)
    {
        if (renderer == null) return;

        Transform sheet = renderer.transform.parent;
        var corners = new Vector3[4];
        viewport.GetWorldCorners(corners);
        Vector3 bottomLeft = sheet.InverseTransformPoint(corners[0]);
        Vector3 topRight = sheet.InverseTransformPoint(corners[2]);
        Vector2 size = (Vector2)(topRight - bottomLeft);
        var glyphUvs = new List<Vector2>();
        var paperUvs = new List<Vector2>();
        var colors = new List<Color32>();
        var triangles = new List<int>();
        var quad = new Vector3[4];
        Font font = MenuUi.NotebookFont;
        flat.Clear();

        foreach (Text label in page.GetComponentsInChildren<Text>())
        {
            if (label.font != font || label.canvasRenderer.cull || string.IsNullOrEmpty(label.text)) continue;
            var generator = label.cachedTextGenerator;
            generator.Populate(label.text, label.GetGenerationSettings(label.rectTransform.rect.size));
            var vertices = generator.verts;
            if (vertices.Count < 4) continue;

            float units = 1f / label.pixelsPerUnit;
            Vector2 first = (Vector2)vertices[0].position * units;
            Vector3 offset = label.PixelAdjustPoint(first) - first;
            Matrix4x4 toSheet = sheet.worldToLocalMatrix * label.transform.localToWorldMatrix;
            for (int i = 0; i + 3 < vertices.Count; i += 4)
            {
                for (int corner = 0; corner < 4; corner++)
                    quad[corner] = toSheet.MultiplyPoint3x4(vertices[i + corner].position * units + offset);
                if (quad[2].x < bottomLeft.x || quad[0].x > topRight.x ||
                    quad[0].y < bottomLeft.y || quad[2].y > topRight.y) continue;

                int start = flat.Count;
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector3 point = quad[corner];
                    flat.Add(backFace ? new Vector3(-point.x, point.y, InkOffset) : new Vector3(point.x, point.y, -InkOffset));
                    glyphUvs.Add(vertices[i + corner].uv0);
                    paperUvs.Add(new Vector2((point.x - bottomLeft.x) / size.x, (point.y - bottomLeft.y) / size.y));
                    colors.Add(label.color);
                }
                triangles.Add(start);
                triangles.Add(start + 1);
                triangles.Add(start + 2);
                // The X reflection on the back reverses the winding before the turn.
                triangles.Add(start);
                triangles.Add(start + 2);
                triangles.Add(start + 3);
            }
        }

        mesh.Clear();
        mesh.SetVertices(flat);
        mesh.SetUVs(0, glyphUvs);
        mesh.SetUVs(1, paperUvs);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        bent = new Vector3[flat.Count];
        material.mainTexture = font.material.mainTexture;
        renderer.enabled = flat.Count > 0;
    }

    public void Bend(JournalBookVisual.PageCurl curl)
    {
        if (renderer == null || !renderer.enabled) return;
        for (int i = 0; i < flat.Count; i++)
            bent[i] = curl.Bend(flat[i]);
        mesh.vertices = bent;
        mesh.RecalculateBounds();
    }

    public void Hide()
    {
        if (renderer != null) renderer.enabled = false;
    }

    public void Dispose()
    {
        UnityEngine.Object.Destroy(mesh);
        UnityEngine.Object.Destroy(material);
    }
}
