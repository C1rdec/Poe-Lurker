//-----------------------------------------------------------------------
// <copyright file="GithubService.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using PoeLurker.Core.Models;
using PoeLurker.Patreon.Models.Ninja;

/// <summary>
/// Represents the Github Service.
/// </summary>
/// <seealso cref="PoeLurker.Core.Services.HttpServiceBase" />
public class GithubService : HttpServiceBase
{
    private const string DataUrl = "https://raw.githubusercontent.com/C1rdec/Poe-Lurker/main/assets/Data/";
    private const string DivineRatesUrl = "https://raw.githubusercontent.com/C1rdec/Poe-Lurker/poe2-economy-data/poe2-divine-rates.json";
    private const string FactionWarUrl = "https://raw.githubusercontent.com/C1rdec/Poe-Lurker/poe2-faction-war-data/poe2-faction-war.json";
    private static readonly TimeSpan DivineRatesRefreshInterval = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly object _cacheLock = new();
    private Task<List<Gem>> _gemsTask;
    private Task<List<UniqueItem>> _itemsTask;
    private Task<CurrencyLine> _divineRatesTask;
    private DateTimeOffset _divineRatesFreshUntil;
    private IReadOnlyList<WikiItem> _searchIndex = [];

    public GithubService(HttpClient client) : base(client)
    {
    }

    public Task<List<Gem>> Gems()
    {
        lock (_cacheLock)
        {
            if (_gemsTask == null || _gemsTask.IsFaulted || _gemsTask.IsCanceled)
            {
                _gemsTask = LoadAsync<Gem>("GemInfo.json");
            }

            return _gemsTask;
        }
    }

    public Task<List<UniqueItem>> Uniques()
    {
        lock (_cacheLock)
        {
            if (_itemsTask == null || _itemsTask.IsFaulted || _itemsTask.IsCanceled)
            {
                _itemsTask = LoadAsync<UniqueItem>("UniqueInfo.json");
            }

            return _itemsTask;
        }
    }

    public async Task LoadSearchIndexAsync(CancellationToken token)
    {
        var gems = Gems();
        var uniques = Uniques();
        await Task.WhenAll(gems, uniques).WaitAsync(token);
        _searchIndex = (await gems).Concat<WikiItem>(await uniques).ToArray();
    }

    /// <summary>Gets the Divine Orb price in Chaos Orbs from the published PoE 2 challenge league snapshot.</summary>
    public Task<CurrencyLine> GetPoe2DivineCurrencyLineAsync(CancellationToken token = default)
    {
        lock (_cacheLock)
        {
            if (_divineRatesTask == null || _divineRatesTask.IsFaulted || _divineRatesTask.IsCanceled
                || (_divineRatesTask.IsCompleted && DateTimeOffset.UtcNow >= _divineRatesFreshUntil))
            {
                _divineRatesFreshUntil = DateTimeOffset.UtcNow + DivineRatesRefreshInterval;
                _divineRatesTask = LoadDivineRatesAsync();
            }

            return _divineRatesTask.WaitAsync(token);
        }
    }

    private async Task<CurrencyLine> LoadDivineRatesAsync()
    {
        var json = await GetText(DivineRatesUrl).ConfigureAwait(false);
        var snapshot = JsonSerializer.Deserialize<DivineRatesSnapshot>(json, Options);
        if (snapshot?.ChaosEquivalent is not double rate || rate <= 0 || !double.IsFinite(rate))
        {
            return null;
        }

        return new CurrencyLine
        {
            CurrencyTypeName = snapshot.CurrencyTypeName,
            ChaosEquivalent = rate,
            BuyLine = snapshot.ReceiveSparkLine,
        };
    }

    private sealed record DivineRatesSnapshot(string CurrencyTypeName, double? ChaosEquivalent, SparkLine ReceiveSparkLine);

    /// <summary>Gets castle ownership counts and weapon readiness from the published PoE 2 faction war snapshot.</summary>
    public async Task<FactionWarStandings> GetPoe2FactionWarStandingsAsync(CancellationToken token = default)
    {
        var json = await GetText(FactionWarUrl, token).ConfigureAwait(false);
        var snapshot = JsonSerializer.Deserialize<FactionWarSnapshot>(json, Options);
        if (snapshot?.Data is not { Length: > 0 } castles)
        {
            return null;
        }

        var intactCastles = castles.Where(castle => castle?.Flags?.Destroyed != true).ToArray();
        var weaponCastle = intactCastles.FirstOrDefault(castle => castle?.Flags is { WeaponPreparing: true })
            ?? intactCastles.FirstOrDefault(castle => castle?.Flags is { WeaponPrepared: true } or { HasWeapon: true });
        var standings = new FactionWarStandings(
            intactCastles.Count(castle => castle?.Faction == "Ezomyte"),
            intactCastles.Count(castle => castle?.Faction == "Maraketh"),
            intactCastles.Count(castle => castle?.Faction == "Karui"))
        {
            WeaponCastleFaction = weaponCastle?.Faction,
            WeaponCastleAccount = weaponCastle?.Account,
            WeaponReadyAt = weaponCastle?.Flags.WeaponPreparing == true
                ? ParseCastleTime(weaponCastle.WeaponReadyAt) : null,
            UpdatedAt = ParseCastleTime(snapshot.Meta?.LastUpdate),
            Castles = castles
                .OfType<FactionWarCastleData>()
                .Where(castle => castle.Index.HasValue && castle.X.HasValue && castle.Y.HasValue)
                .Select(castle => new FactionWarCastle(castle.Index.Value, castle.X.Value, castle.Y.Value,
                    castle.Faction, castle.Account, castle.AdjacentCastleIndices ?? Array.Empty<int>(),
                    ReferenceEquals(castle, weaponCastle))
                {
                    IsDestroyed = castle.Flags?.Destroyed == true,
                    CapturedAt = ParseCastleTime(castle.Captured),
                })
                .ToArray(),
        };

        return standings.Total == intactCastles.Length ? standings : null;
    }

    private static DateTimeOffset? ParseCastleTime(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : null;

    private sealed record FactionWarSnapshot(FactionWarCastleData[] Data, FactionWarSnapshotMeta Meta);

    private sealed record FactionWarSnapshotMeta([property: JsonPropertyName("last_update")] string LastUpdate);

    private sealed record FactionWarCastleData(
        int? Index,
        [property: JsonPropertyName("block_x")] int? X,
        [property: JsonPropertyName("block_y")] int? Y,
        string Faction,
        string Account,
        string Captured,
        FactionWarCastleFlags Flags,
        [property: JsonPropertyName("adjacent_castle_indices")] int[] AdjacentCastleIndices,
        [property: JsonPropertyName("weapon_ready_at")] string WeaponReadyAt);

    private sealed record FactionWarCastleFlags(bool WeaponPreparing, bool WeaponPrepared, bool HasWeapon, bool Destroyed);

    public IEnumerable<WikiItem> Search(string value)
        => string.IsNullOrEmpty(value)
            ? []
            : _searchIndex.Where(item => item.Name?.Contains(value, StringComparison.OrdinalIgnoreCase) == true).Take(10);

    private async Task<List<T>> LoadAsync<T>(string file)
        => JsonSerializer.Deserialize<List<T>>(await GetText(DataUrl + file).ConfigureAwait(false), Options) ?? [];
}
