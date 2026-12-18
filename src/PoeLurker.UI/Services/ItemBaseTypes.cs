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

    internal static string GetBuildRule(Build build, string itemClass)
    {
        if (build?.DominantAttribute == null)
        {
            return null;
        }

        var preferredAttributes = build.PreferredAttributes;
        var candidates = All.Where(item => item.ItemClass != null && (itemClass == null || item.ItemClass == itemClass));
        var dominantAttribute = preferredAttributes[0];
        var matches = candidates.Where(item => GetAttributeOptions(item).Any(attributes =>
            attributes.Length == 1
                ? attributes[0] == dominantAttribute
                : attributes.Length == preferredAttributes.Count && attributes.All(preferredAttributes.Contains)));
        var names = QuoteNames(matches);
        if (names.Length == 0)
        {
            return null;
        }

        return itemClass == null
            ? $"Show\n    BaseType == {names}\n    Rarity >= Magic\n    SetBorderColor 80 235 210"
            : $"Show\n    Class == \"{itemClass}\"\n    BaseType == {names}\n    Rarity >= Magic\n    SetBorderColor {FilterText.DefaultShowBorderColor}";
    }

    private static IEnumerable<string[]> GetAttributeOptions(BaseType item) => item.Category.Split(" or ")
        .Select(requirement => requirement.Split(" + "));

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
