namespace PoeLurker.Core.Services;

using System.Collections.Concurrent;
using System.Text;

public sealed class ItemFilterFiles
{
    public const string FilterName = "Poe-Lurker";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private readonly HttpClient _client;
    private readonly TimeProvider _clock;
    private readonly string _directory;
    private readonly ConcurrentDictionary<string, (DateTimeOffset Time, string Content)> _cache = new();

    public ItemFilterFiles(HttpClient client)
        : this(client, TimeProvider.System, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Path of Exile 2"))
    {
    }

    internal ItemFilterFiles(HttpClient client, TimeProvider clock, string directory)
    {
        _client = client;
        _clock = clock;
        _directory = directory;
    }

    public async Task<string> GetBaseAsync(string url, CancellationToken token = default)
    {
        if (_cache.TryGetValue(url, out var cached) && _clock.GetUtcNow() - cached.Time <= CacheDuration)
        {
            return cached.Content;
        }

        var content = await _client.GetStringAsync(url, token).ConfigureAwait(false);
        _cache[url] = (_clock.GetUtcNow(), content);
        return content;
    }

    public void Invalidate(string url)
        => _cache.TryRemove(url, out _);

    public bool Exists => File.Exists(FilterPath);

    private string FilterPath => Path.Combine(_directory, FilterName + ".filter");

    public void EnsureFilterFileExists()
    {
        if (Exists)
        {
            return;
        }

        Directory.CreateDirectory(_directory);
        using var file = File.Open(FilterPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
    }

    public async Task<bool> MatchesContentAsync(string content, CancellationToken token = default)
    {
        try
        {
            var existing = await File.ReadAllTextAsync(FilterPath, token).ConfigureAwait(false);
            return string.Equals(content, existing, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public async Task WriteAsync(string additionalRules, string baseFilter, CancellationToken token = default, Func<bool> canCommit = null)
    {
        Directory.CreateDirectory(_directory);
        var path = FilterPath;
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporaryPath, FilterText.Compose(additionalRules, baseFilter), Encoding.UTF8, token);
            token.ThrowIfCancellationRequested();
            if (canCommit != null && !canCommit())
            {
                throw new OperationCanceledException(token);
            }
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
