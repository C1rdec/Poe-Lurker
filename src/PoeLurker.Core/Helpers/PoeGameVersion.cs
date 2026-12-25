namespace PoeLurker.Core.Helpers;

using System.Globalization;

public static class PoeGameVersion
{
    public static bool IsNewerRelease(string candidate, string baseline)
        => ParseRelease(baseline) is { } baselineVersion && ParseRelease(candidate) > baselineVersion;

    public static int[] ParseNumericComponents(string value)
    {
        if (value?.Split('.') is not { Length: >= 2 } parts)
        {
            return null;
        }

        var components = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!parts[i].All(char.IsAsciiDigit)
                || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out components[i]))
            {
                return null;
            }
        }

        return components;
    }

    private static Version ParseRelease(string value)
    {
        if (value?.Trim().Split('.', 3) is not { Length: >= 2 } parts)
        {
            return null;
        }

        var minor = parts[1];
        if (minor.Length > 1 && char.IsAsciiLetter(minor[^1]))
        {
            minor = minor[..^1];
        }

        return Version.TryParse($"{parts[0]}.{minor}", out var release) ? release : null;
    }
}
