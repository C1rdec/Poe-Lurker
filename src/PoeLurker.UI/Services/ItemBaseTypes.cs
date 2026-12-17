namespace PoeLurker.UI.Services;

using System.IO;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;

internal static class ItemBaseTypes
{
    private static readonly Lazy<BaseType[]> BaseTypes = new(Load);
    private static readonly Lazy<string[]> ItemClasses = new(() => All.Where(item => item.ItemClass != null)
        .Select(item => item.ItemClass).Distinct().Order(StringComparer.Ordinal).ToArray());
    internal static IReadOnlyList<BaseType> All => BaseTypes.Value;
    internal static IReadOnlyList<string> AttributeItemClasses => ItemClasses.Value;

    internal static string GetBuildRule(SkillTreeInformation tree, string itemClass)
    {
        if (tree?.DominantTravelAttribute is not { } attribute)
        {
            return null;
        }

        if (itemClass == null)
        {
            var names = QuoteNames(All.Where(item => item.ItemClass != null && item.Category == attribute));
            return names.Length == 0 ? null : $"Show\n    BaseType == {names}\n    Rarity >= Magic\n    SetBorderColor 80 235 210";
        }

        var bestMatches = All.Where(item => item.ItemClass == itemClass)
            .GroupBy(item => item.Category.Split(" or ")
                .Select(requirement => requirement.Split(" + "))
                .Max(attributes => (double)attributes.Count(tree.TravelAttributes.Contains) / attributes.Length))
            .Where(group => group.Key > 0)
            .MaxBy(group => group.Key);
        return bestMatches == null
            ? null
            : $"Show\n    Class == \"{itemClass}\"\n    BaseType == {QuoteNames(bestMatches)}\n    Rarity >= Magic\n    SetBorderColor {FilterText.DefaultShowBorderColor}";
    }

    private static string QuoteNames(IEnumerable<BaseType> items) => string.Join(' ', items.Select(item => $"\"{item.Name}\""));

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
            var itemClass = fields.ElementAtOrDefault(2);
            items.Add(new BaseType(fields[0], category, itemClass));
        }

        return items.ToArray();
    }

    internal sealed record BaseType(string Name, string Category, string ItemClass);
}
