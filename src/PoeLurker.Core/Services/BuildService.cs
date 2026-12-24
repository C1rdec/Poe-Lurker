//-----------------------------------------------------------------------
// <copyright file="BuildService.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using System.Text.Json;
using System.Text.Json.Nodes;
using PoeLurker.Core.Models;

public class BuildService
{
    private readonly PathOfBuildingService _pathOfBuildingService;
    private readonly MobalyticsService _mobalyticsService;
    private readonly MaxrollService _maxrollService;
    private readonly string _cacheDirectory;
    private readonly string _maxrollCacheDirectory;
    private readonly string _pobDirectory;
    private readonly SemaphoreSlim _cacheLock = new(1);

    public BuildService(PathOfBuildingService pathOfBuildingService, MobalyticsService mobalyticsService, MaxrollService maxrollService)
        : this(pathOfBuildingService, mobalyticsService,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PoeLurker", "Builds", "Mobalytics"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Path of Building (PoE2)", "Builds"),
            maxrollService,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PoeLurker", "Builds", "Maxroll"))
    {
    }

    internal BuildService(PathOfBuildingService pathOfBuildingService, MobalyticsService mobalyticsService, string cacheDirectory, string pobDirectory,
        MaxrollService maxrollService = null, string maxrollCacheDirectory = null)
    {
        _pathOfBuildingService = pathOfBuildingService;
        _mobalyticsService = mobalyticsService;
        _maxrollService = maxrollService;
        _cacheDirectory = cacheDirectory;
        _maxrollCacheDirectory = maxrollCacheDirectory ?? Path.Combine(cacheDirectory, "Maxroll");
        _pobDirectory = pobDirectory;
    }

    public const int DefaultRecentCount = 100;

    public Task<Build> ImportGuideAsync(string url, CancellationToken token = default)
        => ImportGuideAsync(url, token, current: null);

    // A null result means the assigned build already matches the latest cached guide.
    public Task<Build> RefreshGuideAsync(Build current, CancellationToken token = default)
        => ImportGuideAsync(current.ImportedGuide.CanonicalUrl, token, current);

    private async Task<Build> ImportGuideAsync(string url, CancellationToken token, Build current)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("Enter a public Mobalytics or Maxroll PoE 2 build URL.");
        }

        var guide = uri.Host switch
        {
            "mobalytics.gg" or "www.mobalytics.gg" => await _mobalyticsService.GetGuideAsync(url, token).ConfigureAwait(false),
            "maxroll.gg" or "www.maxroll.gg" => await _maxrollService.GetGuideAsync(url, token).ConfigureAwait(false),
            _ => throw new ArgumentException("Enter a public Mobalytics or Maxroll PoE 2 build URL."),
        };
        var maxrollArticle = guide.Source == "Maxroll" && !MaxrollService.ParseUrl(guide.CanonicalUrl).IsPlanner;
        if (current != null && !SameDocument(current.ImportedGuide, guide)
            && !(maxrollArticle && current.ImportedGuide.CanonicalUrl == guide.CanonicalUrl))
        {
            throw new InvalidDataException("The guide URL now points to a different build. Import it as a new guide.");
        }

        var directory = guide.Source == "Maxroll" ? _maxrollCacheDirectory : _cacheDirectory;
        var id = guide.Source == "Maxroll" ? guide.DocumentId : Guid.Parse(guide.DocumentId).ToString("D");
        await _cacheLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var path = current?.FilePath ?? Path.Combine(directory, id + ".json");
            var existing = ReadGuide(path);
            if (current != null && existing == null)
            {
                throw new InvalidDataException("The imported guide is no longer available. Import it again to update it.");
            }

            if (current == null && guide.Source == "Maxroll" && !MatchesMaxrollImport(existing) && Directory.Exists(directory))
            {
                var occupied = existing != null;
                existing = null;
                foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
                {
                    var cached = ReadGuide(file);
                    if (MatchesMaxrollImport(cached))
                    {
                        path = file;
                        existing = cached;
                        break;
                    }
                }

                if (occupied && existing == null)
                {
                    path = Path.Combine(directory, id + "-" + Guid.NewGuid().ToString("N") + ".json");
                }
            }

            if (existing != null)
            {
                guide.SourceUrl = existing.SourceUrl;
                if (guide.Source == "Maxroll" && !maxrollArticle && !MaxrollService.ParseUrl(existing.CanonicalUrl).IsPlanner)
                {
                    guide.CanonicalUrl = existing.CanonicalUrl;
                    guide.GameVersion ??= existing.GameVersion;
                    foreach (var variant in guide.Variants.Where(variant => variant.NativeBuild != null))
                    {
                        variant.NativeBuild["link"] = guide.CanonicalUrl;
                    }
                }

                if ((SameDocument(existing, guide) && existing.SourceUpdatedAt > guide.SourceUpdatedAt)
                    || (current != null && SameRevision(existing, guide)))
                {
                    return current != null && SameRevision(current.ImportedGuide, existing)
                        ? null : _pathOfBuildingService.CreateImportedBuild(existing, path);
                }
            }

            var build = _pathOfBuildingService.CreateImportedBuild(guide, path);
            Directory.CreateDirectory(directory);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await using (var stream = File.Create(temporary))
                {
                    await JsonSerializer.SerializeAsync(stream, guide, cancellationToken: token).ConfigureAwait(false);
                }

                token.ThrowIfCancellationRequested();
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }

            return build;
        }
        finally
        {
            _cacheLock.Release();
        }

        bool MatchesMaxrollImport(ImportedGuide cached) => cached != null
            && (SameDocument(cached, guide) || (maxrollArticle && cached.CanonicalUrl == guide.CanonicalUrl));
    }

    private static bool SameDocument(ImportedGuide left, ImportedGuide right)
        => left.Source == right.Source && string.Equals(left.DocumentId, right.DocumentId, StringComparison.OrdinalIgnoreCase);

    private static bool SameRevision(ImportedGuide left, ImportedGuide right)
    {
        var leftData = JsonSerializer.SerializeToNode(left).AsObject();
        var rightData = JsonSerializer.SerializeToNode(right).AsObject();
        leftData.Remove(nameof(ImportedGuide.ImportedAt));
        rightData.Remove(nameof(ImportedGuide.ImportedAt));
        return JsonNode.DeepEquals(leftData, rightData);
    }

    public Task<List<Build>> GetAsync(int skip = 0, int count = DefaultRecentCount, string searchText = null)
        => Task.Run(() => Get(skip, count, searchText));

    public async Task DeleteAsync(Build build)
    {
        await _cacheLock.WaitAsync().ConfigureAwait(false);
        try
        {
            File.Delete(build.FilePath);
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    public List<Build> Get(int skip = 0, int count = DefaultRecentCount, string searchText = null)
    {
        var query = searchText?.Trim();
        var entries = new List<(FileInfo File, string Name, ImportedGuide Guide)>();
        if (Directory.Exists(_pobDirectory))
        {
            entries.AddRange(new DirectoryInfo(_pobDirectory).EnumerateFiles("*.xml", SearchOption.AllDirectories)
                .Where(file => !file.Name.StartsWith('.'))
                .Select(file => (file, Path.GetFileNameWithoutExtension(file.Name), (ImportedGuide)null)));
        }

        foreach (var directory in new[] { _cacheDirectory, _maxrollCacheDirectory })
        {
            if (!Directory.Exists(directory)) continue;
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.json"))
            {
                var guide = ReadGuide(file.FullName);
                if (guide != null)
                {
                    entries.Add((file, guide.DisplayName, guide));
                }
            }
        }

        var page = entries.Where(entry => string.IsNullOrEmpty(query) || entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || entry.Guide?.Name.Contains(query, StringComparison.OrdinalIgnoreCase) == true
                || entry.Guide?.Author?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
            .OrderByDescending(entry => entry.File.LastWriteTimeUtc).ThenBy(entry => entry.File.FullName, StringComparer.OrdinalIgnoreCase)
            .Skip(skip).Take(count).ToArray();
        var results = new Build[page.Length];
        Parallel.For(0, page.Length, i =>
        {
            var entry = page[i];
            results[i] = entry.Guide == null ? Get(entry.File.FullName) : _pathOfBuildingService.CreateImportedBuild(entry.Guide, entry.File.FullName);
        });
        return results.Where(build => build != null).ToList();
    }

    public Build Get(string buildPath)
    {
        if (!File.Exists(buildPath)) return null;
        if (string.Equals(Path.GetExtension(buildPath), ".json", StringComparison.OrdinalIgnoreCase))
        {
            var guide = ReadGuide(buildPath);
            return guide == null ? null : _pathOfBuildingService.CreateImportedBuild(guide, buildPath);
        }

        string content;
        try
        {
            content = File.ReadAllText(buildPath);
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        var build = _pathOfBuildingService.Decode(content);
        build.Name = Path.GetFileNameWithoutExtension(buildPath);
        build.FilePath = buildPath;
        return build;
    }

    private static ImportedGuide ReadGuide(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var guide = JsonSerializer.Deserialize<ImportedGuide>(File.ReadAllText(path));
            if (guide == null || string.IsNullOrWhiteSpace(guide.Name)
                || guide.Variants?.Any(variant => variant?.NativeBuild != null) != true
                || guide.Variants.Any(variant => variant == null || string.IsNullOrWhiteSpace(variant.Id))
                || guide.Variants.Select(variant => variant.Id).Distinct().Count() != guide.Variants.Count)
            {
                return null;
            }

            switch (guide.Source)
            {
                case "Mobalytics" when Guid.TryParse(guide.DocumentId, out _):
                    MobalyticsService.ParseUrl(guide.SourceUrl);
                    MobalyticsService.ParseUrl(guide.CanonicalUrl);
                    break;
                case "Maxroll" when MaxrollService.IsPlannerId(guide.DocumentId):
                    MaxrollService.ParseUrl(guide.SourceUrl);
                    MaxrollService.ParseUrl(guide.CanonicalUrl);
                    foreach (var variant in guide.Variants)
                    {
                        MaxrollBuildConverter.RemoveLevelIntervals(variant.NativeBuild);
                        variant.Ascendancy = MaxrollBuildConverter.ResolveAscendancyName(
                            MaxrollService.Text(variant.NativeBuild?["ascendancy"]), variant.Ascendancy);
                    }
                    guide.Ascendancy = MaxrollBuildConverter.ResolveAscendancyName(null, guide.Ascendancy)
                        ?? guide.Variants.Select(variant => variant.Ascendancy).FirstOrDefault(name => name != null);
                    break;
                default:
                    return null;
            }
            return guide;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    public void AddToPlanner(Build build)
    {
        if (File.Exists(build.FilePath))
        {
            _pathOfBuildingService.AddToPlanner(build);
        }
    }
}
