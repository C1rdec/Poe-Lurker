namespace PoeLurker.Core.Services;

using System.Text.RegularExpressions;
using PoeLurker.Patreon.Models.Ninja;

public static class FilterText
{
    public const string DefaultShowBorderColor = "255 105 247 255";

    private static readonly Regex VersionPattern = new(@"^#\s*VERSION:\s*(\S+)", RegexOptions.Multiline);

    public static string GetVersion(string content)
    {
        var match = VersionPattern.Match(content ?? string.Empty);
        return match.Success ? match.Groups[1].Value : null;
    }

    public static string Compose(string additionalRules, string baseFilter)
        => string.IsNullOrWhiteSpace(additionalRules)
            ? baseFilter
            : $"{additionalRules.TrimEnd()}\n\n{baseFilter}";

    public static string GetValuableItemRules(IEnumerable<Poe2ValuableItem> items, string customSoundPath = null)
    {
        var sound = customSoundPath == null
            ? "PlayAlertSound 15 300"
            : $"PlayAlertSound 15 300\n    CustomAlertSoundOptional \"{customSoundPath}\" 300";
        var blocks = items.GroupBy(item => item.Category?.StartsWith("Unique", StringComparison.Ordinal) == true)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var names = string.Join(' ', group.Select(item => item.BaseType)
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
                    .Select(name => $"\"{name}\""));
                var rarity = group.Key ? "\n    Rarity == Unique" : string.Empty;
                return $"""
                    Show
                        BaseType == {names}{rarity}
                        SetFontSize 45
                        SetBackgroundColor 30 0 65 255
                        SetBorderColor 185 100 255
                        SetTextColor 230 195 255
                        {sound}
                        PlayEffect Purple
                        MinimapIcon 0 Purple Star
                    """;
            });
        return string.Join("\n\n", blocks);
    }
}
