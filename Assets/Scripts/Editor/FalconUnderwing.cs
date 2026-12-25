using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Prepara el modelo del halcón al importarlo. En el FBX original, las plumas de las alas y la cola son una lámina
/// de una sola cara que no se ve desde abajo: aquí se añade la cara inferior como segunda submalla, con su propio
/// material (Falcon_Under). También se afina la silueta para que parezca un halcón peregrino.
/// </summary>
public class FalconUnderwing : AssetPostprocessor
{
    public override uint GetVersion() => 5;

    void OnPostprocessModel(GameObject root)
    {
        if (!assetPath.EndsWith("/Falcon.fbx")) return;
        foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>()) AddUnderside(smr.sharedMesh);
        foreach (var t in root.GetComponentsInChildren<Transform>()) Reshape(t);
    }

    // La animación tuerce el pico y fija la escala de plumas y ojos: se quitan esas curvas para que valga lo de Reshape().
    void OnPostprocessAnimation(GameObject root, AnimationClip clip)
    {
        if (!assetPath.EndsWith("/Falcon.fbx")) return;
        foreach (var b in AnimationUtility.GetCurveBindings(clip))
            if (b.path.EndsWith("beak.001.T") || ((b.path.Contains("_feather") || b.path.Contains("eye.")) && b.propertyName.StartsWith("m_LocalScale"))) AnimationUtility.SetEditorCurve(clip, b, null);
    }

    // Silueta de peregrino: cola estrecha, puntas de las alas más largas y pico recto.
    static void Reshape(Transform t)
    {
        switch (t.name)
        {
            case "t_feather.L": case "t_feather.R": t.localScale = Vector3.Scale(t.localScale, new Vector3(.84f, 1.08f, 1f)); break;
            case "w_feather.002.L": case "w_feather.002.R": t.localScale = Vector3.Scale(t.localScale, new Vector3(1f, 1.4f, 1f)); break;
            case "eye.L": case "eye.R": t.localScale *= 1.08f; break; // cierra el hueco alrededor del ojo
            case "beak.001.T": t.localRotation *= Quaternion.Euler(0f, 351.9f, 346.86f); break;
        }
    }

    // Un punto (UV, con v desde arriba) dentro de cada isla de una sola cara: plumas de las alas y abanico de la cola.
    static readonly Vector2[] SheetSeeds = { new Vector2(.586f, .684f), new Vector2(.869f, .244f) };

    // Marca los triángulos cuya isla de UV contiene alguno de esos puntos.
    static bool[] SheetTriangles(Vector2[] uv, int[] tris)
    {
        var parent = new int[uv.Length]; var first = new Dictionary<Vector2Int, int>();
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        for (int i = 0; i < uv.Length; i++)
        {
            parent[i] = i; var key = Vector2Int.RoundToInt(uv[i] * 4096f);
            if (first.TryGetValue(key, out int j)) parent[i] = Find(j); else first[key] = i;
        }
        for (int i = 0; i < tris.Length; i += 3) { parent[Find(tris[i + 1])] = Find(tris[i]); parent[Find(tris[i + 2])] = Find(tris[i]); }
        float Cross(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
        var islands = new HashSet<int>();
        foreach (var s in SheetSeeds)
        {
            var p = new Vector2(s.x, 1f - s.y);
            for (int i = 0; i < tris.Length; i += 3)
            {
                float a = Cross(uv[tris[i]], uv[tris[i + 1]], p), b = Cross(uv[tris[i + 1]], uv[tris[i + 2]], p), c = Cross(uv[tris[i + 2]], uv[tris[i]], p);
                if ((a >= 0 && b >= 0 && c >= 0) || (a <= 0 && b <= 0 && c <= 0)) { islands.Add(Find(tris[i])); break; }
            }
        }
        var hit = new bool[tris.Length / 3];
        for (int i = 0; i < hit.Length; i++) hit[i] = islands.Contains(Find(tris[i * 3]));
        return hit;
    }

    static void AddUnderside(Mesh mesh)
    {
        var uv = mesh.uv; var tris = mesh.triangles; var pos = mesh.vertices; var nrm = mesh.normals; var tan = mesh.tangents; var bw = mesh.boneWeights;
        var P = new List<Vector3>(pos); var N = new List<Vector3>(nrm); var T = new List<Vector4>(tan); var U = new List<Vector2>(uv); var B = new List<BoneWeight>(bw);
        var sheet = SheetTriangles(uv, tris); var map = new Dictionary<int, int>(); var under = new List<int>();
        int Copy(int i)
        {
            if (map.TryGetValue(i, out int k)) return k;
            map[i] = k = P.Count; P.Add(pos[i]); N.Add(-nrm[i]); if (tan.Length > 0) T.Add(tan[i]); U.Add(uv[i]); B.Add(bw[i]); return k;
        }
        for (int i = 0; i < tris.Length; i += 3)
        {
            if (!sheet[i / 3]) continue;
            under.Add(Copy(tris[i])); under.Add(Copy(tris[i + 2])); under.Add(Copy(tris[i + 1]));
        }
        mesh.SetVertices(P); mesh.SetNormals(N); if (tan.Length > 0) mesh.SetTangents(T); mesh.SetUVs(0, U); mesh.boneWeights = B.ToArray();
        mesh.subMeshCount = 2; mesh.SetTriangles(tris, 0); mesh.SetTriangles(under, 1);
    }
}
