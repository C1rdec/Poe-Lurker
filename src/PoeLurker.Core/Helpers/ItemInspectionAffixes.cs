namespace PoeLurker.Core.Helpers;

using System.Text.RegularExpressions;
using PoeLurker.Patreon.Extensions;
using PoeLurker.Patreon.Models;
using PoeLurker.Patreon.Services;

public sealed record ItemInspectionAffix(
    string Text, string Kind = "", string Tier = "", bool IsNew = false, int? ModifierIndex = null, string Origin = "");

public sealed record ItemInspectionAffixGroup(IReadOnlyList<ItemInspectionAffix> Lines, string Tier);

public static class ItemInspectionAffixes
{
    private static readonly Regex KindPattern = new(@"^\{\s*(?:(?:(?<origin>Crafted|Desecrated|Fractured)|\w+)\s+)*(Prefix|Suffix) Modifier\b(?:\s+""([^""]+)"")?");
    private static readonly Regex OriginMarkerPattern = new(@" \((crafted|desecrated|fractured)\)$");
    private static readonly Regex TierPattern = new(@"\(Tier:\s*(\d+)\)");
    private static readonly Regex RollPattern = new(@"\d+(?:[.,]\d+)?(?:\([^)]*\))?");

    public static string GetBaseType(string clipboardText, string fallback)
    {
        var itemLines = GetItemHeader(clipboardText);
        if (itemLines.Length < 2)
        {
            return fallback;
        }

        var baseType = itemLines[^1];
        if (itemLines.Length != 2 || itemLines[0] != "Rarity: Magic")
        {
            return baseType;
        }

        // Magic items may include their modifier names in the only name line.
        foreach (var line in clipboardText.GetLines())
        {
            var modifier = KindPattern.Match(line.Trim());
            var name = modifier.Groups[2].Value;
            if (name.Length == 0)
            {
                continue;
            }

            if (modifier.Groups[1].Value == "Prefix" && baseType.StartsWith(name + " ", StringComparison.Ordinal))
            {
                baseType = baseType[(name.Length + 1)..];
            }
            else if (modifier.Groups[1].Value == "Suffix" && baseType.EndsWith(" " + name, StringComparison.Ordinal))
            {
                baseType = baseType[..^(name.Length + 1)];
            }
        }

        return baseType;
    }

    public static string GetItemTitle(string clipboardText, string fallback)
    {
        var header = GetItemHeader(clipboardText);
        return header.Length < 2 ? fallback : string.Join(Environment.NewLine, header.Skip(1).Take(2));
    }

    private static string[] GetItemHeader(string clipboardText) =>
        clipboardText.GetLines().Select(line => line.Trim()).TakeWhile(line => line != "--------")
            .SkipWhile(line => !line.StartsWith("Rarity: ", StringComparison.Ordinal)).Where(line => line.Length > 0).ToArray();

    public static bool MatchesCraftingItem(
        int previousLevel, Rarity previousRarity, string previousTitle,
        int currentLevel, Rarity currentRarity, string currentTitle) =>
        previousLevel == currentLevel
        && (previousRarity == currentRarity
            ? previousRarity is not (Rarity.Rare or Rarity.Unique) || previousTitle == currentTitle
            : (previousRarity, currentRarity) is (Rarity.Normal, Rarity.Magique or Rarity.Rare) or (Rarity.Magique, Rarity.Rare));

    public static bool TryRefresh(
        string previousBaseType,
        IReadOnlyList<ItemInspectionAffix> previous,
        string currentBaseType,
        IReadOnlyList<ItemInspectionAffix> current,
        out IReadOnlyList<ItemInspectionAffix> refreshed,
        bool matchRolls = false)
    {
        refreshed = [];
        if (string.IsNullOrWhiteSpace(previousBaseType) || previousBaseType != currentBaseType)
        {
            return false;
        }

        var remaining = previous.GroupBy(affix => GetModifierKey(affix, matchRolls))
            .ToDictionary(group => group.Key, group => new Queue<ItemInspectionAffix>(group));
        var hasDetails = current.Any(affix => affix.Kind.Length > 0 || affix.Tier.Length > 0);
        var result = new List<ItemInspectionAffix>(current.Count);
        foreach (var affix in current)
        {
            var key = GetModifierKey(affix, matchRolls);
            if (remaining.TryGetValue(key, out var matches) && matches.TryDequeue(out var previousAffix))
            {
                result.Add(hasDetails
                    ? affix with { IsNew = false }
                    : affix with
                    {
                        Kind = previousAffix.Kind,
                        Tier = previousAffix.Tier,
                        ModifierIndex = previousAffix.ModifierIndex,
                        Origin = affix.Origin.Length > 0 ? affix.Origin : previousAffix.Origin,
                        IsNew = false,
                    });
            }
            else
            {
                result.Add(affix with { IsNew = true });
            }
        }

        if (remaining.Values.Any(matches => matches.Count > 0))
        {
            return false;
        }

        refreshed = result;
        return true;
    }

    private static string GetModifierKey(ItemInspectionAffix affix, bool matchRolls) => matchRolls
        ? RollPattern.Replace(affix.Text, match => match.Value.Split('(', 2)[0])
        : RollPattern.Replace(affix.Text, "#");

    public static IReadOnlyList<ItemInspectionAffix> GetAffixes(string clipboardText, IEnumerable<string> parsedModifierLines)
    {
        var details = GetDetails(clipboardText)
            .GroupBy(affix => affix.Text, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => new Queue<ItemInspectionAffix>(group), StringComparer.Ordinal);
        var displayedKinds = new HashSet<string>(StringComparer.Ordinal);
        var affixes = new List<ItemInspectionAffix>();
        foreach (var line in parsedModifierLines.Select(line => line.Trim()).Where(IsExplicit))
        {
            var marker = OriginMarkerPattern.Match(line);
            var text = AffixService.SimplifyText(marker.Success ? line[..marker.Index] : line);
            var origin = marker.Groups[1].Value;
            if (origin.Length > 0)
            {
                origin = char.ToUpperInvariant(origin[0]) + origin[1..];
            }

            if (details.TryGetValue(line, out var matches) && matches.TryDequeue(out var match))
            {
                var kind = displayedKinds.Add(match.Kind) ? match.Kind : string.Empty;
                affixes.Add(match with { Text = text, Kind = kind, Origin = match.Origin.Length > 0 ? match.Origin : origin });
            }
            else
            {
                affixes.Add(new ItemInspectionAffix(text, Origin: origin));
            }
        }

        return affixes;
    }

    public static IEnumerable<ItemInspectionAffixGroup> GetGroups(IReadOnlyList<ItemInspectionAffix> affixes)
    {
        for (var start = 0; start < affixes.Count;)
        {
            var first = affixes[start];
            var end = start + 1;
            while (end < affixes.Count && first.ModifierIndex.HasValue && affixes[end].ModifierIndex == first.ModifierIndex)
            {
                end++;
            }

            yield return new ItemInspectionAffixGroup(affixes.Skip(start).Take(end - start).ToArray(), first.Tier);
            start = end;
        }
    }

    private static IEnumerable<ItemInspectionAffix> GetDetails(string clipboardText)
    {
        var inModifier = false;
        var modifierIndex = 0;
        var kind = string.Empty;
        var tier = string.Empty;
        var origin = string.Empty;
        foreach (var rawLine in clipboardText.GetLines())
        {
            var line = rawLine.Trim();
            if (line == "--------" || line.StartsWith('{'))
            {
                var kindMatch = KindPattern.Match(line);
                var tierMatch = TierPattern.Match(line);
                inModifier = kindMatch.Success;
                if (inModifier)
                {
                    modifierIndex++;
                }

                kind = kindMatch.Groups[1].Value;
                origin = kindMatch.Groups["origin"].Value;
                tier = tierMatch.Success ? $"T{tierMatch.Groups[1].Value}" : string.Empty;
                continue;
            }

            if (inModifier && IsExplicit(line))
            {
                yield return new ItemInspectionAffix(line, kind, tier, ModifierIndex: modifierIndex, Origin: origin);
                // A hybrid modifier has one kind and tier shared by all its stat lines.
                kind = string.Empty;
                tier = string.Empty;
            }
        }
    }

    private static bool IsExplicit(string line) =>
        line.Length > 0
        && !line.EndsWith(AffixService.ImplicitMarker, StringComparison.Ordinal)
        && !line.EndsWith(" (rune)", StringComparison.Ordinal)
        && !line.StartsWith("Grants Skill: ", StringComparison.Ordinal)
        && !line.StartsWith("Item Level: ", StringComparison.Ordinal);
}
