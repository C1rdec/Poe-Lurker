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
using System.Threading.Tasks;
using NLog;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Services;

/// <summary>
/// Represents item filter settings and actions.
/// </summary>
public class ItemFilterService
{
    public const string DefaultStyle = "Default";

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private const string EconomyUrl = "https://raw.githubusercontent.com/C1rdec/Poe-Lurker/poe2-economy-data/poe2-economy.json";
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
    private readonly ItemFilterFiles _files;
    private readonly CancellationToken _lifetime;
    private readonly Poe2NinjaService _poe2Ninja;
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    private readonly FilterEconomyCache _economyCache = new();

    private readonly PlayerService _playerService;
    private readonly SettingsService _settingsService;
    private FilterEconomySnapshot _economy;
    private string _defaultEconomyLeague;
    private string _lastWrittenContent;
    private bool _lastApplied;
    private string _pendingBaseFilter;
    private string _pendingFilterStyle;
    private string _pendingAdditionalFilter;
    private bool _pendingHighlightWeapon;
    private bool _pendingHighlightValuableItems;
    private string _pendingStandaloneWeaponClass;
    private bool _pendingHighlightBuildAttribute;
    private string _pendingBuildAttributeItemClass;
    private string[] _pendingStandaloneAttributes;
    private string[] _pendingBuildAttributeSelection;
    private Build _build;
    private FilterSelection _lastSavedFilter;
    private Func<string, Task> _applyInGameAsync;
    public Func<string, Task> ApplyInGameAsync
    {
        get => _applyInGameAsync;
        set
        {
            if (_applyInGameAsync != value)
            {
                _lastApplied = false;
            }
            _applyInGameAsync = value;
        }
    }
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

    public ItemFilterService(PlayerService playerService, ItemFilterFiles files, SettingsService settingsService, CancellationToken lifetime, Poe2NinjaService poe2Ninja)
    {
        _playerService = playerService;
        _files = files;
        _settingsService = settingsService;
        _lifetime = lifetime;
        _poe2Ninja = poe2Ninja;
    }

    public string EconomyStatus
    {
        get
        {
            if (!HighlightValuableItems)
            {
                return "Economy disabled";
            }

            var economy = _economy;
            if (economy == null)
            {
                return "Economy unavailable";
            }

            var now = DateTimeOffset.UtcNow;
            return $"{economy.League}\n{FormatEconomyAge(now - economy.UpdatedAtUtc)}"
                + (!economy.IsUsable(_defaultEconomyLeague, now) ? " (inactive)"
                    : economy.SchemaVersion == 0 ? " (legacy high-value snapshot)" : "");
        }
    }

    private static string FormatEconomyAge(TimeSpan age)
    {
        if (age.TotalMinutes < 1)
        {
            return "just now";
        }

        if (age.TotalDays >= 1)
        {
            return age.Days == 1 ? "1 day ago" : $"{age.Days} days ago";
        }

        if (age.TotalHours >= 1)
        {
            return age.Hours == 1 ? "1 hour ago" : $"{age.Hours} hours ago";
        }

        return age.Minutes == 1 ? "1 minute ago" : $"{age.Minutes} minutes ago";
    }

    private async Task LoadEconomyAsync(bool force = false)
    {
        var league = _defaultEconomyLeague;
        if (!force && !string.IsNullOrWhiteSpace(league) && _economy?.IsUsable(league, DateTimeOffset.UtcNow) == true)
        {
            return;
        }

        var saved = await _economyCache.ReadAsync(league, _lifetime);
        if (saved == null)
        {
            return;
        }

        _defaultEconomyLeague ??= saved.League;
        if (string.Equals(saved.League, _defaultEconomyLeague, StringComparison.OrdinalIgnoreCase))
        {
            _economy = saved;
        }
    }

    private async Task UpdateEconomyAsync()
    {
        try
        {
            string challengeLeague = null;
            if (_poe2Ninja != null)
            {
                try
                {
                    var leagues = await _poe2Ninja.GetLeaguesAsync(_lifetime);
                    challengeLeague = leagues.FirstOrDefault()?.Id;
                    _defaultEconomyLeague = challengeLeague ?? _defaultEconomyLeague;
                }
                catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
                {
                    Logger.Debug(ex, "Could not discover the default filter economy league.");
                }
            }

            await LoadEconomyAsync();
            var json = await _files.GetBaseAsync(EconomyUrl, _lifetime);
            var snapshot = FilterEconomySnapshot.Parse(json);
            if (!FilterEconomyCache.CanReplace(_economy, snapshot))
            {
                return;
            }

            try
            {
                if (!await _economyCache.SaveAsync(json, snapshot, _lifetime))
                {
                    await LoadEconomyAsync(force: true);
                    return;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Warn(ex, "Could not cache the filter economy. Using the downloaded snapshot in memory.");
            }

            if (string.IsNullOrWhiteSpace(challengeLeague))
            {
                _defaultEconomyLeague = snapshot.League;
            }

            var league = _defaultEconomyLeague;
            if (_economy != null && _economy.League == snapshot.League
                && _economy.UpdatedAtUtc == snapshot.UpdatedAtUtc && _economy.SchemaVersion == snapshot.SchemaVersion)
            {
                return;
            }

            if (_economy == null || !_economy.IsUsable(league, DateTimeOffset.UtcNow)
                || string.Equals(snapshot.League, league, StringComparison.OrdinalIgnoreCase))
            {
                _economy = snapshot;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or OperationCanceledException)
        {
            Logger.Debug(ex, "Could not update the filter economy. The previous snapshot remains available.");
        }
    }

    public string SelectedFilterStyle
    {
        get
        {
            var player = _playerService.ActivePlayer;
            var style = player == null ? _pendingFilterStyle : player.SelectedFilterStyle;
            return style != null && StyleFolders.ContainsKey(style) ? style : DefaultStyle;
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

    public bool ItemFilterEnabled => _settingsService.ItemFilterEnabled;

    public string SelectedBaseFilter
    {
        get
        {
            var player = _playerService.ActivePlayer;
            var selectedFilter = player == null ? _pendingBaseFilter : player.SelectedBaseFilter;
            return BaseFilters.Contains(selectedFilter) ? selectedFilter : BaseFilters[1];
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

    public bool HighlightWeapon
    {
        get => _playerService.ActivePlayer?.HighlightWeapon ?? _pendingHighlightWeapon;
        set
        {
            var player = _playerService.ActivePlayer;
            if (player == null)
            {
                _pendingHighlightWeapon = value;
            }
            else if (player.HighlightWeapon != value)
            {
                player.HighlightWeapon = value;
                _playerService.Save();
            }
        }
    }

    public bool HasCustomNinjaSound => AssetService.Exists(SoundService.NinjaFilterSoundFileName);

    public bool HighlightValuableItems
    {
        get => _playerService.ActivePlayer?.HighlightValuableItems ?? _pendingHighlightValuableItems;
        set
        {
            var player = _playerService.ActivePlayer;
            if (player == null)
            {
                _pendingHighlightValuableItems = value;
            }
            else if (player.HighlightValuableItems != value)
            {
                player.HighlightValuableItems = value;
                _playerService.Save();
            }
        }
    }

    public string StandaloneWeaponClass
    {
        get
        {
            var weaponClass = _playerService.ActivePlayer is { } player
                ? player.StandaloneWeaponClass
                : _pendingStandaloneWeaponClass;
            return weaponClass != null && ItemBaseTypes.WeaponClasses.Contains(weaponClass) ? weaponClass : null;
        }

        set
        {
            var player = _playerService.ActivePlayer;
            if (player == null)
            {
                _pendingStandaloneWeaponClass = value;
            }
            else if (player.StandaloneWeaponClass != value)
            {
                player.StandaloneWeaponClass = value;
                _playerService.Save();
            }
        }
    }

    public bool HighlightBuildAttribute => _playerService.ActivePlayer?.HighlightBuildAttribute ?? _pendingHighlightBuildAttribute;

    internal IReadOnlyList<string> CustomAttributes => NormalizeAttributes(_playerService.ActivePlayer is { } player
        ? (_build == null ? player.StandaloneAttributes : player.BuildAttributeSelection)
        : (_build == null ? _pendingStandaloneAttributes : _pendingBuildAttributeSelection));

    public void SetPreferredAttributes(IEnumerable<string> attributes)
    {
        var selection = NormalizeAttributes(attributes);
        var player = _playerService.ActivePlayer;
        if (_build != null)
        {
            if (player == null)
            {
                _pendingBuildAttributeSelection = selection.Length > 0 ? selection : null;
            }
            else if (!NormalizeAttributes(player.BuildAttributeSelection).SequenceEqual(selection))
            {
                player.BuildAttributeSelection = selection.Length > 0 ? selection : null;
                _playerService.Save();
            }
        }
        else if (player == null)
        {
            _pendingStandaloneAttributes = selection;
        }
        else if (player.StandaloneAttributes == null || !player.StandaloneAttributes.SequenceEqual(selection))
        {
            player.StandaloneAttributes = selection;
            _playerService.Save();
        }
    }

    private static string[] NormalizeAttributes(IEnumerable<string> attributes) => (attributes ?? [])
        .Where(attribute => attribute is "Str" or "Dex" or "Int")
        .Distinct(StringComparer.Ordinal)
        .Take(2)
        .ToArray();

    public string BuildAttributeItemClass
    {
        get
        {
            var itemClass = _playerService.ActivePlayer is { } player
                ? player.BuildAttributeItemClass
                : _pendingBuildAttributeItemClass;
            return ItemBaseTypes.AttributeItemClasses.Contains(itemClass) ? itemClass : null;
        }
    }

    public void SetBuildAttributeFilter(bool enabled, string itemClass)
    {
        var player = _playerService.ActivePlayer;
        if (player == null)
        {
            _pendingHighlightBuildAttribute = enabled;
            _pendingBuildAttributeItemClass = itemClass;
        }
        else if (player.HighlightBuildAttribute != enabled || player.BuildAttributeItemClass != itemClass)
        {
            player.HighlightBuildAttribute = enabled;
            player.BuildAttributeItemClass = itemClass;
            _playerService.Save();
        }
    }

    internal IReadOnlyList<string> PreferredAttributes
    {
        get
        {
            var selection = CustomAttributes;
            return selection.Count > 0 ? selection : _build?.PreferredAttributes ?? [];
        }
    }

    internal string BuildAttributeRule => HighlightBuildAttribute
        ? ItemBaseTypes.GetAttributeRule(PreferredAttributes, BuildAttributeItemClass)
        : null;

    internal string BuildFilterRule
    {
        get
        {
            var weaponClass = _build == null ? StandaloneWeaponClass : _build.SelectedWeaponClass;
            var weaponRule = HighlightWeapon ? ItemBaseTypes.GetWeaponRule(weaponClass) : null;
            var attributeRule = BuildAttributeRule;
            if (weaponRule != null)
            {
                weaponRule = "# Build - weapon progression\n" + weaponRule;
            }

            if (attributeRule != null)
            {
                attributeRule = "# Build - related armour\n" + attributeRule;
            }

            return attributeRule == null ? weaponRule : FilterText.Compose(weaponRule, attributeRule);
        }
    }

    internal bool IsSelectedFilterCurrent => _saveLock.CurrentCount != 0
        && _files.Exists
        && (ApplyInGameAsync == null || _lastApplied)
        && Volatile.Read(ref _lastSavedFilter) == GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle);

    internal void SetBuild(Build build)
    {
        if (!string.Equals(_build?.FilePath, build?.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            _pendingBuildAttributeSelection = null;
        }

        _build = build;
    }

    public string SelectedBaseFilterUrl => GetBaseFilterUrl(SelectedBaseFilter, SelectedFilterStyle);

    public void UpdateItemFilterEnabled(bool isEnabled)
    {
        if (_settingsService.ItemFilterEnabled == isEnabled)
        {
            return;
        }

        _settingsService.ItemFilterEnabled = isEnabled;
        _lastApplied = false;
        _settingsService.Save(raiseEvent: false);
    }

    public void ClearPending()
    {
        _pendingBaseFilter = null;
        _pendingFilterStyle = null;
        _pendingAdditionalFilter = null;
        _pendingHighlightWeapon = false;
        _pendingHighlightValuableItems = false;
        _pendingStandaloneWeaponClass = null;
        _pendingHighlightBuildAttribute = false;
        _pendingBuildAttributeItemClass = null;
        _pendingStandaloneAttributes = null;
        _pendingBuildAttributeSelection = null;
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

        if (_pendingHighlightWeapon && !player.HighlightWeapon)
        {
            player.HighlightWeapon = true;
            changed = true;
        }

        if (_pendingHighlightValuableItems && !player.HighlightValuableItems)
        {
            player.HighlightValuableItems = true;
            changed = true;
        }

        if (_pendingStandaloneWeaponClass != null && player.StandaloneWeaponClass == null)
        {
            player.StandaloneWeaponClass = _pendingStandaloneWeaponClass;
            changed = true;
        }

        if (_pendingHighlightBuildAttribute && !player.HighlightBuildAttribute)
        {
            player.HighlightBuildAttribute = true;
            changed = true;
        }

        if (_pendingBuildAttributeItemClass != null && player.BuildAttributeItemClass == null)
        {
            player.BuildAttributeItemClass = _pendingBuildAttributeItemClass;
            changed = true;
        }

        if (_pendingStandaloneAttributes is { Length: > 0 } && NormalizeAttributes(player.StandaloneAttributes).Length == 0)
        {
            player.StandaloneAttributes = _pendingStandaloneAttributes;
            changed = true;
        }

        if (_pendingBuildAttributeSelection is { Length: > 0 }
            && _build != null && string.Equals(_build.FilePath, player.BuildPath, StringComparison.OrdinalIgnoreCase)
            && NormalizeAttributes(player.BuildAttributeSelection).Length == 0)
        {
            player.BuildAttributeSelection = _pendingBuildAttributeSelection;
            changed = true;
        }

        ClearPending();

        if (changed)
        {
            _playerService.Save();
        }
    }

    public async Task<bool> SaveFilter(string baseFilter, string additionalFilter, bool applyInGame = true, string style = null, Func<bool> canApplyInGame = null)
    {
        if (!BaseFilters.Contains(baseFilter))
        {
            return false;
        }

        var player = _playerService.ActivePlayer;
        var selectedStyle = style ?? SelectedFilterStyle;
        if (!GetAvailableStyles(baseFilter).Contains(selectedStyle))
        {
            return false;
        }

        if (player == null)
        {
            _pendingBaseFilter = baseFilter;
            _pendingFilterStyle = selectedStyle;
            _pendingAdditionalFilter = additionalFilter;
        }
        else if (player.SelectedBaseFilter != baseFilter || player.SelectedFilterStyle != selectedStyle
            || player.AdditionalFilter != additionalFilter)
        {
            player.SelectedBaseFilter = baseFilter;
            player.SelectedFilterStyle = selectedStyle;
            player.AdditionalFilter = additionalFilter;
            _playerService.Save();
        }

        return await SaveSelectedFilterAsync(applyInGame, canApplyInGame);
    }

    private async Task<bool> SaveSelectedFilterAsync(bool applyInGame, Func<bool> canApplyInGame)
    {
        var player = _playerService.ActivePlayer;
        var build = _build;
        var selection = GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle);
        bool Current() => !_lifetime.IsCancellationRequested && player == _playerService.ActivePlayer && build == _build
            && selection == GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle);

        try
        {
            await _saveLock.WaitAsync(_lifetime);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        try
        {
            if (!Current())
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(selection.BaseFilterUrl))
            {
                return false;
            }

            var downloadedBaseFilter = await GetBaseFilterContentAsync(selection.BaseFilterUrl);
            if (string.IsNullOrWhiteSpace(downloadedBaseFilter) || !Current())
            {
                return false;
            }

            var valuableRules = string.Empty;
            if (selection.HighlightValuableItems)
            {
                await UpdateEconomyAsync();
                var economy = _economy;
                if (economy?.IsUsable(_defaultEconomyLeague, DateTimeOffset.UtcNow) == true)
                {
                    var validBaseTypes = ItemBaseTypes.All.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
                    valuableRules = FilterText.GetValuableItemRules(economy.Items.Where(item => item != null
                        && economy.CoveredCategories.Contains(item.Category) && validBaseTypes.Contains(item.BaseType)),
                        economy.SchemaVersion == 2, selection.CustomSoundPath);
                }
            }

            if (!string.IsNullOrWhiteSpace(valuableRules))
            {
                valuableRules = "# Exceptional - 10+ Divine Orbs\n" + valuableRules;
            }

            var rules = FilterText.Compose(selection.AdditionalRules, FilterText.Compose(valuableRules, selection.BuildRules));
            var content = FilterText.Compose(rules, downloadedBaseFilter);

            if (!Current())
            {
                return false;
            }

            var matchesPrevious = _lastWrittenContent != null && await _files.MatchesContentAsync(_lastWrittenContent, _lifetime);
            if (!Current())
            {
                return false;
            }

            if (!matchesPrevious || content != _lastWrittenContent)
            {
                await _files.WriteAsync(null, content, _lifetime, Current);
                _lastWrittenContent = content;
                _lastApplied = false;
            }

            if (!Current())
            {
                return false;
            }

            Volatile.Write(ref _lastSavedFilter, selection);
            var apply = ApplyInGameAsync;
            if ((applyInGame && !ItemFilterEnabled) || (canApplyInGame != null && (apply == null || !canApplyInGame())))
            {
                return false;
            }

            if (applyInGame && apply != null)
            {
                _lastApplied = false;
                await apply(ItemFilterFiles.FilterName);
                if (!Current() || apply != ApplyInGameAsync)
                {
                    return false;
                }

                _lastApplied = true;
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not save or apply the item filter.");
            return false;
        }
        finally
        {
            _saveLock.Release();
        }
    }

    private FilterSelection GetFilterSelection(string baseFilter, string additionalFilter, string style)
        => new(GetBaseFilterUrl(baseFilter, style), additionalFilter?.TrimEnd() ?? string.Empty,
            BuildFilterRule, HighlightValuableItems, GetCustomNinjaSoundPath());

    private string GetCustomNinjaSoundPath() => HighlightValuableItems && HasCustomNinjaSound
        ? AssetService.GetFilePath(SoundService.NinjaFilterSoundFileName)
        : null;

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
        var content = await _files.GetBaseAsync(baseFilterUrl, _lifetime);
        var version = FilterText.GetVersion(content);
        if (version != null)
        {
            FilterVersion = version;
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
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            Logger.Debug(ex, "Could not refresh the NeverSink filter version.");
        }
    }

    public async Task<bool> RefreshFilterAsync(bool applyInGame, bool onlyIfNewer = true, Func<bool> canApplyInGame = null)
    {
        var player = _playerService.ActivePlayer;
        var selection = GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle);
        var url = selection.BaseFilterUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        try
        {
            _files.Invalidate(url);
            if (selection.HighlightValuableItems)
            {
                _files.Invalidate(EconomyUrl);
            }

            if (!onlyIfNewer)
            {
                return await SaveSelectedFilterAsync(applyInGame, canApplyInGame);
            }

            var previousVersion = FilterVersion;
            await GetBaseFilterContentAsync(url);
            if (player != _playerService.ActivePlayer
                || selection != GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle)
                || (!HighlightValuableItems && previousVersion == FilterVersion && !string.IsNullOrEmpty(previousVersion)))
            {
                return false;
            }

            return await SaveSelectedFilterAsync(applyInGame, canApplyInGame);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            Logger.Debug(ex, "Could not refresh the NeverSink filter.");
            return false;
        }
    }

    private sealed record FilterSelection(string BaseFilterUrl, string AdditionalRules, string BuildRules,
        bool HighlightValuableItems, string CustomSoundPath);
}
