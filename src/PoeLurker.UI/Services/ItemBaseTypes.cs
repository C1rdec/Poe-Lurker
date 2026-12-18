namespace PoeLurker.UI.Services;

using System.Text.Json;
using System.Text.Json.Serialization;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;

internal static class ItemBaseTypes
{
    private static readonly Lazy<ItemData> Data = new(Load);
    private static readonly Lazy<string[]> BuildAttributeClasses = new(() => AttributeBases
        .Select(item => item.ItemClass)
        .Where(itemClass => itemClass is not ("Bucklers" or "Crest Shields" or "Foci" or "Targes" or "Tower Shields"))
        .Distinct().Order(StringComparer.Ordinal).ToArray());
    internal static IReadOnlyList<BaseType> All => Data.Value.BaseTypes;
    internal static IReadOnlyList<string> ItemClasses => Data.Value.ItemClasses;
    internal static IEnumerable<string> WeaponClasses => Data.Value.WeaponClasses.Keys.Order(StringComparer.Ordinal);
    internal static IEnumerable<BaseType> Weapons => All.Where(item => item.IsWeapon);
    internal static IReadOnlyList<string> AttributeItemClasses => BuildAttributeClasses.Value;
    private static IEnumerable<BaseType> AttributeBases => All.Where(item => item.ItemClass is
        "Body Armours" or "Boots" or "Gloves" or "Helmets" or "Bucklers" or "Crest Shields" or "Foci" or "Targes" or "Tower Shields");

    internal static string GetSelectedWeaponClass(Build build, string weaponClassOverride)
    {
        if (weaponClassOverride != null)
        {
            return WeaponClasses.Contains(weaponClassOverride) ? weaponClassOverride : null;
        }

        foreach (var (name, isMagic) in build.EquippedWeapons)
        {
            var weapon = Weapons.FirstOrDefault(item => item.Name == name);
            if (weapon == null && isMagic)
            {
                weapon = Weapons.Where(item => $" {name} ".Contains($" {item.Name} ", StringComparison.Ordinal))
                    .OrderByDescending(item => item.Name.Length).FirstOrDefault();
            }

            if (weapon != null)
            {
                return weapon.ItemClass;
            }
        }

        return null;
    }

    internal static string GetWeaponRule(string weaponClass)
    {
        const int campaignEnd = 67;
        const int upgradeGrace = 2;
        var tiers = Weapons.Where(item => item.ItemClass == weaponClass && item.RequiredLevel < campaignEnd)
            .GroupBy(item => item.RequiredLevel.Value)
            .OrderBy(tier => tier.Key)
            .ToArray();
        if (tiers.Length == 0)
        {
            return null;
        }

        var rules = new List<string>();
        for (var i = 0; i < tiers.Length - 1; i++)
        {
            var hideFrom = tiers[i + 1].Key + upgradeGrace;
            if (hideFrom < campaignEnd)
            {
                rules.Add($"Hide\n    Class == \"{weaponClass}\"\n    BaseType == {QuoteNames(tiers[i])}\n    Rarity < Unique\n    AreaLevel >= {hideFrom}");
            }
        }

        rules.Add($"Show\n    Class == \"{weaponClass}\"\n    Rarity < Unique\n    AreaLevel < {campaignEnd}\n    BaseType == {QuoteNames(tiers.SelectMany(tier => tier))}\n    SetBorderColor {FilterText.DefaultShowBorderColor}");
        return string.Join("\n\n", rules);
    }

    internal static string GetBuildRule(Build build, string itemClass)
    {
        var preferredAttributes = build?.PreferredAttributes;
        if (preferredAttributes == null || preferredAttributes.Count == 0)
        {
            return null;
        }

        var dominantAttribute = Enum.Parse<ItemAttribute>(preferredAttributes[0]);
        var preferredCombination = Enum.Parse<ItemAttribute>(string.Join(", ", preferredAttributes));
        var matches = AttributeBases.Where(item => item.AttributeRequirements?.Any(attributes =>
            attributes == dominantAttribute || attributes == preferredCombination) == true).ToArray();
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

    private static string QuoteNames(IEnumerable<BaseType> items) => string.Join(' ', items.Select(item => $"\"{item.Name}\""));

    private static ItemData Load()
    {
        using var stream = typeof(ItemBaseTypes).Assembly.GetManifestResourceStream("PoeLurker.UI.Assets.Filter.ItemData.json");
        return JsonSerializer.Deserialize<ItemData>(stream, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
    }

    private sealed record ItemData(string[] ItemClasses, Dictionary<string, WeaponHandedness> WeaponClasses, BaseType[] BaseTypes);

    [JsonConverter(typeof(JsonStringEnumConverter<WeaponHandedness>))]
    internal enum WeaponHandedness
    {
        None = 0,
        OneHanded = 1,
        TwoHanded = 2,
    }

    [Flags]
    [JsonConverter(typeof(JsonStringEnumConverter<ItemAttribute>))]
    internal enum ItemAttribute
    {
        None = 0,
        Str = 1,
        Dex = 2,
        Int = 4,
    }

    internal sealed record BaseType(string Name, string ItemClass, ItemAttribute[] AttributeRequirements, int? RequiredLevel)
    {
        internal WeaponHandedness Handedness => ItemClass == null ? WeaponHandedness.None : Data.Value.WeaponClasses.GetValueOrDefault(ItemClass);

        internal bool IsWeapon => Handedness != WeaponHandedness.None;
    }
}
