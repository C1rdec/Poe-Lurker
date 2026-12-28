namespace PoeLurker.Core.Services;

using System.Numerics;
using System.Text.RegularExpressions;

public static class FilterText
{
    public const string DefaultShowBorderColor = "255 105 247 255";
    public const int CampaignEndAreaLevel = 65;
    internal const string ExceptionalPresentation = "SetFontSize 45\n    SetTextColor 231 0 0 255\n    SetBackgroundColor 30 0 65 255\n    SetBorderColor 30 0 65 255\n    PlayAlertSound 6 300\n    PlayEffect Purple\n    MinimapIcon 0 Purple Diamond";

    private static readonly Regex VersionPattern = new(@"^#\s*VERSION:\s*(\S+)", RegexOptions.Multiline);
    private const string TabletCategory = "PrecursorTablets";
    private static readonly (string Name, string Presentation)[] TabletTiers =
    [
        ("S", "SetFontSize 45\n    SetTextColor 255 0 0 255\n    SetBorderColor 255 0 0 255\n    SetBackgroundColor 255 255 255 255\n    PlayAlertSound 6 300\n    PlayEffect Red\n    MinimapIcon 0 Red Star"),
        ("A", "SetFontSize 45\n    SetTextColor 255 255 255 255\n    SetBorderColor 255 255 255 255\n    SetBackgroundColor 220 0 255 255\n    PlayAlertSound 1 300\n    PlayEffect Red\n    MinimapIcon 0 Red Hexagon"),
        ("B", "SetFontSize 42\n    SetTextColor 0 0 0 255\n    SetBorderColor 0 0 0 255\n    SetBackgroundColor 220 0 255 255\n    PlayAlertSound 2 300\n    PlayEffect Purple\n    MinimapIcon 1 Yellow Hexagon"),
    ];

    // Index bits represent Normal, Magic, and Rare respectively.
    private static readonly string[] TabletRarityConditions =
    [
        "",
        "Rarity == Normal",
        "Rarity == Magic",
        "Rarity <= Magic",
        "Rarity == Rare",
        "Rarity < Unique\n    Rarity != Magic",
        "Rarity >= Magic\n    Rarity < Unique",
        "Rarity < Unique",
    ];

    private static readonly int[][] TabletRarityCovers = Enumerable.Range(1, 127)
        .OrderBy(mask => BitOperations.PopCount((uint)mask))
        .Select(mask => Enumerable.Range(1, 7).Where(rarities => (mask & (1 << (rarities - 1))) != 0).ToArray())
        .ToArray();

    public static string GetVersion(string content)
    {
        var match = VersionPattern.Match(content ?? string.Empty);
        return match.Success ? match.Groups[1].Value : null;
    }

    public static string Compose(string additionalRules, string baseFilter)
        => string.IsNullOrWhiteSpace(additionalRules)
            ? baseFilter
            : $"{additionalRules.TrimEnd()}\n\n{baseFilter}";

    public static string GetWeaponRule(IEnumerable<(string Name, int? RequiredLevel)> weapons, bool hideOutdatedBases = true)
    {
        const int endgameBaseLevel = 65;
        const int upgradeGrace = 2;
        var bases = weapons.ToArray();
        var tiers = bases.Where(item => item.RequiredLevel < endgameBaseLevel)
            .GroupBy(item => item.RequiredLevel.Value)
            .OrderBy(tier => tier.Key)
            .ToArray();
        var rules = new List<string>();
        var decoration = $"SetFontSize 45\n    SetBorderColor {DefaultShowBorderColor}\n    Continue";

        static string QuoteNames(IEnumerable<(string Name, int? RequiredLevel)> items)
            => string.Join(' ', items.Select(item => $"\"{item.Name}\""));

        if (hideOutdatedBases)
        {
            for (var i = 0; i < tiers.Length - 1; i++)
            {
                var hideFrom = tiers[i + 1].Key + upgradeGrace;
                if (hideFrom < CampaignEndAreaLevel)
                {
                    rules.Add($"Hide\n    BaseType == {QuoteNames(tiers[i])}\n    Rarity < Unique\n    AreaLevel >= {hideFrom}\n    AreaLevel < {CampaignEndAreaLevel}");
                }
            }
        }

        if (tiers.Length > 0)
        {
            rules.Add($"Show\n    Rarity < Unique\n    AreaLevel < {CampaignEndAreaLevel}\n    BaseType == {QuoteNames(tiers.SelectMany(tier => tier))}\n    {decoration}");
        }

        var endgameNames = QuoteNames(bases.Where(item => item.RequiredLevel >= endgameBaseLevel));
        if (endgameNames.Length > 0)
        {
            rules.Add($"# End Game\nShow\n    Rarity < Unique\n    BaseType == {endgameNames}\n    {decoration}");
        }

        return rules.Count == 0 ? null : string.Join("\n\n", rules);
    }

    internal static string GetMarketRarity(string category, string variant)
    {
        if (category?.StartsWith("Unique", StringComparison.Ordinal) == true)
        {
            return "Unique";
        }

        return category == TabletCategory && (variant is "Normal" or "Magic" or "Rare") ? variant : null;
    }

    public static string GetTabletRules(IEnumerable<FilterEconomyItem> items, double exaltedRate, double chaosRate)
    {
        var tablets = items
            .Where(item => item.Category == TabletCategory && GetMarketRarity(item.Category, item.Variant) != null
                && double.IsFinite(item.DivineValue) && item.DivineValue > 0)
            .GroupBy(item => item.BaseType, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => (BaseType: group.Key, TierRarities: GetTabletTierRarities(group, exaltedRate, chaosRate)))
            .ToArray();
        var blocks = new List<string>();

        for (var tier = 0; tier < TabletTiers.Length; tier++)
        {
            var bases = tablets.Where(tablet => tablet.TierRarities[tier] != 0)
                .Select(tablet => (tablet.BaseType, Required: tablet.TierRarities[tier],
                    Allowed: tablet.TierRarities.Take(tier + 1).Aggregate(0, (mask, rarities) => mask | rarities)))
                .ToArray();
            if (bases.Length == 0)
            {
                continue;
            }

            // Try rarity-condition combinations by block count. Higher tiers have already matched,
            // so those rarities can also appear in a lower-tier block for the same base.
            var cover = TabletRarityCovers.First(conditions => bases.All(tablet =>
                (conditions.Where(condition => (condition & tablet.Allowed) == condition)
                    .Aggregate(0, (mask, condition) => mask | condition) & tablet.Required) == tablet.Required));
            foreach (var condition in cover)
            {
                var names = string.Join(' ', bases.Where(tablet => (condition & tablet.Allowed) == condition
                        && (condition & tablet.Required) != 0)
                    .Select(tablet => $"\"{tablet.BaseType}\""));
                var (name, presentation) = TabletTiers[tier];
                blocks.Add($"# Tablets - {name} tier\nShow\n    BaseType == {names}\n    {TabletRarityConditions[condition]}\n    {presentation}");
            }
        }

        return string.Join("\n\n", blocks);
    }

    private static int[] GetTabletTierRarities(IEnumerable<FilterEconomyItem> items, double exaltedRate, double chaosRate)
    {
        var tierRarities = new int[TabletTiers.Length];
        foreach (var rarity in items.GroupBy(item => item.Variant))
        {
            var divineValue = rarity.Min(item => item.DivineValue);
            var exaltedValue = divineValue * exaltedRate;
            var meetsChaosCutoff = double.IsFinite(chaosRate) && divineValue * chaosRate >= 2;
            var tier = divineValue >= 1 ? 0 : meetsChaosCutoff ? 1 : exaltedValue >= 5 ? 2 : -1;
            if (tier >= 0)
            {
                tierRarities[tier] |= rarity.Key switch
                {
                    "Normal" => 1,
                    "Magic" => 2,
                    "Rare" => 4,
                    _ => 0,
                };
            }
        }

        return tierRarities;
    }

    public static string GetLowValueUniqueRule(IEnumerable<FilterEconomyItem> items, double exaltedRate, int minimumExaltedValue)
    {
        var names = items
            .Where(item => GetMarketRarity(item.Category, item.Variant) == "Unique")
            .GroupBy(item => item.BaseType, StringComparer.Ordinal)
            // Unidentified uniques sharing a base can only be hidden if every variant is below the threshold.
            .Where(group => group.All(item => double.IsFinite(item.DivineValue)
                && item.DivineValue > 0 && item.DivineValue * exaltedRate < minimumExaltedValue))
            .Select(group => group.Key)
            .Order(StringComparer.Ordinal)
            .Select(name => $"\"{name}\"")
            .ToArray();
        return names.Length == 0 ? string.Empty
            : $"# Unique - {names.Length} base types below {minimumExaltedValue} Exalted Orbs (poe2.ninja)\nHide\n    Rarity == Unique\n    BaseType == {string.Join(' ', names)}";
    }

    public static string GetValuableItemRules(IEnumerable<FilterEconomyItem> items, bool completePrices, string customSoundPath = null)
    {
        var presentation = customSoundPath == null
            ? ExceptionalPresentation
            : ExceptionalPresentation + $"\n    CustomAlertSoundOptional \"{customSoundPath}\" 300";
        var prices = items.Select(item => (Item: item, Rarity: GetMarketRarity(item.Category, item.Variant))).ToArray();
        var uniqueBases = prices.Where(price => price.Rarity == "Unique")
            .Select(price => price.Item.BaseType).ToHashSet(StringComparer.Ordinal);
        var tabletBases = prices.Where(price => price.Item.Category == TabletCategory)
            .Select(price => price.Item.BaseType).ToHashSet(StringComparer.Ordinal);
        var blocks = prices.Where(price => price.Rarity == "Unique" || !tabletBases.Contains(price.Item.BaseType))
            .GroupBy(price => (price.Item.BaseType, price.Rarity))
            .Where(group => (completePrices || group.Key.Rarity != "Unique")
                && group.All(price => double.IsFinite(price.Item.DivineValue) && price.Item.DivineValue >= 10))
            .Select(group => (group.Key.BaseType, Conditions: group.Key.Rarity != null
                ? $"\n    Rarity == {group.Key.Rarity}"
                : uniqueBases.Contains(group.Key.BaseType) ? "\n    Rarity < Unique" : string.Empty))
            .GroupBy(price => price.Conditions)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group =>
            {
                var names = string.Join(' ', group.Select(price => price.BaseType)
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
                    .Select(name => $"\"{name}\""));
                return $"Show\n    BaseType == {names}{group.Key}\n    {presentation}";
            });
        return string.Join("\n\n", blocks);
    }
}
