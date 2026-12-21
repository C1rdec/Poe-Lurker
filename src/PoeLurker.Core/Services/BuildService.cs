//-----------------------------------------------------------------------
// <copyright file="BuildService.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using System.Text.Json;
using PoeLurker.Core.Models;

public class BuildService
{
    private readonly PathOfBuildingService _pathOfBuildingService;
    private readonly MobalyticsService _mobalyticsService;
    private readonly string _cacheDirectory;
    private readonly string _pobDirectory;
    private readonly SemaphoreSlim _cacheLock = new(1);

    public BuildService(PathOfBuildingService pathOfBuildingService, MobalyticsService mobalyticsService)
        : this(pathOfBuildingService, mobalyticsService,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PoeLurker", "Builds", "Mobalytics"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Path of Building (PoE2)", "Builds"))
    {
    }

    internal BuildService(PathOfBuildingService pathOfBuildingService, MobalyticsService mobalyticsService, string cacheDirectory, string pobDirectory)
    {
        _pathOfBuildingService = pathOfBuildingService;
        _mobalyticsService = mobalyticsService;
        _cacheDirectory = cacheDirectory;
        _pobDirectory = pobDirectory;
    }

    public const int DefaultRecentCount = 100;

    public async Task<Build> ImportMobalyticsAsync(string url, CancellationToken token = default, string expectedDocumentId = null)
    {
        var guide = await _mobalyticsService.GetGuideAsync(url, token).ConfigureAwait(false);
        if (expectedDocumentId != null && !string.Equals(expectedDocumentId, guide.DocumentId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The guide URL now points to a different build. Import it as a new guide.");
        }

        var path = Path.Combine(_cacheDirectory, Guid.Parse(guide.DocumentId).ToString("D") + ".json");
        await _cacheLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var existing = ReadGuide(path);
            if (existing != null)
            {
                guide.SourceUrl = existing.SourceUrl;
                if (existing.SourceUpdatedAt > guide.SourceUpdatedAt)
                {
                    return _pathOfBuildingService.CreateMobalyticsBuild(existing, path);
                }
            }

            var build = _pathOfBuildingService.CreateMobalyticsBuild(guide, path);
            Directory.CreateDirectory(_cacheDirectory);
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
        var entries = new List<(FileInfo File, string Name, MobalyticsGuide Guide)>();
        if (Directory.Exists(_pobDirectory))
        {
            entries.AddRange(new DirectoryInfo(_pobDirectory).EnumerateFiles("*.xml", SearchOption.AllDirectories)
                .Where(file => !file.Name.StartsWith('.'))
                .Select(file => (file, Path.GetFileNameWithoutExtension(file.Name), (MobalyticsGuide)null)));
        }

        if (Directory.Exists(_cacheDirectory))
        {
            foreach (var file in new DirectoryInfo(_cacheDirectory).EnumerateFiles("*.json"))
            {
                var guide = ReadGuide(file.FullName);
                if (guide != null)
                {
                    entries.Add((file, guide.DisplayName, guide));
                }
            }
        }

        var page = entries.Where(entry => string.IsNullOrEmpty(query) || entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || entry.Guide?.Name.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
            .OrderByDescending(entry => entry.File.LastWriteTimeUtc).ThenBy(entry => entry.File.FullName, StringComparer.OrdinalIgnoreCase)
            .Skip(skip).Take(count).ToArray();
        var results = new Build[page.Length];
        Parallel.For(0, page.Length, i =>
        {
            var entry = page[i];
            results[i] = entry.Guide == null ? Get(entry.File.FullName) : _pathOfBuildingService.CreateMobalyticsBuild(entry.Guide, entry.File.FullName);
        });
        return results.Where(build => build != null).ToList();
    }

    public Build Get(string buildPath)
    {
        if (!File.Exists(buildPath)) return null;
        if (string.Equals(Path.GetExtension(buildPath), ".json", StringComparison.OrdinalIgnoreCase))
        {
            var guide = ReadGuide(buildPath);
            return guide == null ? null : _pathOfBuildingService.CreateMobalyticsBuild(guide, buildPath);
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

    private static MobalyticsGuide ReadGuide(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var guide = JsonSerializer.Deserialize<MobalyticsGuide>(File.ReadAllText(path));
            if (guide == null || string.IsNullOrWhiteSpace(guide.Name) || !Guid.TryParse(guide.DocumentId, out _)
                || guide.Variants?.Any(variant => variant?.NativeBuild != null) != true
                || guide.Variants.Any(variant => variant == null || string.IsNullOrWhiteSpace(variant.Id))
                || guide.Variants.Select(variant => variant.Id).Distinct().Count() != guide.Variants.Count)
            {
                return null;
            }

            MobalyticsService.ParseUrl(guide.SourceUrl);
            MobalyticsService.ParseUrl(guide.CanonicalUrl);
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
