namespace PoeLurker.UI.Services;

using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using NLog;

internal sealed class ItemDataLoader
{
    private const string CatalogUrl = "https://raw.githubusercontent.com/C1rdec/Poe-Lurker/poe2-item-data/ItemData.json";
    private const int MaxDownloadBytes = 4 * 1024 * 1024;
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly string _cachePath;
    private readonly Lazy<ItemBaseTypes> _initial;
    private readonly TimeSpan _requestTimeout;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _refreshLock = new();
    private Task<RefreshResult> _refresh;
    private ItemBaseTypes _downloaded;
    private bool _cachePending;

    internal static ItemDataLoader Default { get; } = new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PoeLurker", "poe2-item-data.json"),
        TimeSpan.FromSeconds(10));

    internal ItemDataLoader(string cachePath, TimeSpan requestTimeout)
    {
        _cachePath = cachePath;
        _requestTimeout = requestTimeout;
        _initial = new Lazy<ItemBaseTypes>(LoadLocal);
    }

    internal ItemBaseTypes Current => Volatile.Read(ref _downloaded) ?? _initial.Value;

    internal event Action CatalogChanged;

    internal void Stop() => _shutdown.Cancel();

    internal Task<RefreshResult> RefreshAsync(HttpClient client)
    {
        lock (_refreshLock)
        {
            if (_refresh == null || _refresh.IsCompleted)
            {
                _refresh = Task.Run(() => RefreshSafelyAsync(client));
            }

            return _refresh;
        }
    }

    private ItemBaseTypes LoadLocal()
    {
        ItemBaseTypes cached = null;
        try
        {
            cached = ItemBaseTypes.Parse(File.ReadAllText(_cachePath));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // A fresh install has no cache.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Warn(ex, "Could not load the cached PoE 2 item catalog.");
        }

        try
        {
            var bundled = ItemBaseTypes.LoadBundled();
            return cached != null && cached.CompareVersionTo(bundled) >= 0 ? cached : bundled;
        }
        catch (Exception ex) when (cached != null && (ex is JsonException or IOException))
        {
            Logger.Warn(ex, "Could not load the bundled PoE 2 item catalog.");
            return cached;
        }
    }

    private async Task<RefreshResult> RefreshSafelyAsync(HttpClient client)
    {
        try
        {
            return await RefreshCoreAsync(client, _shutdown.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (_shutdown.IsCancellationRequested && ex is (OperationCanceledException or ObjectDisposedException))
        {
            return RefreshResult.Canceled;
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not refresh the PoE 2 item catalog.");
            return RefreshResult.Failed;
        }
    }

    private async Task<RefreshResult> RefreshCoreAsync(HttpClient client, CancellationToken shutdown)
    {
        shutdown.ThrowIfCancellationRequested();
        string json;
        ItemBaseTypes candidate;
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown))
        {
            timeout.CancelAfter(_requestTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, CatalogUrl);
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(MaxDownloadBytes, timeout.Token).ConfigureAwait(false);
            json = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            candidate = ItemBaseTypes.Parse(json);
            timeout.Token.ThrowIfCancellationRequested();
        }

        var current = Current;
        shutdown.ThrowIfCancellationRequested();
        if (candidate.CompareVersionTo(current) < 0)
        {
            Logger.Debug("Ignored PoE 2 item catalog {CandidateVersion} because {ActiveVersion} is active.",
                candidate.GameVersion, current.GameVersion);
            return RefreshResult.Older;
        }

        var changed = !candidate.HasSameContent(current);
        if (!changed && !_cachePending)
        {
            Logger.Debug("The branch PoE 2 item catalog {GameVersion} is already active.", current.GameVersion);
            return RefreshResult.Unchanged;
        }

        if (changed)
        {
            Volatile.Write(ref _downloaded, candidate);
            _cachePending = true;
            Logger.Info("Activated PoE 2 item catalog {GameVersion} from the branch.", candidate.GameVersion);
            CatalogChanged?.Invoke();
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath));
            var temporaryPath = _cachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temporaryPath, json, shutdown).ConfigureAwait(false);
                shutdown.ThrowIfCancellationRequested();
                File.Move(temporaryPath, _cachePath, overwrite: true);
                _cachePending = false;
            }
            finally
            {
                File.Delete(temporaryPath);
            }
            return changed ? RefreshResult.Updated : RefreshResult.Unchanged;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn(ex, "Could not cache the downloaded PoE 2 item catalog.");
            return RefreshResult.SessionOnly;
        }
    }

    internal enum RefreshResult
    {
        Updated,
        Unchanged,
        Older,
        SessionOnly,
        Failed,
        Canceled,
    }
}
