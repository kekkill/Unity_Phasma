using System.Collections.Generic;
using UnityEngine;

public sealed class BookWritingVisual : MonoBehaviour
{
    // Each group lists pen movements within a letter on a 4 by 6 grid.
    // Slashes lift the pen to start a separate stroke.
    private static readonly string[][] Messages =
    {
        new[] { "06 46/26 20", "00 06 40 46", "06 40/00 46", "10 00 06 46 40 10" }, // ТИХО
        new[] { "06 22 46/22 10 00", "00 06 40 46/17 28 37", "00 01 13 16 36 31 41 40/01 41", "00 06 40 46" }, // УЙДИ
        new[] { "00 06 46 40", "00 06 46 43 03", "10 00 06 46 40 10", "06 03 43 46/43 40", "06 00 40 43 03" } // ПРОЧЬ
    };

    [SerializeField] private MeshFilter ink;
    [SerializeField] private Transform pen;
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<int> indices = new List<int>();
    private readonly List<Vector2> starts = new List<Vector2>();
    private readonly List<Vector2> ends = new List<Vector2>();
    private Mesh mesh;
    private float elapsed;
    private float duration;
    private float inkWidth;
    private int completed;
    private bool writing;

    private void Awake()
    {
        mesh = new Mesh { name = "Ghost handwriting" };
        mesh.MarkDynamic();
        ink.sharedMesh = mesh;
        pen.gameObject.SetActive(false);
    }

    public void Write(float anger)
    {
        int band = anger >= 70f ? 2 : anger >= 35f ? 1 : 0;
        string[] letters = Messages[band];
        starts.Clear();
        ends.Clear();
        for (int letter = 0; letter < letters.Length; letter++)
            foreach (string stroke in letters[letter].Split('/'))
            {
                string[] points = stroke.Split(' ');
                for (int i = 1; i < points.Length; i++)
                {
                    starts.Add(PagePoint(points[i - 1], letter, band));
                    ends.Add(PagePoint(points[i], letter, band));
                }
            }

        inkWidth = 0.0007f + 0.00025f * band;
        elapsed = 0f;
        duration = 3.2f - 0.45f * band;
        completed = 0;
        writing = true;
        ResetInk();
        pen.gameObject.SetActive(true);
        RenderStroke(0f);
    }

    private static Vector2 PagePoint(string point, int letter, int band)
    {
        float step = band == 2 ? 0.0095f : 0.0105f;
        float x = 0.027f + letter * step + (point[0] - '0') * step * 0.19f;
        float z = 0.020f + (point[1] - '0') * 0.0032f + ((letter % 2 == 0 ? 1f : -1f) * band * 0.0014f);
        return new Vector2(x, z);
    }

    private void Update()
    {
        if (!writing) return;
        elapsed += Time.deltaTime;
        RenderStroke(Mathf.Clamp01(elapsed / duration) * starts.Count);
    }

    private void RenderStroke(float cursor)
    {
        int segment = Mathf.Min(Mathf.FloorToInt(cursor), starts.Count);
        if (vertices.Count > completed * 4)
        {
            vertices.RemoveRange(completed * 4, 4);
            indices.RemoveRange(completed * 6, 6);
        }
        while (completed < segment)
        {
            AddStroke(starts[completed], ends[completed]);
            completed++;
        }

        if (segment < starts.Count)
        {
            Vector2 point = Vector2.Lerp(starts[segment], ends[segment], cursor - segment);
            AddStroke(starts[segment], point);
            pen.localPosition = new Vector3(point.x, 0.0132f, point.y);
        }
        else
        {
            pen.gameObject.SetActive(false);
            writing = false;
        }
        mesh.SetVertices(vertices);
        mesh.SetTriangles(indices, 0);
    }

    private void AddStroke(Vector2 from, Vector2 to)
    {
        Vector2 along = to - from;
        Vector2 side = new Vector2(-along.y, along.x).normalized * inkWidth;
        int offset = vertices.Count;
        vertices.Add(InkPoint(from - side));
        vertices.Add(InkPoint(from + side));
        vertices.Add(InkPoint(to + side));
        vertices.Add(InkPoint(to - side));
        indices.Add(offset);
        indices.Add(offset + 1);
        indices.Add(offset + 2);
        indices.Add(offset);
        indices.Add(offset + 2);
        indices.Add(offset + 3);
    }

    private static Vector3 InkPoint(Vector2 point) => new Vector3(point.x, 0.0126f, point.y);

    private void ResetInk()
    {
        vertices.Clear();
        indices.Clear();
        mesh.Clear();
    }

    private void OnDisable()
    {
        if (writing) RenderStroke(starts.Count);
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }
}
