namespace Parkiny.Client.Modules.ParkingBuilder.Canvas;

/// <summary>
/// The tools of the "DESSINER" panel in mockup 5's order, with their keyboard letters (V, P, Z, A, E).
/// The letters are keys, the same in French and English; the tool names come from the resources
/// (<c>Builder_Tool_*</c>).
/// </summary>
public static class EditorTools
{
    public static readonly IReadOnlyList<(EditorTool Tool, char Key)> All =
    [
        (EditorTool.Select, 'V'),
        (EditorTool.Space, 'P'),
        (EditorTool.Zone, 'Z'),
        (EditorTool.Aisle, 'A'),
        (EditorTool.Entrance, 'E'),
    ];

    /// <summary>The tool of a key, case-insensitive; null for any other key.</summary>
    public static EditorTool? FromKey(char key)
    {
        var upper = char.ToUpperInvariant(key);
        foreach (var (tool, letter) in All)
        {
            if (letter == upper)
            {
                return tool;
            }
        }

        return null;
    }
}
