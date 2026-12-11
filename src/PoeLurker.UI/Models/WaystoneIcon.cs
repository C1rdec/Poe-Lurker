namespace PoeLurker.UI.Models;

public sealed record WaystoneIcon(string Id, string Label, string Data, bool CanAssign = true)
{
    private static readonly WaystoneIcon[] Catalog =
    [
        new("shield", "Shield", IconPackData.Shield),
        new("target", "Target", IconPackData.Target),
        new("group", "Group", IconPackData.Group),
        new("gem", "Gem", IconPackData.SkillGem),
        new("skill-tree", "Skill Tree", IconPackData.PassiveSkillTree),
        new("reset", "Reset", IconPackData.Reset),
        new("waveform", "Waveform", IconPackData.CustomSound),
        new("grid", "Grid", IconPackData.Quad),
        new("chaos", "Chaos", IconPackData.Chaos, CanAssign: false),
        new("cold", "Cold", IconPackData.Cold, CanAssign: false),
        new("lightning", "Lightning", IconPackData.Lightning, CanAssign: false),
    ];

    public static IReadOnlyList<WaystoneIcon> Available { get; } = Catalog.Where(icon => icon.CanAssign).ToArray();

    public static WaystoneIcon Find(string id) => Catalog.FirstOrDefault(icon => icon.Id == id);
}
