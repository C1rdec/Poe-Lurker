using System.Net;
using System.Text.Json;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using Xunit;

namespace PoeLurker.Core.Tests;

public class ServiceTests
{
    [Theory]
    [InlineData("[LOADING SCREEN] (Felled Hideout) Duration = 0.726935 seconds", true)]
    [InlineData("[LOADING SCREEN] (The Riverbank) Duration = 10.1 seconds", true)]
    [InlineData("[LOADING SCREEN] (Felled Hideout) Duration = unknown seconds", false)]
    [InlineData("[LOADING SCREEN] (Felled Hideout) Duration = seconds", false)]
    [InlineData("[ENGINE] Loading state active: FALSE", false)]
    [InlineData(": @Player: [LOADING SCREEN] (Felled Hideout) Duration = 0.726935 seconds", false)]
    public void RecognizesCompletedLoadingScreen(string message, bool recognized)
    {
        var line = $"2026/12/21 12:00:00 12345678 2627f16d [INFO Client 1234] {message}";

        Assert.Equal(recognized, ClientLurker.IsLoadingScreenCompleted(line));
    }

    [Fact]
    public void LatestLevelUpSurvivesOutOfOrderEventsAndPersistence()
    {
        var player = JsonSerializer.Deserialize<Player>("""{"Name":"Existing","Levels":[85]}""")!;
        Assert.Null(player.LastLevelUpAt);

        var latest = new DateTime(2026, 12, 17, 12, 0, 0);
        player.AddLevel(88, latest);
        player.AddLevel(87, latest);
        player.AddLevel(86, latest.AddMinutes(-1));

        var restored = JsonSerializer.Deserialize<Player>(JsonSerializer.Serialize(player))!;
        Assert.Equal(latest, restored.LastLevelUpAt);
        Assert.Equal(88, restored.GetCurrentLevel());
    }

    [Fact]
    public async Task WikiRetriesFailedDataRequestsAndSearchesCompletedIndex()
    {
        var gemRequests = 0;
        using var client = new HttpClient(new StubHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("GemInfo.json", StringComparison.Ordinal))
            {
                return ++gemRequests == 1
                    ? new(HttpStatusCode.ServiceUnavailable)
                    : new(HttpStatusCode.OK) { Content = new StringContent("[{\"name\":\"Fireball\"}]") };
            }

            return new(HttpStatusCode.OK) { Content = new StringContent("[{\"name\":\"Iron Ring\"}]") };
        }));
        var service = new GithubService(client);

        Assert.Empty(service.Search("fire"));
        await Assert.ThrowsAsync<HttpRequestException>(() => service.LoadSearchIndexAsync(TestContext.Current.CancellationToken));
        await service.LoadSearchIndexAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, gemRequests);
        Assert.Equal("Fireball", Assert.Single(service.Search("FIRE")).Name);
        Assert.Equal("Iron Ring", Assert.Single(service.Search("ring")).Name);
    }

    [Fact]
    public async Task Poe2DivineRateUsesPublishedSnapshotAndRetriesFailedRequests()
    {
        var requests = 0;
        using var client = new HttpClient(new StubHandler(request =>
        {
            Assert.Equal("https://raw.githubusercontent.com/C1rdec/Poe-Lurker/poe2-economy-data/poe2-divine-rates.json", request.RequestUri!.AbsoluteUri);
            return ++requests == 1
                ? new(HttpStatusCode.ServiceUnavailable)
                : new(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                        {"league":"Conquerors of Wraeclast","currencyTypeName":"Divine Orb","chaosEquivalent":24.32,
                         "receiveSparkLine":{"totalChange":14.92,"data":[null,3.48,14.92]}}
                        """),
                };
        }));
        var service = new GithubService(client);
        var token = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<HttpRequestException>(() => service.GetPoe2DivineCurrencyLineAsync(token));
        var quote = await service.GetPoe2DivineCurrencyLineAsync(token);
        Assert.Equal("Divine Orb", quote.CurrencyTypeName);
        Assert.Equal(24.32, quote.ChaosEquivalent);
        Assert.Equal(14.92f, quote.BuyLine.TotalChange);
        Assert.Equal(new float?[] { null, 3.48f, 14.92f }, quote.BuyLine.Data);
        Assert.Same(quote, await service.GetPoe2DivineCurrencyLineAsync(token));
        Assert.Equal(2, requests);
    }

    [Fact]
    public async Task Poe2DivineRateHandlesUnavailableQuote()
    {
        using var client = new HttpClient(new StubHandler(_ => new(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"currencyTypeName":"Divine Orb","chaosEquivalent":null,"receiveSparkLine":null}"""),
        }));
        var service = new GithubService(client);
        Assert.Null(await service.GetPoe2DivineCurrencyLineAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Poe2FactionWarCountsCastleOwnersFromPublishedSnapshot()
    {
        using var client = new HttpClient(new StubHandler(request =>
        {
            Assert.Equal("https://raw.githubusercontent.com/C1rdec/Poe-Lurker/poe2-faction-war-data/poe2-faction-war.json", request.RequestUri!.AbsoluteUri);
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    {"data":[{"index":0,"faction":"Ezomyte"},{"index":1,"faction":"Maraketh"},
                             {"index":2,"faction":"Maraketh"},{"index":3,"faction":"Karui"}],
                     "meta":{"last_update":"2026-12-23T05:56:15Z"}}
                    """),
            };
        }));
        var service = new GithubService(client);
        Assert.Equal(new FactionWarStandings(1, 2, 1)
        {
            UpdatedAt = new DateTimeOffset(2026, 12, 23, 5, 56, 15, TimeSpan.Zero),
        }, await service.GetPoe2FactionWarStandingsAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true, false, "2026-12-26T19:00:00Z", true)]
    [InlineData(false, true, "2026-12-26T19:00:00Z", false)]
    [InlineData(false, false, "2026-12-26T19:00:00Z", false)]
    [InlineData(true, false, "invalid", false)]
    public async Task Poe2FactionWarReadsWeaponCastleAndCountsDownOnlyDuringPreparation(
        bool preparing, bool prepared, string readyAt, bool showCountdown)
    {
        var json = $$"""
            {"data":[{"index":95,"block_x":-9,"block_y":3,"adjacent_castle_indices":[96],"faction":"Karui","account":"Becoul#8922",
                      "captured":"2026-12-25T22:34:56Z",
                      "flags":{"WeaponPreparing":{{preparing.ToString().ToLowerInvariant()}},"WeaponPrepared":{{prepared.ToString().ToLowerInvariant()}}},
                      "weapon_ready_at":"{{readyAt}}"},
                     {"index":96,"block_x":-8,"block_y":5,"faction":"Maraketh","account":null,
                      "flags":{"Destroyed":true,"HasWeapon":true} }]}
            """;
        using var client = new HttpClient(new StubHandler(_ => new(HttpStatusCode.OK) { Content = new StringContent(json) }));

        var standings = await new GithubService(client).GetPoe2FactionWarStandingsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new FactionWarStandings(0, 0, 1)
        {
            WeaponCastleFaction = preparing || prepared ? "Karui" : null,
            WeaponCastleAccount = preparing || prepared ? "Becoul#8922" : null,
            WeaponReadyAt = showCountdown ? new DateTimeOffset(2026, 12, 26, 19, 0, 0, TimeSpan.Zero) : null,
            Castles = standings.Castles,
        }, standings);
        Assert.Collection(standings.Castles, castle =>
        {
            Assert.Equal((95, -9, 3, preparing || prepared), (castle.Index, castle.X, castle.Y, castle.HasWeapon));
            Assert.False(castle.IsDestroyed);
            Assert.Equal(new DateTimeOffset(2026, 12, 25, 22, 34, 56, TimeSpan.Zero), castle.CapturedAt);
            Assert.Equal([96], castle.AdjacentCastleIndices);
        }, castle =>
        {
            Assert.Equal((96, -8, 5, false), (castle.Index, castle.X, castle.Y, castle.HasWeapon));
            Assert.True(castle.IsDestroyed);
            Assert.Null(castle.CapturedAt);
            Assert.Empty(castle.AdjacentCastleIndices);
        });
    }

    [Theory]
    [InlineData("{\"data\":[]}")]
    [InlineData("{\"data\":[{\"index\":0}]}")]
    public async Task Poe2FactionWarIgnoresUnavailableSnapshots(string json)
    {
        using var client = new HttpClient(new StubHandler(_ => new(HttpStatusCode.OK) { Content = new StringContent(json) }));
        Assert.Null(await new GithubService(client).GetPoe2FactionWarStandingsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Poe2FactionWarKeepsTheObservedLoserForTheSameCapture()
    {
        var observedAt = new DateTimeOffset(2026, 12, 26, 15, 0, 0, TimeSpan.Zero);
        var earlier = new FactionWarCastle(11, 1, 2, "Karui", "Previous#1234", [], false)
        {
            CapturedAt = observedAt.AddHours(-1),
        };
        var previous = new FactionWarStandings(0, 0, 1) { UpdatedAt = observedAt, Castles = [earlier] };
        var winner = earlier with { Faction = "Ezomyte", Account = "Winner#5678", CapturedAt = observedAt.AddMinutes(2) };
        var snapshot = new FactionWarStandings(1, 0, 0) { UpdatedAt = observedAt.AddMinutes(5), Castles = [winner] };

        var updated = snapshot.WithPreviousHolders(previous);
        Assert.Equal(earlier.Faction, updated.Castles[0].PreviousFaction);
        Assert.Equal(updated.Castles[0], snapshot.WithPreviousHolders(updated).Castles[0]);
        Assert.Same(updated, previous.WithPreviousHolders(updated));
        Assert.Null(snapshot.WithPreviousHolders(null).Castles[0].PreviousFaction);

        var olderCapture = snapshot with { Castles = [winner with { CapturedAt = observedAt.AddMinutes(-2) }] };
        Assert.Null(olderCapture.WithPreviousHolders(previous).Castles[0].PreviousFaction);
    }

    [Fact]
    public async Task FilterFileImportsRulesFromSubfolderAndPreservesDownloadedText()
    {
        var directory = Directory.CreateTempSubdirectory("PoeLurkerTests-");
        try
        {
            using var client = new HttpClient(new StubHandler(_ => new(HttpStatusCode.OK)
            {
                Content = new StringContent("# VERSION: v1\r\nHide\r\n"),
            }));
            var filterDirectory = Path.Combine(directory.FullName, "Path of Exile 2");
            var files = new ItemFilterFiles(client, TimeProvider.System, filterDirectory);
            files.EnsureFilterFileExists();
            var placeholder = Assert.Single(Directory.GetFiles(filterDirectory));
            Assert.Equal("Poe-Lurker.filter", Path.GetFileName(placeholder));
            Assert.Equal(0L, new FileInfo(placeholder).Length);
            Assert.False(files.HasFilterFiles);
            var token = TestContext.Current.CancellationToken;
            var original = await files.GetBaseAsync("https://example.test/base.filter", token);
            const string rules = "Show\n    Rarity Rare";
            var rulesDirectory = Path.Combine(filterDirectory, "PoeLurker");
            var rulesPath = Path.Combine(rulesDirectory, "Poe-Lurker-Rules.filter");
            var expectedMain = "Import \"PoeLurker/Poe-Lurker-Rules.filter\" Optional\n\n" + original;
            await File.WriteAllTextAsync(placeholder, rules + "\n\n" + original, token);
            Assert.False(await files.MatchesContentAsync(rules, original, token));

            await files.WriteAsync(rules, original, token);
            Assert.Equal(expectedMain, await File.ReadAllTextAsync(placeholder, token));
            Assert.Equal("# Generated by Poe Lurker\n\n" + rules, await File.ReadAllTextAsync(rulesPath, token));
            Assert.True(await files.MatchesContentAsync(rules, original, token));

            await Assert.ThrowsAsync<OperationCanceledException>(() => files.WriteAsync("Hide", "Show", token, canCommit: () => false));
            Assert.True(await files.MatchesContentAsync(rules, original, token));

            using (File.Open(placeholder, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var error = await Record.ExceptionAsync(() => files.WriteAsync("Hide", "Show", token));
                Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString());
            }

            Assert.True(await files.MatchesContentAsync(rules, original, token));
            File.Delete(rulesPath);
            Assert.False(files.HasFilterFiles);
            Assert.False(await files.MatchesContentAsync(rules, original, token));
            Directory.Delete(rulesDirectory);
            Assert.False(files.HasFilterFiles);
            Assert.False(await files.MatchesContentAsync(rules, original, token));
            Assert.Equal(expectedMain, await File.ReadAllTextAsync(placeholder, token));
            await files.WriteAsync(rules, original, token);
            await files.WriteAsync(null, original, token);
            files.EnsureFilterFileExists();
            var path = Assert.Single(new DirectoryInfo(filterDirectory).GetFiles());
            Assert.Equal("Poe-Lurker.filter", path.Name);
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(rulesPath)!));
            Assert.Equal(expectedMain, await File.ReadAllTextAsync(path.FullName, token));
            Assert.Equal("# Generated by Poe Lurker\n\n", await File.ReadAllTextAsync(rulesPath, token));
            Assert.True(files.HasFilterFiles);
            Assert.True(await files.MatchesContentAsync(null, original, token));
            File.Delete(path.FullName);
            Assert.False(files.HasFilterFiles);
            Assert.False(await files.MatchesContentAsync(null, original, token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void LegacySettingsKeepDefaultsAndNotifyAfterPersistence()
    {
        var settings = JsonSerializer.Deserialize<Settings>("""{"UserId":"saved-id","AlertVolume":0.25}""")!;
        var calls = new List<string>();
        var service = new SettingsService(settings, () => calls.Add("persist"));
        service.OnSave += (_, _) => calls.Add("notify");

        Assert.Equal("saved-id", service.UserId);
        Assert.Equal(0.25, service.AlertVolume);
        Assert.False(service.IncomingTradeEnabled);
        Assert.False(service.OutgoingTradeEnabled);
        Assert.False(service.AutoWhisperEnabled);
        Assert.False(service.AffixLensEnabled);
        Assert.True(service.DivineRatioEnabled);
        Assert.False(service.FactionWarEnabled);
        Assert.True(service.BuildViewEnabled);
        service.Save();
        service.Save(raiseEvent: false);
        Assert.Equal(new[] { "persist", "notify", "persist" }, calls);
    }

    [Fact]
    public void BuildViewCanBeDisabledInSavedSettings()
    {
        var settings = new Settings { UserId = "saved-id" };
        string savedSettings = null;
        var service = new SettingsService(settings, () => savedSettings = JsonSerializer.Serialize(settings));

        service.BuildViewEnabled = false;
        service.Save();

        Assert.False(JsonSerializer.Deserialize<Settings>(savedSettings)!.BuildViewEnabled);
    }

    [Fact]
    public void AffixLensIsOptInAndPersistsToggleChanges()
    {
        var settings = new Settings { UserId = "saved-id" };
        var saves = new List<string>();
        var service = new SettingsService(settings, () => saves.Add(JsonSerializer.Serialize(settings)));
        var notifications = new List<bool>();
        service.AffixLensEnabledChanged += (_, _) => notifications.Add(service.AffixLensEnabled);

        Assert.False(service.AffixLensEnabled);
        service.AffixLensEnabled = true;
        service.AffixLensEnabled = true;
        service.Save();
        service.AffixLensEnabled = false;
        service.Save();

        Assert.Equal([true, false], notifications);
        Assert.True(JsonSerializer.Deserialize<Settings>(saves[0])!.AffixLensEnabled);
        Assert.False(JsonSerializer.Deserialize<Settings>(saves[1])!.AffixLensEnabled);
    }

    [Theory]
    [InlineData("""{"UserId":"saved-id","IncomingTradeEnabled":true}""", true, false)]
    [InlineData("""{"UserId":"saved-id","OutgoingTradeEnabled":true}""", false, true)]
    public void TradeBarsHonorIndependentSavedOptIns(string json, bool incoming, bool outgoing)
    {
        var settings = JsonSerializer.Deserialize<Settings>(json)!;
        var service = new SettingsService(settings, () => { });

        Assert.Equal(incoming, service.IncomingTradeEnabled);
        Assert.Equal(outgoing, service.OutgoingTradeEnabled);
    }

    [Fact]
    public void LegacySettingsUseDefaultItemAlertThresholds()
    {
        var settings = JsonSerializer.Deserialize<Settings>("""{"UserId":"saved-id"}""")!;
        var service = new SettingsService(settings, () => { });

        Assert.Equal(0.60, service.ItemAlertResistanceThreshold);
        Assert.Equal(0.60, service.ItemAlertLifeThreshold);
    }

    [Theory]
    [InlineData("""{"UserId":"saved-id"}""", 1.2, 1.0)]
    [InlineData("""{"UserId":"saved-id","TradebarScaling":1}""", 1.2, 1.0)]
    [InlineData("""{"UserId":"saved-id","TradebarScaling":1.2}""", 1.2, 1.0)]
    [InlineData("""{"UserId":"saved-id","TradebarScaling":1.5}""", 1.5, 1.25)]
    public void UiScalingUsesNewBaselineAndPreservesLargerSavedSizes(string json, double effectiveScale, double uiScale)
    {
        var settings = JsonSerializer.Deserialize<Settings>(json)!;
        var service = new SettingsService(settings, () => { });

        Assert.Equal(effectiveScale, service.TradebarScaling);
        Assert.Equal(uiScale, service.UiScaling);

        service.UiScaling = 1.5;

        Assert.Equal(1.8, settings.TradebarScaling, 10);
        Assert.Equal(1.5, service.UiScaling, 10);
    }

    [Theory]
    [InlineData("""{"UserId":"saved-id"}""", false)]
    [InlineData("""{"UserId":"saved-id","MapEnabled":true}""", true)]
    public void MapLurkerDefaultsToOffAndHonorsSavedOptIn(string json, bool expected)
    {
        var settings = JsonSerializer.Deserialize<Settings>(json)!;
        var service = new SettingsService(settings, () => { });

        Assert.Equal(expected, service.MapEnabled);
    }

    [Fact]
    public void MapLurkerToggleSavesToMainSettingsAndKeepsCharacterAffixes()
    {
        var settings = new Settings { UserId = "saved-id" };
        var saves = new List<string>();
        var service = new SettingsService(settings, () => saves.Add(JsonSerializer.Serialize(settings)));
        var player = JsonSerializer.Deserialize<Player>(
            """{"Name":"Existing","MapLurkerEnabled":false,"WaystoneIcons":{"ailment-stun-threshold":"shield"}}""")!;

        service.UpdateMapEnabled(true);
        service.UpdateMapEnabled(true);
        Assert.True(JsonSerializer.Deserialize<Settings>(Assert.Single(saves))!.MapEnabled);

        service.UpdateMapEnabled(false);
        Assert.False(JsonSerializer.Deserialize<Settings>(saves[1])!.MapEnabled);
        Assert.Equal("shield", player.WaystoneIcons["ailment-stun-threshold"]);
        Assert.DoesNotContain("MapLurkerEnabled", JsonSerializer.Serialize(player));
    }

    [Theory]
    [InlineData(1.5, 1.0)]
    [InlineData(-0.2, 0.0)]
    [InlineData(double.NaN, 0.60)]
    [InlineData(0.62, 0.62)]
    public void ItemAlertThresholdsAreClampedWhenRead(double stored, double expected)
    {
        var settings = new Settings
        {
            UserId = "id",
            ItemAlertResistanceThreshold = stored,
            ItemAlertLifeThreshold = stored,
        };
        var service = new SettingsService(settings, () => { });

        Assert.Equal(expected, service.ItemAlertResistanceThreshold);
        Assert.Equal(expected, service.ItemAlertLifeThreshold);
        Assert.Equal(expected, service.ItemScoreOptions.ResistanceThreshold);
        Assert.Equal(expected, service.ItemScoreOptions.LifeThreshold);
    }

    [Fact]
    public void ItemAlertThresholdsAreClampedWhenWritten()
    {
        var settings = new Settings { UserId = "id" };
        var service = new SettingsService(settings, () => { });

        service.ItemAlertResistanceThreshold = 1.5;
        service.ItemAlertLifeThreshold = double.NaN;

        Assert.Equal(1.0, settings.ItemAlertResistanceThreshold);
        Assert.Equal(0.60, settings.ItemAlertLifeThreshold);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
