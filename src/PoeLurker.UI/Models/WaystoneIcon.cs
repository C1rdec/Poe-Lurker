namespace PoeLurker.UI.Models;

using System.Globalization;
using System.Windows.Media;

public sealed record WaystoneIcon(string Id, string Label, string Data)
{
    public static IReadOnlyList<WaystoneIcon> Available { get; } =
    [
        new("waystone-seal", "Waystone Seal", Outline(
            "M8 3h8l4 5-2 9-6 4-6-4-2-9 4-5Z",
            "M12 8l3 4-3 4-3-4 3-4Z")),
        new("lurkers-eye", "Lurker’s Eye", Outline(
            "M3 16 8 7l4-3 4 3 5 9M5 16q7-8 14 0-7 6-14 0Z",
            "M10.5 15.5a1.5 1.5 0 1 0 3 0a1.5 1.5 0 1 0-3 0Z")),
        new("iron-ward", "Iron Ward", Outline(
            "M5 4h14v7c0 4-2.5 7-7 9-4.5-2-7-5-7-9V4ZM12 8v7")),
        new("split-volley", "Split Volley", Outline(
            "M10 17 4 11m0 4v-4h4M12 14V4m-3 3 3-3 3 3m-1 10 6-6m-4 0h4v4")),
        new("quickstep", "Quickstep", Outline("M4 6l6 6-6 6m9-12 6 6-6 6")),
        new("storm-mark", "Storm Mark", "M13 2 5 14h6l-1 8 9-12h-6l1-8Z"),
        new("snare-ring", "Snare Ring", Outline(
            "M6 12a6 6 0 1 0 12 0a6 6 0 1 0-12 0ZM9 3l3 3 3-3m6 6-3 3 3 3m-6 6-3-3-3 3m-6-6 3-3-3-3")),
        new("pack-knot", "Pack Knot",
            "M8.5 6.5a3.5 3.5 0 1 0 7 0a3.5 3.5 0 1 0-7 0Z " +
            "M3 15.5a3.5 3.5 0 1 0 7 0a3.5 3.5 0 1 0-7 0Z " +
            "M14 15.5a3.5 3.5 0 1 0 7 0a3.5 3.5 0 1 0-7 0Z"),
        new("loot-cache", "Loot Cache", Outline(
            "M4 19v-7a5 5 0 0 1 5-5h6a5 5 0 0 1 5 5v7H4ZM4 12h16M10 12v3h4v-3")),
        new("sundering-blade", "Sundering Blade", Outline(
            "M8 13 16 5l4-1-1 4-8 8M6 11l7 7M9.5 14.5 4 20M5 6h4M7 4v4")),
    ];

    public static WaystoneIcon Find(string id)
    {
        // Keep saved character assignments readable without rewriting them on load.
        var currentId = id switch
        {
            "gem" => "waystone-seal",
            "chaos" => "lurkers-eye",
            "shield" => "iron-ward",
            "target" => "split-volley",
            "reset" => "quickstep",
            "waveform" or "lightning" => "storm-mark",
            "skill-tree" or "cold" => "snare-ring",
            "group" => "pack-knot",
            "grid" => "loot-cache",
            _ => id,
        };

        return Available.FirstOrDefault(icon => icon.Id == currentId);
    }

    // IconPack renders filled paths. Expand the SVG strokes once when loading the catalog.
    private static string Outline(string strokes, string fill = null)
    {
        var pen = new Pen(Brushes.Black, 2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        var outline = Geometry.Parse(strokes).GetWidenedPathGeometry(pen, 0.05, ToleranceType.Absolute);
        var geometry = fill == null
            ? outline
            : Geometry.Combine(outline, Geometry.Parse(fill), GeometryCombineMode.Union, null);
        return geometry.ToString(CultureInfo.InvariantCulture);
    }
}
