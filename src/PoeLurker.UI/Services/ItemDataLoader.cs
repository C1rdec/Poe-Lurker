namespace PoeLurker.UI.Services;

using System.IO;
using System.Net.Http;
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
    private ItemBaseTypes _downloaded;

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
            return cached != null && cached.Version >= bundled.Version ? cached : bundled;
        }
        catch (Exception ex) when (cached != null && (ex is JsonException or IOException))
        {
            Logger.Warn(ex, "Could not load the bundled PoE 2 item catalog.");
            return cached;
        }
    }

    internal async Task RefreshAsync(HttpClient client, CancellationToken shutdown)
    {
        string json;
        ItemBaseTypes candidate;
        try
        {
            using var request = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
            request.CancelAfter(_requestTimeout);
            using var response = await client.GetAsync(CatalogUrl, HttpCompletionOption.ResponseHeadersRead, request.Token)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(MaxDownloadBytes, request.Token).ConfigureAwait(false);
            json = await response.Content.ReadAsStringAsync(request.Token).ConfigureAwait(false);
            candidate = ItemBaseTypes.Parse(json);
            request.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            Logger.Warn(ex, "Could not refresh the PoE 2 item catalog.");
            return;
        }

        var current = Current;
        if (shutdown.IsCancellationRequested)
        {
            return;
        }

        if (candidate.Version < current.Version)
        {
            Logger.Debug("Ignored PoE 2 item catalog {CandidateVersion} because {ActiveVersion} is active.",
                candidate.GameVersion, current.GameVersion);
            return;
        }

        if (candidate.HasSameContent(current))
        {
            Logger.Debug("The branch PoE 2 item catalog {GameVersion} is already active.", current.GameVersion);
            return;
        }

        Volatile.Write(ref _downloaded, candidate);
        Logger.Info("Activated PoE 2 item catalog {GameVersion} from the branch.", candidate.GameVersion);
        CatalogChanged?.Invoke();

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cachePath));
            var temporaryPath = _cachePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllTextAsync(temporaryPath, json, shutdown).ConfigureAwait(false);
                shutdown.ThrowIfCancellationRequested();
                File.Move(temporaryPath, _cachePath, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn(ex, "Could not cache the downloaded PoE 2 item catalog.");
        }
    }
}
