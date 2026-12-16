#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.Rendering;

// Read the gameplay collider directly. Only the short afterimage survives the hit marker.
internal sealed class CombatDebug
{
    internal static bool Visible;

    private readonly Color color;
    private Matrix4x4 contact;
    private float showUntil;
    private Mesh box;
    private Material material;

    internal CombatDebug(Color color) => this.color = color;

    private static Matrix4x4 BoxMatrix(BoxCollider source) =>
        source.transform.localToWorldMatrix * Matrix4x4.TRS(source.center, Quaternion.identity, source.size);

    internal void MarkContact(BoxCollider source)
    {
        contact = BoxMatrix(source);
        showUntil = Time.time + 0.15f;
    }

    internal void DrawBlade(BoxCollider source)
    {
        if (!Visible || source == null)
            return;

        if (source.enabled)
            DrawCollider(source);
        else if (Time.time < showUntil)
            Draw(contact);
    }

    internal void DrawCollider(BoxCollider source)
    {
        if (Visible)
            Draw(BoxMatrix(source));
    }

    private void Draw(Matrix4x4 matrix)
    {
        if (box == null)
        {
            material = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave, color = color };
            box = BuildBox();
        }
        var parameters = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
        Graphics.RenderMesh(parameters, box, 0, matrix);
        Graphics.RenderMesh(parameters, box, 1, matrix);
    }

    private static Mesh BuildBox()
    {
        var mesh = new Mesh { name = "Equipment debug box", hideFlags = HideFlags.HideAndDontSave };
        // Separate vertices let the outline stay opaque over translucent faces.
        var vertices = new Vector3[16];
        var colors = new Color[16];
        for (int i = 0; i < 8; ++i)
        {
            vertices[i] = vertices[i + 8] = new Vector3((i & 1) - 0.5f, ((i >> 1) & 1) - 0.5f, (i >> 2) - 0.5f);
            colors[i] = new Color(1f, 1f, 1f, 0.19f);
            colors[i + 8] = Color.white;
        }
        mesh.vertices = vertices;
        mesh.colors = colors;
        mesh.subMeshCount = 2;
        mesh.SetIndices(new[] {
            0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6,
            0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7,
            0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5
        }, MeshTopology.Triangles, 0);
        mesh.SetIndices(new[] {
            8, 9, 9, 11, 11, 10, 10, 8, 12, 13, 13, 15, 15, 14, 14, 12,
            8, 12, 9, 13, 10, 14, 11, 15
        }, MeshTopology.Lines, 1);
        return mesh;
    }

    internal void Release()
    {
        Object.Destroy(box);
        Object.Destroy(material);
        showUntil = 0f;
    }
}
#endif
