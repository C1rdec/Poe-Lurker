//-----------------------------------------------------------------------
// <copyright file="ItemFilterService.cs" company="Wohs Inc.">
//     Copyright Â© Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Services;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Caliburn.Micro;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Services;

/// <summary>
/// Represents item filter settings and actions.
/// </summary>
public class ItemFilterService
{
    public const string DefaultStyle = "Default";
    private static readonly System.Text.RegularExpressions.Regex VersionRegex = new(@"^#\s*VERSION:\s*(\S+)", System.Text.RegularExpressions.RegexOptions.Multiline);
    private const string OutputFilterFileName = "Poe-Lurker.filter";
    private const string RepositoryRawUrl = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/";
    private static readonly string[] StyleFileTags = ["0-SOFT", "1-REGULAR", "2-SEMI-STRICT", "3-STRICT", "4-VERY-STRICT", "5-UBER-STRICT", "6-UBER-PLUS-STRICT"];
    private static readonly Dictionary<string, string> StyleFolders = new()
    {
        ["Aura"] = "aura",
        ["Cobalt"] = "cobalt",
        ["Dark Mode"] = "darkmode",
        ["Mythic"] = "mythic",
        ["Vaal"] = "vaal",
        ["Zen"] = "zen",
    };
    private static readonly TimeSpan BaseFilterCacheDuration = TimeSpan.FromMinutes(5);
    private static readonly HttpClient HttpClient = new();

    private readonly PlayerService _playerService;
    private string _pendingBaseFilter;
    private string _pendingFilterStyle;
    private string _pendingAdditionalFilter;
    private bool _pendingFilterApplied;
    private readonly object _cacheLock = new();
    private readonly Dictionary<string, (DateTimeOffset Timestamp, string Content)> _downloadedFilterCache = new();
    private readonly Dictionary<string, string> _baseFilterUrls = new()
    {
        ["0 - Soft"] = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%200-SOFT.filter",
        ["1 - Regular"] = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%201-REGULAR.filter",
        ["2 - Semi-Strict"] = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%202-SEMI-STRICT.filter",
        ["3 - Strict"] = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%203-STRICT.filter",
        ["4 - Very Strict"] = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%204-VERY-STRICT.filter",
        ["5 - Uber Strict"] = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%205-UBER-STRICT.filter",
        ["6 - Uber Plus Strict"] = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%206-UBER-PLUS-STRICT.filter",
    };

    public string[] BaseFilters { get; } =
    [
        "0 - Soft",
        "1 - Regular",
        "2 - Semi-Strict",
        "3 - Strict",
        "4 - Very Strict",
        "5 - Uber Strict",
        "6 - Uber Plus Strict",
    ];

    public ItemFilterService(PlayerService playerService)
    {
        _playerService = playerService;
    }

    public string SelectedFilterStyle
    {
        get
        {
            var player = _playerService.ActivePlayer;
            var style = player == null ? _pendingFilterStyle : player.SelectedFilterStyle;
            return string.IsNullOrWhiteSpace(style) ? DefaultStyle : style;
        }

        set
        {
            var player = _playerService.ActivePlayer;
            if (player == null)
            {
                _pendingFilterStyle = value;
                return;
            }

            player.SelectedFilterStyle = value;
            _playerService.Save();
        }
    }

    public string[] GetAvailableStyles(string baseFilter)
    {
        var index = Array.IndexOf(BaseFilters, baseFilter);
        if (index < 0)
        {
            return [DefaultStyle];
        }

        var styles = new List<string> { DefaultStyle };
        foreach (var style in StyleFolders.Keys)
        {
            styles.Add(style);
        }

        return [.. styles];
    }

    public bool ItemFilterEnabled { get; private set; } = true;

    public string SelectedBaseFilter
    {
        get
        {
            var player = _playerService.ActivePlayer;
            if (player == null || string.IsNullOrWhiteSpace(player.SelectedBaseFilter))
            {
                if (player == null && !string.IsNullOrWhiteSpace(_pendingBaseFilter))
                {
                    return _pendingBaseFilter;
                }

                return BaseFilters[1];
            }

            return player.SelectedBaseFilter;
        }

        set
        {
            var player = _playerService.ActivePlayer;
            if (player == null)
            {
                _pendingBaseFilter = value;
                return;
            }

            player.SelectedBaseFilter = value;
            _playerService.Save();
        }
    }

    public string AdditionalFilter
    {
        get
        {
            var player = _playerService.ActivePlayer;
            return player == null ? _pendingAdditionalFilter : player.AdditionalFilter;
        }

        set
        {
            var player = _playerService.ActivePlayer;
            if (player == null)
            {
                _pendingAdditionalFilter = value;
                return;
            }

            player.AdditionalFilter = value;
            _playerService.Save();
        }
    }

    public bool HasAppliedItemFilter
    {
        get
        {
            var player = _playerService.ActivePlayer;
            if (player != null)
            {
                return player.HasAppliedItemFilter;
            }

            return _playerService.IsCleared || _pendingFilterApplied;
        }
    }

    public void MarkFilterApplied()
    {
        var player = _playerService.ActivePlayer;
        if (player == null)
        {
            if (!_playerService.IsCleared)
            {
                _pendingFilterApplied = true;
            }

            return;
        }

        if (player.HasAppliedItemFilter)
        {
            return;
        }

        player.HasAppliedItemFilter = true;
        _playerService.Save();
    }

    public string SelectedBaseFilterUrl => GetBaseFilterUrl(SelectedBaseFilter, SelectedFilterStyle);

    public void UpdateItemFilterEnabled(bool isEnabled)
    {
        ItemFilterEnabled = isEnabled;
    }

    public void ClearPending()
    {
        _pendingBaseFilter = null;
        _pendingFilterStyle = null;
        _pendingAdditionalFilter = null;
        _pendingFilterApplied = false;
    }

    public void ApplyPendingTo(Core.Models.Player player)
    {
        if (player == null)
        {
            return;
        }

        var changed = false;
        if (!string.IsNullOrWhiteSpace(_pendingBaseFilter) && string.IsNullOrWhiteSpace(player.SelectedBaseFilter))
        {
            player.SelectedBaseFilter = _pendingBaseFilter;
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(_pendingFilterStyle) && string.IsNullOrWhiteSpace(player.SelectedFilterStyle))
        {
            player.SelectedFilterStyle = _pendingFilterStyle;
            changed = true;
        }

        if (!string.IsNullOrWhiteSpace(_pendingAdditionalFilter) && string.IsNullOrWhiteSpace(player.AdditionalFilter))
        {
            player.AdditionalFilter = _pendingAdditionalFilter;
            changed = true;
        }

        _pendingBaseFilter = null;
        _pendingFilterStyle = null;
        _pendingAdditionalFilter = null;

        if (_pendingFilterApplied)
        {
            player.HasAppliedItemFilter = true;
            _pendingFilterApplied = false;
            changed = true;
        }

        if (changed)
        {
            _playerService.Save();
        }
    }

    public async Task SaveFilter(string baseFilter, string additionalFilter, bool applyInGame = true, string style = null, bool markApplied = true)
    {
        var player = _playerService.ActivePlayer;
        if (player == null)
        {
            _pendingBaseFilter = baseFilter;
            _pendingAdditionalFilter = additionalFilter;
        }
        else
        {
            player.SelectedBaseFilter = baseFilter;
            player.AdditionalFilter = additionalFilter;
            _playerService.Save();
        }

        var baseFilterUrl = GetBaseFilterUrl(baseFilter, style ?? SelectedFilterStyle);
        if (string.IsNullOrWhiteSpace(baseFilterUrl))
        {
            return;
        }

        var downloadedBaseFilter = await GetBaseFilterContentAsync(baseFilterUrl);
        if (string.IsNullOrWhiteSpace(downloadedBaseFilter))
        {
            return;
        }

        var finalFilter = BuildFinalFilter(additionalFilter, downloadedBaseFilter);
        var outputDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "My Games",
            "Path of Exile 2");

        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Combine(outputDirectory, OutputFilterFileName);
        await File.WriteAllTextAsync(outputPath, finalFilter, Encoding.UTF8);

        if (!applyInGame)
        {
            return;
        }

        try
        {
            var keyboardHelper = IoC.Get<PoeKeyboardHelper>();
            var filterName = Path.GetFileNameWithoutExtension(OutputFilterFileName);
            await keyboardHelper.ItemFilter(filterName);
        }
        catch
        {
            // Ignore when POE keyboard helper is not available.
        }

        if (markApplied)
        {
            MarkFilterApplied();
        }
    }

    public string GetBaseFilterUrl(string baseFilter, string style = null)
    {
        var index = Array.IndexOf(BaseFilters, baseFilter);
        if (index >= 0 && style != null && StyleFolders.TryGetValue(style, out var folder))
        {
            var path = $"(STYLE) {folder.ToUpperInvariant()}/NeverSink's filter 2 - {StyleFileTags[index]} ({folder}) .filter";
            return RepositoryRawUrl + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
        }

        return _baseFilterUrls.TryGetValue(baseFilter, out var url)
            ? url
            : string.Empty;
    }

    private async Task<string> GetBaseFilterContentAsync(string baseFilterUrl)
    {
        var content = await GetCachedOrDownloadedContentAsync(baseFilterUrl);
        var match = VersionRegex.Match(content ?? string.Empty);
        if (match.Success)
        {
            FilterVersion = match.Groups[1].Value;
        }

        return content;
    }

    public string FilterVersion { get; private set; }

    public async Task RefreshFilterVersionAsync()
    {
        var url = SelectedBaseFilterUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            await GetBaseFilterContentAsync(url);
        }
        catch (HttpRequestException)
        {
        }
    }

    public async Task<bool> UpdateFilterIfNewerAsync(bool applyInGame = true)
    {
        var url = SelectedBaseFilterUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        try
        {
            lock (_cacheLock)
            {
                _downloadedFilterCache.Remove(url);
            }

            var previousVersion = FilterVersion;
            await GetBaseFilterContentAsync(url);
            if (previousVersion == FilterVersion && !string.IsNullOrEmpty(previousVersion))
            {
                return false;
            }

            await SaveFilter(SelectedBaseFilter, AdditionalFilter, applyInGame, SelectedFilterStyle);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return false;
        }
    }

    private async Task<string> GetCachedOrDownloadedContentAsync(string baseFilterUrl)
    {
        lock (_cacheLock)
        {
            if (_downloadedFilterCache.TryGetValue(baseFilterUrl, out var cacheEntry)
                && DateTimeOffset.UtcNow - cacheEntry.Timestamp <= BaseFilterCacheDuration)
            {
                return cacheEntry.Content;
            }
        }

        var downloadedContent = await HttpClient.GetStringAsync(baseFilterUrl);

        lock (_cacheLock)
        {
            _downloadedFilterCache[baseFilterUrl] = (DateTimeOffset.UtcNow, downloadedContent);
        }

        return downloadedContent;
    }

    private static string BuildFinalFilter(string additionalFilter, string downloadedBaseFilter)
    {
        if (string.IsNullOrWhiteSpace(additionalFilter))
        {
            return downloadedBaseFilter;
        }

        return $"{additionalFilter.TrimEnd()}\n\n{downloadedBaseFilter}";
    }
}
