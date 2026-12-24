namespace PoeLurker.Core.Helpers;

public static class PoeGameVersion
{
    public static bool IsNewerRelease(string candidate, string baseline)
        => ParseRelease(baseline) is { } baselineVersion && ParseRelease(candidate) > baselineVersion;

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
