namespace PoeLurker.UI.Services;

using System.IO;
using PoeLurker.Core.Models;

internal static class ItemBaseTypes
{
    private static readonly Lazy<BaseType[]> BaseTypes = new(Load);
    internal static IReadOnlyList<BaseType> All => BaseTypes.Value;

    internal static string GetBuildRule(Build build)
    {
        if (build?.SelectedSkillTree?.DominantTravelAttribute is not { } attribute)
        {
            return null;
        }

        var names = All.Where(item => item.IsGear && item.Category == attribute).Select(item => $"\"{item.Name}\"");
        var condition = string.Join(' ', names);
        return condition.Length == 0 ? null : $"Show\n    BaseType == {condition}\n    Rarity >= Magic\n    SetBorderColor 90 145 135";
    }

    private static BaseType[] Load()
    {
        using var stream = typeof(ItemBaseTypes).Assembly.GetManifestResourceStream("PoeLurker.UI.Assets.Filter.BaseTypes.txt");
        using var reader = new StreamReader(stream);
        var items = new List<BaseType>();
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var fields = line.Split('\t', 3);
            var category = fields.ElementAtOrDefault(1);
            var isGear = fields.ElementAtOrDefault(2) == "Gear";
            items.Add(new BaseType(fields[0], category, isGear));
        }

        return items.ToArray();
    }

    internal sealed record BaseType(string Name, string Category, bool IsGear);
}
