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
        .Distinct().Order(StringComparer.Ordinal).ToArray());
    internal static IReadOnlyList<BaseType> All => Data.Value.BaseTypes;
    internal static IReadOnlyList<string> ItemClasses => Data.Value.ItemClasses;
    internal static IEnumerable<string> WeaponClasses => Data.Value.WeaponClasses.Keys.Order(StringComparer.Ordinal);
    internal static IEnumerable<BaseType> Weapons => All.Where(item => item.IsWeapon);
    internal static IReadOnlyList<string> AttributeItemClasses => BuildAttributeClasses.Value;
    private static IEnumerable<BaseType> AttributeBases => All.Where(item => item.ItemClass is
        "Body Armours" or "Boots" or "Gloves" or "Helmets");

    internal static string GetSelectedWeaponClass(Build build, string weaponClassOverride)
    {
        if (!build.IsImportedGuide && weaponClassOverride != null)
        {
            return WeaponClasses.Contains(weaponClassOverride) ? weaponClassOverride : null;
        }

        if (build.IsImportedGuide)
        {
            return build.ImportedGuide.InferWeaponClass(GetGuideVariantWeaponClass);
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

    private static string GetGuideVariantWeaponClass(ImportedGuideVariant variant)
    {
        foreach (var item in variant.Weapons)
        {
            var mapped = item.ItemClassSlug switch
            {
                "one-hand-sword" => "One Hand Swords",
                "two-hand-sword" => "Two Hand Swords",
                "one-hand-axe" => "One Hand Axes",
                "two-hand-axe" => "Two Hand Axes",
                "one-hand-mace" => "One Hand Maces",
                "two-hand-mace" => "Two Hand Maces",
                "bow" => "Bows",
                "crossbow" => "Crossbows",
                "dagger" => "Daggers",
                "claw" => "Claws",
                "flail" => "Flails",
                "quarterstaff" => "Quarterstaves",
                "sceptre" => "Sceptres",
                "spear" => "Spears",
                "staff" => "Staves",
                "talisman" => "Talismans",
                "trap" => "Traps",
                "wand" => "Wands",
                _ => null,
            };
            mapped ??= WeaponClasses.Contains(item.ItemClassSlug) ? item.ItemClassSlug : Weapons.FirstOrDefault(weapon => weapon.Name == item.Name)?.ItemClass;
            if (mapped != null && WeaponClasses.Contains(mapped))
            {
                return mapped;
            }
        }

        return null;
    }

    internal static IReadOnlyList<string> InferGuideAttributes(Build build)
        => build.ImportedGuide?.InferAttributes(GetGuideArmourVotes) ?? [];

    private static IReadOnlyDictionary<string, decimal> GetGuideArmourVotes(ImportedGuideVariant variant)
    {
        var votes = new Dictionary<string, decimal> { ["Str"] = 0, ["Dex"] = 0, ["Int"] = 0 };
        foreach (var item in variant.Armour)
        {
            var requirements = AttributeBases.FirstOrDefault(baseType => baseType.Name == item.Name)?.AttributeRequirements;
            if (requirements is not { Length: 1 })
            {
                continue;
            }

            var matching = new[] { ItemAttribute.Str, ItemAttribute.Dex, ItemAttribute.Int }
                .Where(attribute => requirements[0].HasFlag(attribute)).ToArray();
            foreach (var attribute in matching)
            {
                votes[attribute.ToString()] += 1m / matching.Length;
            }
        }

        return votes;
    }

    internal static string GetWeaponRule(string weaponClass)
    {
        const int campaignEnd = 67;
        const int endgameBaseLevel = 65;
        const int upgradeGrace = 2;
        var weapons = Weapons.Where(item => item.ItemClass == weaponClass).ToArray();
        var tiers = weapons.Where(item => item.RequiredLevel < endgameBaseLevel)
            .GroupBy(item => item.RequiredLevel.Value)
            .OrderBy(tier => tier.Key)
            .ToArray();

        var rules = new List<string>();
        for (var i = 0; i < tiers.Length - 1; i++)
        {
            var hideFrom = tiers[i + 1].Key + upgradeGrace;
            if (hideFrom < campaignEnd)
            {
                rules.Add($"Hide\n    BaseType == {QuoteNames(tiers[i])}\n    Rarity < Unique\n    AreaLevel >= {hideFrom}");
            }
        }

        if (tiers.Length > 0)
        {
            rules.Add($"Show\n    Rarity < Unique\n    AreaLevel < {campaignEnd}\n    BaseType == {QuoteNames(tiers.SelectMany(tier => tier))}\n    SetFontSize 45\n    SetBorderColor {FilterText.DefaultShowBorderColor}\n    Continue");
        }

        var endgameNames = QuoteNames(weapons.Where(item => item.RequiredLevel >= endgameBaseLevel));
        if (endgameNames.Length > 0)
        {
            rules.Add($"# End Game\nShow\n    Rarity < Unique\n    BaseType == {endgameNames}\n    SetFontSize 45\n    SetBorderColor {FilterText.DefaultShowBorderColor}\n    Continue");
        }

        return rules.Count == 0 ? null : string.Join("\n\n", rules);
    }

    internal static string GetAttributeRule(IReadOnlyList<string> preferredAttributes, string itemClass)
    {
        const int campaignEnd = 67;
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

        var attributeRule = $"Show\n    BaseType == {names}\n    Rarity >= Magic\n    AreaLevel <= {campaignEnd}\n    SetBorderColor 80 235 210\n    Continue";
        if (itemClass == null)
        {
            return attributeRule;
        }

        var classNames = QuoteNames(matches.Where(item => item.ItemClass == itemClass));
        if (classNames.Length == 0)
        {
            return attributeRule;
        }

        var classRule = $"Show\n    BaseType == {classNames}\n    Rarity >= Magic\n    AreaLevel <= {campaignEnd}\n    SetBorderColor {FilterText.DefaultShowBorderColor}\n    Continue";
        return FilterText.Compose(attributeRule, classRule);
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
