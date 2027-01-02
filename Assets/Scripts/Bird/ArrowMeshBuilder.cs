using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Flecha 3D con el sombreado "horneado": la coordenada U de cada vértice guarda cuánta luz recibe esa cara y se lee en una
/// rampa de gris a blanco. Así tiene volumen con un shader Unlit, sin depender de la iluminación de la escena.
/// </summary>
public sealed class ArrowMeshBuilder
{
    private const int Segments = 24;
    private const float Tail = -0.5f, Tip = 0.5f;
    private static readonly Vector3 Light = new Vector3(-0.35f, 0.85f, 0.4f).normalized; // en el espacio de la flecha (y = arriba)

    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Vector2> uvs = new List<Vector2>();
    private readonly List<int> triangles = new List<int>();

    /// <summary>
    /// Flecha de longitud 1 a lo largo de +Z: cuerpo cilíndrico detrás (desde z = -0.5) y punta cónica delante
    /// (hasta z = +0.5), todo cerrado: tapa trasera del cilindro y anillo en la base del cono.
    /// </summary>
    public static Mesh Build(float headLength, float headRadius, float shaftRadius)
    {
        var builder = new ArrowMeshBuilder();
        builder.AddArrow(Tip - headLength, headLength, headRadius, shaftRadius);

        Mesh mesh = new Mesh { name = "DirectionArrow3D" };
        mesh.SetVertices(builder.vertices);
        mesh.SetUVs(0, builder.uvs);
        mesh.SetTriangles(builder.triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>Rampa de sombreado que lee la malla, de <paramref name="dark"/> (cara en sombra) a blanco (de cara a la luz).</summary>
    public static Texture2D BuildShadingRamp(float dark)
    {
        const int width = 64;
        Texture2D texture = new Texture2D(width, 1, TextureFormat.RGBA32, false)
        {
            name = "ArrowShadingRamp",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color32[] pixels = new Color32[width];
        for (int i = 0; i < width; i++)
        {
            byte grey = (byte)Mathf.RoundToInt(Mathf.Lerp(dark, 1f, i / (width - 1f)) * 255f);
            pixels[i] = new Color32(grey, grey, grey, 255);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void AddArrow(float headBase, float headLength, float headRadius, float shaftRadius)
    {
        float slope = headRadius / headLength; // inclinación de la normal del cono hacia la punta
        float back = Shade(Vector3.back) * 0.85f;
        for (int i = 0; i < Segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / Segments, a1 = (i + 1) * Mathf.PI * 2f / Segments, middle = (a0 + a1) * 0.5f;

            // Punta: lateral del cono (normales suaves -> sombreado continuo)
            AddTriangle(Ring(a0, headRadius, headBase), Ring(a1, headRadius, headBase), new Vector3(0f, 0f, Tip),
                        Shade(ConeNormal(a0, slope)), Shade(ConeNormal(a1, slope)), Shade(ConeNormal(middle, slope)));

            // Anillo trasero de la punta (entre el borde del cono y el cuerpo), mirando hacia atrás
            AddTriangle(Ring(a0, shaftRadius, headBase), Ring(a1, headRadius, headBase), Ring(a0, headRadius, headBase), back, back, back);
            AddTriangle(Ring(a0, shaftRadius, headBase), Ring(a1, shaftRadius, headBase), Ring(a1, headRadius, headBase), back, back, back);

            // Cuerpo cilíndrico
            float s0 = Shade(ConeNormal(a0, 0f)), s1 = Shade(ConeNormal(a1, 0f));
            AddTriangle(Ring(a0, shaftRadius, Tail), Ring(a1, shaftRadius, Tail), Ring(a1, shaftRadius, headBase), s0, s1, s1);
            AddTriangle(Ring(a0, shaftRadius, Tail), Ring(a1, shaftRadius, headBase), Ring(a0, shaftRadius, headBase), s0, s1, s0);

            // Tapa trasera del cuerpo
            AddTriangle(new Vector3(0f, 0f, Tail), Ring(a1, shaftRadius, Tail), Ring(a0, shaftRadius, Tail), back, back, back);
        }
    }

    private void AddTriangle(Vector3 a, Vector3 b, Vector3 c, float shadeA, float shadeB, float shadeC)
    {
        int first = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c);
        uvs.Add(new Vector2(shadeA, 0.5f)); uvs.Add(new Vector2(shadeB, 0.5f)); uvs.Add(new Vector2(shadeC, 0.5f));
        triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
    }

    private static Vector3 Ring(float angle, float radius, float z) => new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, z);

    private static Vector3 ConeNormal(float angle, float slope) =>
        new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), slope).normalized;

    /// <summary>0 = cara en sombra, 1 = cara de cara a la luz (con algo de luz ambiente).</summary>
    private static float Shade(Vector3 normal) => Mathf.Clamp01(0.15f + 0.85f * Mathf.Max(0f, Vector3.Dot(normal, Light)));
}
