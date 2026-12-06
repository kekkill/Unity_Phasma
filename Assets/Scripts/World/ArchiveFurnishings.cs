using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

// Each room is one mesh in scene-local metres. Collision and navigation live in the scene.
public sealed class ArchiveFurnishings : MonoBehaviour
{
    [SerializeField] private TextAsset roomMeshes;
    [SerializeField] private Material furnitureAtlas;
    private readonly List<Mesh> meshes = new();

    private void Awake()
    {
        if (roomMeshes == null || furnitureAtlas == null) return;

        using var buffer = new MemoryStream(roomMeshes.bytes, false);
        using var reader = new BinaryReader(buffer);
        if (reader.ReadInt32() != 1)
        {
            Debug.LogError("Unsupported Archive furnishings mesh version.", this);
            return;
        }

        int roomCount = reader.ReadInt32();
        for (int room = 0; room < roomCount; room++)
        {
            string roomName = reader.ReadString();
            int vertexCount = reader.ReadInt32();
            int indexCount = reader.ReadInt32();
            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uv = new Vector2[vertexCount];
            var triangles = new int[indexCount];

            for (int i = 0; i < vertexCount; i++)
            {
                vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            }
            for (int i = 0; i < indexCount; i++) triangles[i] = reader.ReadInt32();

            var mesh = new Mesh { name = roomName };
            if (vertexCount > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            meshes.Add(mesh);

            var roomVisual = new GameObject(roomName, typeof(MeshFilter), typeof(MeshRenderer));
            roomVisual.transform.SetParent(transform, false);
            roomVisual.GetComponent<MeshFilter>().sharedMesh = mesh;
            roomVisual.GetComponent<MeshRenderer>().sharedMaterial = furnitureAtlas;
        }
    }

    private void OnDestroy()
    {
        foreach (Mesh mesh in meshes) Destroy(mesh);
    }
}
