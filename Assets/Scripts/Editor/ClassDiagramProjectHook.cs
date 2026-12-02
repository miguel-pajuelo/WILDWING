using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Unity regenera Assembly-CSharp.csproj cada vez que cambian los scripts y borra lo que se añada a mano.
/// Este hook vuelve a meter el diagrama de clases (Docs/WildwingUML.cd) en el proyecto para poder abrirlo
/// con el Class Designer de Visual Studio.
/// </summary>
public class ClassDiagramProjectHook : AssetPostprocessor
{
    private const string DiagramPath = "Docs\\WildwingUML.cd";

    private static string OnGeneratedCSProject(string path, string content)
    {
        if (!Path.GetFileName(path).Equals("Assembly-CSharp.csproj")) return content;
        if (content.Contains(DiagramPath)) return content;

        string item = "  <ItemGroup>\n    <None Include=\"" + DiagramPath + "\" />\n  </ItemGroup>\n";
        int idx = content.LastIndexOf("</Project>");
        return idx < 0 ? content : content.Insert(idx, item);
    }
}
