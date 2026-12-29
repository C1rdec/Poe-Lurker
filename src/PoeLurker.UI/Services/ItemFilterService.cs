//-----------------------------------------------------------------------
// <copyright file="ItemFilterService.cs" company="Wohs Inc.">
//     Copyright Â© Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Services;

using System;
using System.Collections.Generic;
using System.Diagnostics;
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

    private const int VeryStrictIndex = 4;
    private const string HideExaltedOrbsRule = "Hide\n    BaseType == \"Exalted Orb\"";
    private const string HideSupportGemsRule = "Hide\n    BaseType \"Uncut Support Gem (Level 1)\" \"Uncut Support Gem (Level 2)\" \"Uncut Support Gem (Level 3)\" \"Uncut Support Gem (Level 4)\" \"Uncut Support Gem (Level 5)\"";

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan FilterApplyDelay = TimeSpan.FromMilliseconds(250);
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
    private bool _lastApplied;
    private Build _build;
    private FilterSelection _lastSavedFilter;
    private volatile PendingFilterApply _pendingFilterApply;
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
            var economy = _economy;
            if (!HighlightValuableItems)
            {
                return _defaultEconomyLeague ?? economy?.League ?? "League unavailable";
            }

            if (economy == null)
            {
                return _defaultEconomyLeague ?? "Economy unavailable";
            }

            return economy.League;
        }
    }

    public string EconomyUpdatedAgo
    {
        get
        {
            var economy = _economy;
            if (economy == null || (!HighlightValuableItems
                && !string.Equals(economy.League, EconomyStatus, StringComparison.OrdinalIgnoreCase)))
            {
                return string.Empty;
            }

            var now = DateTimeOffset.UtcNow;
            return FormatEconomyAge(now - economy.UpdatedAtUtc)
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
            var challengeLeague = await GetChallengeLeagueAsync();
            _defaultEconomyLeague = challengeLeague ?? _defaultEconomyLeague;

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

    public async Task RefreshEconomyLeagueAsync()
    {
        if (string.IsNullOrWhiteSpace(_defaultEconomyLeague))
        {
            var league = await GetChallengeLeagueAsync();
            _defaultEconomyLeague ??= league;
        }
    }

    private async Task<string> GetChallengeLeagueAsync()
    {
        if (_poe2Ninja == null)
        {
            return null;
        }

        try
        {
            var leagues = await _poe2Ninja.GetLeaguesAsync(_lifetime);
            return leagues.FirstOrDefault()?.Id;
        }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or OperationCanceledException)
        {
            Logger.Debug(ex, "Could not discover the default filter economy league.");
            return null;
        }
    }

    public string SelectedFilterStyle
    {
        get
        {
            var player = _playerService.SettingsPlayer;
            var style = player.SelectedFilterStyle;
            return style != null && StyleFolders.ContainsKey(style) ? style : DefaultStyle;
        }

        set
        {
            var player = _playerService.SettingsPlayer;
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
            var player = _playerService.SettingsPlayer;
            var selectedFilter = player.SelectedBaseFilter;
            return BaseFilters.Contains(selectedFilter) ? selectedFilter : BaseFilters[1];
        }

        set
        {
            var player = _playerService.SettingsPlayer;
            player.SelectedBaseFilter = value;
            _playerService.Save();
        }
    }

    public string AdditionalFilter
    {
        get
        {
            var player = _playerService.SettingsPlayer;
            return player.AdditionalFilter;
        }

        set
        {
            var player = _playerService.SettingsPlayer;
            player.AdditionalFilter = value;
            _playerService.Save();
        }
    }

    public bool SupportsHideOverrides(string baseFilter) => Array.IndexOf(BaseFilters, baseFilter) >= VeryStrictIndex;

    public bool HideExaltedOrbs
    {
        get => _playerService.SettingsPlayer.HideExaltedOrbs;
        set
        {
            _playerService.SettingsPlayer.HideExaltedOrbs = value;
            _playerService.Save();
        }
    }

    public bool HideSupportGems
    {
        get => _playerService.SettingsPlayer.HideSupportGems;
        set
        {
            _playerService.SettingsPlayer.HideSupportGems = value;
            _playerService.Save();
        }
    }

    public bool HighlightWeapon
    {
        get => _playerService.SettingsPlayer.HighlightWeapon;
        set
        {
            var player = _playerService.SettingsPlayer;
            if (player.HighlightWeapon != value)
            {
                player.HighlightWeapon = value;
                _playerService.Save();
            }
        }
    }

    public bool HasCustomNinjaSound => AssetService.Exists(SoundService.NinjaFilterSoundFileName);

    public bool HideLowValueUniques
    {
        get => _playerService.SettingsPlayer.HideLowValueUniques;
        set
        {
            _playerService.SettingsPlayer.HideLowValueUniques = value;
            _playerService.Save();
        }
    }

    public int MinimumUniqueExaltedValue
    {
        get => Math.Clamp(_playerService.SettingsPlayer.MinimumUniqueExaltedValue ?? 5, 1, 25);
        set
        {
            _playerService.SettingsPlayer.MinimumUniqueExaltedValue = Math.Clamp(value, 1, 25);
            _playerService.Save();
        }
    }

    public bool FilterTablets
    {
        get => _playerService.SettingsPlayer.FilterTablets;
        set
        {
            _playerService.SettingsPlayer.FilterTablets = value;
            _playerService.Save();
        }
    }

    public bool HighlightValuableItems
    {
        get => _playerService.SettingsPlayer.HighlightValuableItems;
        set
        {
            var player = _playerService.SettingsPlayer;
            if (player.HighlightValuableItems != value)
            {
                player.HighlightValuableItems = value;
                _playerService.Save();
            }
        }
    }

    public string StandaloneWeaponClass
    {
        get => GetWeaponClass(null, ItemDataLoader.Default.Current);

        set
        {
            var player = _playerService.SettingsPlayer;
            if (player.StandaloneWeaponClass != value)
            {
                player.StandaloneWeaponClass = value;
                _playerService.Save();
            }
        }
    }

    public bool HighlightBuildAttribute => _playerService.SettingsPlayer.HighlightBuildAttribute;

    internal IReadOnlyList<string> CustomAttributes => NormalizeAttributes(_build == null
        ? _playerService.SettingsPlayer.StandaloneAttributes
        : _playerService.SettingsPlayer.BuildAttributeSelection);

    public void SetPreferredAttributes(IEnumerable<string> attributes)
    {
        var selection = NormalizeAttributes(attributes);
        var player = _playerService.SettingsPlayer;
        if (_build != null)
        {
            if (!NormalizeAttributes(player.BuildAttributeSelection).SequenceEqual(selection))
            {
                player.BuildAttributeSelection = selection.Length > 0 ? selection : null;
                _playerService.Save();
            }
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

    public void SetBuildAttributeFilter(bool enabled)
    {
        var player = _playerService.SettingsPlayer;
        if (player.HighlightBuildAttribute != enabled)
        {
            player.HighlightBuildAttribute = enabled;
            _playerService.Save();
        }
    }

    internal string GetWeaponClass(Build build, ItemBaseTypes catalog)
    {
        var player = _playerService.SettingsPlayer;
        return catalog.GetSelectedWeaponClass(build, build == null ? player.StandaloneWeaponClass : player.BuildWeaponClass);
    }

    internal string GetWeaponElement(Build build, ItemBaseTypes catalog, string weaponClass)
    {
        var player = _playerService.SettingsPlayer;
        return build == null ? player.StandaloneWeaponElement
            : player.BuildWeaponElement ?? catalog.InferWeaponElement(build, weaponClass);
    }

    internal void SetWeaponElement(string value)
    {
        var player = _playerService.SettingsPlayer;
        if (_build == null)
        {
            player.StandaloneWeaponElement = value;
        }
        else
        {
            player.BuildWeaponElement = value ?? string.Empty;
        }

        _playerService.Save();
    }

    internal IReadOnlyList<string> PreferredAttributes => GetPreferredAttributes(ItemDataLoader.Default.Current);

    private IReadOnlyList<string> GetPreferredAttributes(ItemBaseTypes catalog)
    {
        var selection = CustomAttributes;
        return selection.Count > 0 ? selection : _build?.IsImportedGuide == true
            ? catalog.InferGuideAttributes(_build)
            : _build?.PreferredAttributes ?? [];
    }

    internal string BuildAttributeRule => GetBuildAttributeRule(ItemDataLoader.Default.Current);

    private string GetBuildAttributeRule(ItemBaseTypes catalog) => HighlightBuildAttribute
        ? catalog.GetAttributeRule(GetPreferredAttributes(catalog))
        : null;

    internal string BuildFilterRule => GetBuildFilterRule(ItemDataLoader.Default.Current);

    private string GetBuildFilterRule(ItemBaseTypes catalog)
    {
        var weaponClass = HighlightWeapon ? GetWeaponClass(_build, catalog) : null;
        var weaponRule = weaponClass == null ? null : catalog.GetWeaponRule(weaponClass, GetWeaponElement(_build, catalog, weaponClass));
        var attributeRule = GetBuildAttributeRule(catalog);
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

    internal bool IsSelectedFilterCurrent => _saveLock.CurrentCount != 0
        && _files.HasFilterFiles
        && (ApplyInGameAsync == null || _lastApplied)
        && Volatile.Read(ref _lastSavedFilter) == GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle);

    internal void SetBuild(Build build)
    {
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

    public async Task<bool> SaveFilter(string baseFilter, string additionalFilter, bool applyInGame = true,
        string style = null, Func<bool> canApplyInGame = null, bool debounce = false)
    {
        if (!BaseFilters.Contains(baseFilter))
        {
            return false;
        }

        var player = _playerService.SettingsPlayer;
        var selectedStyle = style ?? SelectedFilterStyle;
        if (!GetAvailableStyles(baseFilter).Contains(selectedStyle))
        {
            return false;
        }

        if (player.SelectedBaseFilter != baseFilter || player.SelectedFilterStyle != selectedStyle
            || player.AdditionalFilter != additionalFilter)
        {
            player.SelectedBaseFilter = baseFilter;
            player.SelectedFilterStyle = selectedStyle;
            player.AdditionalFilter = additionalFilter;
            _playerService.Save();
        }

        return debounce
            ? await DebounceFilterApplyAsync(player, applyInGame, canApplyInGame)
            : await SaveSelectedFilterAsync(applyInGame, canApplyInGame);
    }

    private Task<bool> DebounceFilterApplyAsync(Player player, bool applyInGame, Func<bool> canApplyInGame)
    {
        // Overlay requests run on the dispatcher and share the result of the final save.
        var pending = _pendingFilterApply;
        if (pending == null || pending.Player != player || pending.HasStarted)
        {
            pending = new PendingFilterApply(player);
            _pendingFilterApply = pending;
        }

        pending.LastRequestTimestamp = Stopwatch.GetTimestamp();
        pending.ApplyInGame = applyInGame;
        pending.CanApplyInGame = canApplyInGame;
        return pending.Completion ??= RunPendingFilterApplyAsync(pending);
    }

    private async Task<bool> RunPendingFilterApplyAsync(PendingFilterApply pending)
    {
        try
        {
            var remaining = FilterApplyDelay;
            do
            {
                await Task.Delay(remaining, _lifetime);
                if (_pendingFilterApply != pending || pending.Player != _playerService.SettingsPlayer)
                {
                    return false;
                }

                remaining = FilterApplyDelay - Stopwatch.GetElapsedTime(pending.LastRequestTimestamp);
            }
            while (remaining > TimeSpan.Zero);

            pending.HasStarted = true;
            return await SaveSelectedFilterAsync(pending.ApplyInGame && ItemFilterEnabled, pending.CanApplyInGame, pending);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            if (_pendingFilterApply == pending)
            {
                _pendingFilterApply = null;
            }
        }
    }

    private async Task<bool> SaveSelectedFilterAsync(bool applyInGame, Func<bool> canApplyInGame, PendingFilterApply scheduled = null)
    {
        var player = _playerService.SettingsPlayer;
        var build = _build;
        var selection = GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle);
        bool Current()
        {
            var pending = _pendingFilterApply;
            return !_lifetime.IsCancellationRequested && player == _playerService.SettingsPlayer && build == _build
                && (scheduled != null ? pending == scheduled : pending == null || pending.Player != player)
                && selection == GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle, selection.Catalog);
        }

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
            var lowValueUniqueRule = string.Empty;
            var tabletRules = string.Empty;
            if (selection.UsesEconomy)
            {
                await UpdateEconomyAsync();
                var economy = _economy;
                if (economy?.IsUsable(_defaultEconomyLeague, DateTimeOffset.UtcNow) == true)
                {
                    var items = economy.Items.Where(item => item != null
                        && economy.CoveredCategories.Contains(item.Category) && selection.Catalog.BaseNames.Contains(item.BaseType));
                    if (selection.HighlightValuableItems)
                    {
                        valuableRules = FilterText.GetValuableItemRules(items,
                            economy.SchemaVersion == 2, selection.CustomSoundPath);
                    }

                    if (selection.MinimumUniqueExaltedValue is int minimum && economy.SchemaVersion == 2)
                    {
                        lowValueUniqueRule = FilterText.GetLowValueUniqueRule(items, economy.DivineRates["exalted"], minimum);
                    }

                    if (selection.FilterTablets && economy.SchemaVersion == 2)
                    {
                        tabletRules = FilterText.GetTabletRules(items, economy.DivineRates["exalted"],
                            economy.ChaosEquivalent ?? economy.DivineRates.GetValueOrDefault("chaos"));
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(valuableRules))
            {
                valuableRules = "# Exceptional - 10+ Divine Orbs\n" + valuableRules;
            }

            var rules = FilterText.Compose(tabletRules, FilterText.Compose(lowValueUniqueRule, selection.BuildRules));
            if (selection.HideSupportGems)
            {
                rules = FilterText.Compose(HideSupportGemsRule, rules);
            }

            if (selection.HideExaltedOrbs)
            {
                rules = FilterText.Compose(HideExaltedOrbsRule, rules);
            }

            rules = FilterText.Compose(valuableRules, rules);
            rules = FilterText.Compose(selection.AdditionalRules, rules);

            if (!Current())
            {
                return false;
            }

            var matchesContent = await _files.MatchesContentAsync(rules, downloadedBaseFilter, _lifetime);
            if (!Current())
            {
                return false;
            }

            if (!matchesContent)
            {
                await _files.WriteAsync(rules, downloadedBaseFilter, _lifetime, Current);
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

    private FilterSelection GetFilterSelection(string baseFilter, string additionalFilter, string style, ItemBaseTypes catalog = null)
    {
        catalog ??= ItemDataLoader.Default.Current;
        var supportsHideOverrides = SupportsHideOverrides(baseFilter);
        return new(GetBaseFilterUrl(baseFilter, style), additionalFilter?.TrimEnd() ?? string.Empty,
            GetBuildFilterRule(catalog), HighlightValuableItems, GetCustomNinjaSoundPath(),
            HideLowValueUniques ? MinimumUniqueExaltedValue : null, FilterTablets,
            supportsHideOverrides && HideExaltedOrbs, supportsHideOverrides && HideSupportGems, catalog);
    }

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
        var player = _playerService.SettingsPlayer;
        var selection = GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle);
        var url = selection.BaseFilterUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        try
        {
            _files.Invalidate(url);
            if (selection.UsesEconomy)
            {
                _files.Invalidate(EconomyUrl);
            }

            if (!onlyIfNewer)
            {
                return await SaveSelectedFilterAsync(applyInGame, canApplyInGame);
            }

            var previousVersion = FilterVersion;
            await GetBaseFilterContentAsync(url);
            if (player != _playerService.SettingsPlayer
                || selection != GetFilterSelection(SelectedBaseFilter, AdditionalFilter, SelectedFilterStyle, selection.Catalog)
                || (!selection.UsesEconomy && previousVersion == FilterVersion && !string.IsNullOrEmpty(previousVersion)))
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

    private sealed class PendingFilterApply(Player player)
    {
        public Player Player { get; } = player;
        public long LastRequestTimestamp { get; set; }
        public bool ApplyInGame { get; set; }
        public Func<bool> CanApplyInGame { get; set; }
        public bool HasStarted { get; set; }
        public Task<bool> Completion { get; set; }
    }

    private sealed record FilterSelection(string BaseFilterUrl, string AdditionalRules, string BuildRules,
        bool HighlightValuableItems, string CustomSoundPath, int? MinimumUniqueExaltedValue, bool FilterTablets,
        bool HideExaltedOrbs, bool HideSupportGems, ItemBaseTypes Catalog)
    {
        public bool UsesEconomy => HighlightValuableItems || MinimumUniqueExaltedValue.HasValue || FilterTablets;
    }
}
