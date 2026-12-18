namespace PoeLurker.UI.Services;

using System.IO;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;

internal static class ItemBaseTypes
{
    private static readonly Lazy<BaseType[]> BaseTypes = new(Load);
    private static readonly Lazy<string[]> ItemClasses = new(() => AttributeBases
        .Select(item => item.ItemClass)
        .Where(itemClass => itemClass is not ("Bucklers" or "Crest Shields" or "Foci" or "Targes" or "Tower Shields"))
        .Distinct().Order(StringComparer.Ordinal).ToArray());
    internal static IReadOnlyList<BaseType> All => BaseTypes.Value;
    internal static IReadOnlyList<string> AttributeItemClasses => ItemClasses.Value;
    private static IEnumerable<BaseType> AttributeBases => All.Where(item => item.ItemClass != null);

    internal static string GetBuildRule(Build build, string itemClass)
    {
        var preferredAttributes = build?.PreferredAttributes;
        if (preferredAttributes == null || preferredAttributes.Count == 0)
        {
            return null;
        }

        var dominantAttribute = preferredAttributes[0];
        var matches = AttributeBases.Where(item => GetAttributeOptions(item).Any(attributes =>
            attributes.Length == 1
                ? attributes[0] == dominantAttribute
                : attributes.Length == preferredAttributes.Count && attributes.All(preferredAttributes.Contains))).ToArray();
        var names = QuoteNames(matches);
        if (names.Length == 0)
        {
            return null;
        }

        var attributeRule = $"Show\n    BaseType == {names}\n    Rarity >= Magic\n    SetBorderColor 80 235 210";
        if (itemClass == null)
        {
            return attributeRule;
        }

        var classNames = QuoteNames(matches.Where(item => item.ItemClass == itemClass));
        if (classNames.Length == 0)
        {
            return attributeRule;
        }

        var classRule = $"Show\n    BaseType == {classNames}\n    Rarity >= Magic\n    SetBorderColor {FilterText.DefaultShowBorderColor}";
        return FilterText.Compose(classRule, attributeRule);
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
