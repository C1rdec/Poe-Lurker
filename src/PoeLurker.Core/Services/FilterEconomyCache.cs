namespace PoeLurker.Core.Services;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

public sealed class FilterEconomyCache
{
    private readonly string _directory;

    public FilterEconomyCache()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PoeLurker"))
    {
    }

    internal FilterEconomyCache(string directory)
    {
        _directory = directory;
    }

    public async Task<FilterEconomySnapshot> ReadAsync(string league, CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(league))
        {
            var snapshot = await ReadFileAsync(GetLeaguePath(league), token).ConfigureAwait(false);
            return string.Equals(snapshot?.League, league, StringComparison.OrdinalIgnoreCase) ? snapshot : null;
        }

        var published = await ReadFileAsync(PublishedPath, token).ConfigureAwait(false);
        if (published != null || !Directory.Exists(_directory))
        {
            return published;
        }

        // Older builds cached the published snapshot under its league-specific name only.
        foreach (var path in Directory.EnumerateFiles(_directory, "filter-economy-*.json"))
        {
            var snapshot = await ReadFileAsync(path, token).ConfigureAwait(false);
            if (snapshot != null && (published == null || snapshot.UpdatedAtUtc > published.UpdatedAtUtc))
            {
                published = snapshot;
            }
        }

        return published;
    }

    public async Task<bool> SaveAsync(string json, FilterEconomySnapshot snapshot, CancellationToken token)
    {
        var previous = await ReadAsync(snapshot.League, token).ConfigureAwait(false);
        var published = await ReadFileAsync(PublishedPath, token).ConfigureAwait(false);
        if (!CanReplace(previous, snapshot) || !CanReplace(published, snapshot))
        {
            return false;
        }

        Directory.CreateDirectory(_directory);
        await WriteFileAsync(GetLeaguePath(snapshot.League), json, token).ConfigureAwait(false);

        if (published == null || published.UpdatedAtUtc <= snapshot.UpdatedAtUtc)
        {
            await WriteFileAsync(PublishedPath, json, token).ConfigureAwait(false);
        }

        return true;
    }

    public static bool CanReplace(FilterEconomySnapshot previous, FilterEconomySnapshot candidate)
        => previous == null
            || !string.Equals(previous.League, candidate.League, StringComparison.OrdinalIgnoreCase)
            || (previous.UpdatedAtUtc <= candidate.UpdatedAtUtc
                && (previous.SchemaVersion != 2
                    || (candidate.SchemaVersion == 2 && !previous.CoveredCategories.Except(candidate.CoveredCategories).Any())));

    private string PublishedPath => Path.Combine(_directory, "filter-economy-current.json");

    private string GetLeaguePath(string league)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(league.ToUpperInvariant())));
        return Path.Combine(_directory, $"filter-economy-{key}.json");
    }

    private static async Task<FilterEconomySnapshot> ReadFileAsync(string path, CancellationToken token)
    {
        try
        {
            var json = await File.ReadAllTextAsync(path, token).ConfigureAwait(false);
            return FilterEconomySnapshot.Parse(json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static async Task WriteFileAsync(string path, string content, CancellationToken token)
    {
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporaryPath, content, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
