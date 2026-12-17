namespace PoeLurker.Core.Services;

using System.Text.RegularExpressions;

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
}
