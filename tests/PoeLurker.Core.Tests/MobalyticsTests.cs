using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using Xunit;

namespace PoeLurker.Core.Tests;

public class MobalyticsTests
{
    private const string GuideId = "5e34fffe-0160-4b2d-bd17-dce56cacc467";
    private const string Url = "https://mobalytics.gg/poe-2/builds/cyclone";

    [Fact]
    public async Task GuideWithoutPobCodeImportsVariantsAndPersistsOriginalUrl()
    {
        var root = Directory.CreateTempSubdirectory("LurkerMobalytics-");
        try
        {
            using var handler = new GuideHandler();
            using var client = new HttpClient(handler);
            var pathOfBuilding = new PathOfBuildingService();
            var mobalytics = new MobalyticsService(client, pathOfBuilding);
            var builds = new BuildService(pathOfBuilding, mobalytics, root.FullName, Path.Combine(root.FullName, "missing-pob"));
            var token = TestContext.Current.CancellationToken;

            var imported = await builds.ImportGuideAsync(Url + "?source=guide#equipment", token);
            Assert.True(imported.IsImportedGuide);
            Assert.Equal("Cyclone Build", imported.Name);
            Assert.Equal("Cyclone [1.0] Build", imported.ImportedGuide.Name);
            Assert.Equal("1.0", imported.ImportedGuide.GameVersion);
            Assert.Equal("Guide Author", imported.ImportedGuide.Author);
            Assert.Equal(Url + "?source=guide#equipment", imported.SourceUrl);
            Assert.Equal(Url, imported.ImportedGuide.CanonicalUrl);
            Assert.Equal(["late", "early", "missing"], imported.SkillTrees.Select(tree => tree.VariantId));
            Assert.Equal("late", imported.SelectedVariant.Id);
            Assert.False(imported.SkillTrees[2].IsAvailable);

            pathOfBuilding.SelectGuideVariant(imported, "early");
            Assert.Equal("early", imported.SelectedVariant.Id);
            using var planner = JsonDocument.Parse(PathOfBuildingService.ConvertNativeBuild(imported.SelectedVariant.NativeBuild, "Poe Lurker", false, true, false));
            Assert.Equal("Poe Lurker", planner.RootElement.GetProperty("name").GetString());
            Assert.Equal("early", planner.RootElement.GetProperty("futureField").GetString());
            Assert.False(planner.RootElement.TryGetProperty("skills", out _));
            Assert.False(planner.RootElement.TryGetProperty("inventory_slots", out _));
            Assert.True(imported.SelectedVariant.NativeBuild.ContainsKey("skills"));

            var duplicate = await builds.ImportGuideAsync(Url + "?source=duplicate", token);
            Assert.Equal(imported.FilePath, duplicate.FilePath);
            Assert.Equal(imported.SourceUrl, duplicate.SourceUrl);
            Assert.Equal("Cyclone Build", Assert.Single(builds.Get(searchText: "Cyclone Build")).Name);
            Assert.Single(builds.Get(searchText: "Cyclone [1.0]"));
            Assert.Single(builds.Get(searchText: "Guide Author"));
            Assert.Empty(builds.Get(skip: 1, count: 1));

            Assert.Null(await builds.RefreshGuideAsync(duplicate, token));
            Assert.Equal(duplicate.ImportedGuide.ImportedAt, builds.Get(duplicate.FilePath).ImportedGuide.ImportedAt);

            handler.PassiveId = "updated-passive";
            handler.PatchTag = "1.1.0b New League";
            var updated = await builds.RefreshGuideAsync(duplicate, token);
            Assert.NotNull(updated);
            Assert.Equal(duplicate.FilePath, updated.FilePath);
            Assert.Equal(duplicate.SourceUrl, updated.SourceUrl);
            Assert.Equal("1.1.0b", updated.GameVersion);
            Assert.Equal("updated-passive", updated.SelectedVariant.NativeBuild["passives"][0]["id"].GetValue<string>());
            Assert.Null(await builds.RefreshGuideAsync(updated, token));

            handler.FailExport = true;
            await Assert.ThrowsAsync<HttpRequestException>(() => builds.RefreshGuideAsync(updated, token));
            var restored = builds.Get(imported.FilePath);
            Assert.Equal(imported.SourceUrl, restored.SourceUrl);
            Assert.Equal("Cyclone Build", restored.Name);
            Assert.Equal("Guide Author", restored.ImportedGuide.Author);
            Assert.Equal(3, restored.SkillTrees.Count);
            Assert.Equal("1.1.0b", restored.ImportedGuide.GameVersion);
            Assert.Equal("updated-passive", restored.SelectedVariant.NativeBuild["passives"][0]["id"].GetValue<string>());
            Assert.Single(root.GetFiles());

            await builds.DeleteAsync(restored);
            Assert.False(File.Exists(restored.FilePath));
            Assert.Null(builds.Get(restored.FilePath));
            Assert.Empty(builds.Get());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("[1.0] Radiant Grief Ritualist - Leveling & End Game", "Radiant Grief Ritualist - Leveling & End Game", null)]
    [InlineData("Raxx's 1.0 Plant Oracle Druid", "Plant Oracle Druid", "Raxx")]
    [InlineData("Cyclone (v0.3.1b)", "Cyclone", null)]
    [InlineData("Cyclone - Patch 0.4 - Endgame", "Cyclone - Endgame", null)]
    [InlineData("Ky's Poison Blade Vortex Pathfinder Level 1 to Endgame", "Poison Blade Vortex Pathfinder Level 1 to Endgame", "Ky")]
    [InlineData("[1.0]", "[1.0]", null)]
    public void GuideDisplayTitleRemovesVersionAndAuthor(string original, string expected, string author)
    {
        var guide = new ImportedGuide { Name = original };
        var build = new PathOfBuildingService().CreateImportedBuild(guide, "guide.json");
        Assert.Equal(expected, build.Name);
        Assert.Equal(author, guide.Author);
        Assert.Equal(original, guide.Name);
    }

    [Theory]
    [InlineData("[1.0] Chayula Chaos Dagger Master of Shades", "Chayula Chaos Dagger Master of Shades")]
    [InlineData("CaptainLance9's Chayula Chaos Dagger", "Chayula Chaos Dagger")]
    [InlineData("CAPTAINLANCE9: Chayula Chaos Dagger", "Chayula Chaos Dagger")]
    [InlineData("Chayula Chaos Dagger by CaptainLance9", "Chayula Chaos Dagger")]
    [InlineData("Chayula Chaos Dagger - CaptainLance9", "Chayula Chaos Dagger")]
    [InlineData("Chayula Chaos Dagger (by CaptainLance9)", "Chayula Chaos Dagger")]
    [InlineData("[CaptainLance9] Chayula Chaos Dagger", "Chayula Chaos Dagger")]
    [InlineData("Chayula Chaos Dagger | CaptainLance9 | Endgame", "Chayula Chaos Dagger | Endgame")]
    [InlineData("CaptainLance90 Chayula Chaos Dagger", "CaptainLance90 Chayula Chaos Dagger")]
    [InlineData("Shade's Chaos Dagger", "Shade's Chaos Dagger")]
    public void GuideUsesAuthorFromSite(string original, string expectedTitle)
    {
        var guide = new ImportedGuide { Name = original, SourceAuthor = "CaptainLance9" };
        Assert.Equal("CaptainLance9", guide.Author);
        Assert.Equal(expectedTitle, guide.DisplayName);
    }

    [Theory]
    [InlineData("Guide Author", "Guide Author")]
    [InlineData(null, "author")]
    public async Task ProfileGuideUsesProfileQueryAndRejectsUnrelatedHosts(string sourceAuthor, string expectedAuthor)
    {
        using var handler = new GuideHandler { AuthorName = sourceAuthor };
        using var client = new HttpClient(handler);
        var service = new MobalyticsService(client, new PathOfBuildingService());
        var token = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<ArgumentException>(() => service.GetGuideAsync("https://mobalytics.gg.example.com/poe-2/builds/guide", token));
        Assert.Empty(handler.Operations);
        var guide = await service.GetGuideAsync("https://mobalytics.gg/poe-2/profile/author/builds/cyclone", token);
        Assert.Equal(GuideId, guide.DocumentId);
        Assert.Equal(expectedAuthor, guide.Author);
        Assert.Contains("userGeneratedDocumentBySlugifiedName", handler.Operations);
    }

    [Fact]
    public async Task GuideDropsUnallocatedAttributeMetadataFromPlannerPassives()
    {
        using var handler = new GuideHandler { IncludeAttributeMetadata = true };
        using var client = new HttpClient(handler);
        var pathOfBuilding = new PathOfBuildingService(client);
        var service = new MobalyticsService(client, pathOfBuilding);

        var guide = await service.GetGuideAsync(Url, TestContext.Current.CancellationToken);
        var variant = Assert.Single(guide.Variants, variant => variant.Id == "early");
        var build = PathOfBuildingService.ConvertNativeBuild(variant.NativeBuild, "Poe Lurker", false, true, false);
        var passives = JsonNode.Parse(build)!["passives"]!.AsArray();

        Assert.Equal(["spells18", "intelligence15", "attributes57", "export-only"], passives.Select(node => node!["id"]!.GetValue<string>()));
        Assert.Equal(2, passives[2]!["weapon_set"]!.GetValue<int>());
        Assert.Equal("Int", passives[2]!["additional_text"]!.GetValue<string>());
    }

    [Fact]
    public void AttributeInferencePrioritizesArmourAndFallsBackToNodesOrGemRequirements()
    {
        var variant = new ImportedGuideVariant
        {
            AttributeNodes = [.. Enumerable.Repeat("str", 26), .. Enumerable.Repeat("dex", 7)],
            GemRequirements = new(80, 30, 10),
        };
        Assert.Equal(["Dex", "Str"], variant.InferAttributes(new Dictionary<string, decimal> { ["Dex"] = 2, ["Str"] = 1 }));
        Assert.Equal(["Str"], variant.InferAttributes(new Dictionary<string, decimal>()));
        variant.AttributeNodes = ["any", "any", "int"];
        variant.GemRequirements = new(60, 50, 10);
        Assert.Equal(["Str", "Dex"], variant.InferAttributes(new Dictionary<string, decimal> { ["Str"] = 2, ["Dex"] = 1 }));
        Assert.Equal(["Int"], variant.InferAttributes(new Dictionary<string, decimal> { ["Int"] = 2 }));
        Assert.Equal(["Str", "Dex"], variant.InferAttributes(new Dictionary<string, decimal>()));
        variant.GemRequirements = null;
        Assert.Equal(["Str", "Dex"], variant.InferAttributes(new Dictionary<string, decimal> { ["Str"] = 1, ["Dex"] = 1 }));
        Assert.Empty(variant.InferAttributes(new Dictionary<string, decimal> { ["Str"] = 1, ["Dex"] = 1, ["Int"] = 1 }));
    }

    [Fact]
    public void ShadowArmourCombinationTakesPriorityOverUnrelatedStrengthAllocations()
    {
        var variant = new ImportedGuideVariant
        {
            AttributeNodes = [.. Enumerable.Repeat("str", 17), .. Enumerable.Repeat("dex", 8), .. Enumerable.Repeat("int", 2)],
            GemRequirements = new(30, 100, 35),
        };

        Assert.Equal(["Int", "Dex"], variant.InferAttributes(new Dictionary<string, decimal> { ["Str"] = 0, ["Dex"] = 1.5m, ["Int"] = 2.5m }));
    }

    [Fact]
    public void EviscerateHybridArmourKeepsDexterityDespiteLowerGemRequirements()
    {
        var variant = new ImportedGuideVariant
        {
            AttributeNodes = [.. Enumerable.Repeat("any", 15), "dex"],
            GemRequirements = new(85, 45, 20),
        };

        // Gladiatorial Helm and Blacksteel Sabatons are STR/DEX. Massive Mitts are STR.
        Assert.Equal(["Str", "Dex"], variant.InferAttributes(new Dictionary<string, decimal> { ["Str"] = 2, ["Dex"] = 1 }));
    }

    [Fact]
    public void GuideFilterPreferencesUseMostAllocatedExportableVariantAndPublishedOrderForTies()
    {
        var guide = new ImportedGuide
        {
            Variants =
            [
                new() { Id = "leveling", NativeBuild = JsonNode.Parse("""{"passives":[{}]}""")!.AsObject(), AttributeNodes = ["str"], Weapons = [new("Sword", "sword", false)] },
                new() { Id = "maps", NativeBuild = JsonNode.Parse("""{"passives":[{}]}""")!.AsObject(), AttributeNodes = ["str"], Weapons = [new("Sword", "sword", false)] },
                new() { Id = "endgame", NativeBuild = JsonNode.Parse("""{"passives":[{},{},{}]}""")!.AsObject(), AttributeNodes = ["int"], Weapons = [new("Wand", "wand", false)] },
                new() { Id = "unavailable", AttributeNodes = ["dex"], Weapons = [new("Bow", "bow", false)] },
                new() { Id = "unknown", NativeBuild = new JsonObject() },
            ],
        };
        var service = new PathOfBuildingService();
        var build = service.CreateImportedBuild(guide, "guide.json");
        foreach (var id in new[] { "leveling", "maps", "endgame" })
        {
            service.SelectGuideVariant(build, id);
            Assert.Equal("wand", guide.InferWeaponClass(variant => variant.Weapons.FirstOrDefault()?.ItemClassSlug));
            Assert.Equal(["Int"], guide.InferAttributes(_ => new Dictionary<string, decimal>()));
        }

        guide.Variants.RemoveAt(2);
        Assert.Equal("sword", guide.InferWeaponClass(variant => variant.Weapons.FirstOrDefault()?.ItemClassSlug));
        Assert.Equal(["Str"], guide.InferAttributes(_ => new Dictionary<string, decimal>()));
    }

    [Fact]
    public void CharacterPersistencePreservesStableVariantAndLegacyWeaponSelection()
    {
        var legacy = JsonSerializer.Deserialize<Player>("""{"Name":"Legacy","BuildPath":"build.xml","SkillTreeIndex":3}""")!;
        Assert.Null(legacy.MobalyticsVariantId);
        Assert.Null(legacy.BuildAttributeSelection);
        Assert.Equal(3, legacy.SkillTreeIndex);

        var character = new Player
        {
            Name = "Duelist", BuildPath = "guide.json", MobalyticsVariantId = "stable-variant",
            BuildWeaponClass = null,
            BuildAttributeSelection = ["Int", "Dex"],
            StandaloneAttributes = ["Str"],
        };
        var restored = JsonSerializer.Deserialize<Player>(JsonSerializer.Serialize(character))!;
        Assert.Equal("stable-variant", restored.MobalyticsVariantId);
        Assert.Null(restored.BuildWeaponClass);
        Assert.Equal(["Int", "Dex"], restored.BuildAttributeSelection);
        Assert.Equal(["Str"], restored.StandaloneAttributes);
        var obsolete = JsonSerializer.Deserialize<Player>("""{"Name":"Old","BuildPath":"guide.json","BuildAttributeOverride":["Int"],"MobalyticsVariantId":"stable-variant"}""")!;
        Assert.Equal("stable-variant", obsolete.MobalyticsVariantId);
        Assert.DoesNotContain("BuildAttributeOverride", JsonSerializer.Serialize(obsolete));
    }

    private sealed class GuideHandler : HttpMessageHandler
    {
        public bool FailExport { get; set; }
        public string PassiveId { get; set; } = "passive";
        public string PatchTag { get; set; }
        public bool IncludeAttributeMetadata { get; set; }
        public string AuthorName { get; set; } = "Guide Author";
        public List<string> Operations { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                Assert.True(IncludeAttributeMetadata);
                Assert.Equal("https://raw.githubusercontent.com/grindinggear/poe2-skilltree-export/main/data.json", request.RequestUri!.AbsoluteUri);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                        {"nodes":{
                            "4739":{"id":"spells18"},
                            "56935":{"id":"intelligence15"},
                            "14543":{"id":"attributes57"},
                            "34058":{"id":"intelligence35_"},
                            "61042":{"id":"attributes62"}
                        }}
                        """),
                };
            }

            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://mobalytics.gg/api/poe-2/v1/graphql/query", request.RequestUri!.AbsoluteUri);
            var input = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
            if (input["operationName"]!.GetValue<string>() == "ExportBuild")
            {
                if (FailExport) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                var id = input["variables"]!["variantId"]!.GetValue<string>();
                var native = id == "missing" ? """{"name":"Unavailable","ascendancy":"Duelist1"}""" : JsonSerializer.Serialize(new
                {
                    name = id,
                    passives = new[] { new { id = PassiveId } },
                    skills = new[] { new { id = "skill" } },
                    inventory_slots = Array.Empty<object>(),
                    futureField = id,
                });
                if (IncludeAttributeMetadata && id == "early")
                {
                    native = """
                        {"name":"early","passives":[
                            {"id":"spells18"},{"id":"intelligence15"},
                            {"id":"attributes57","weapon_set":2,"additional_text":"Int"},
                            {"id":"export-only"},
                            {"id":"intelligence15"},{"id":"intelligence35_"},{"id":"attributes62"}
                        ]}
                        """;
                }

                return Ok("userGeneratedDocumentById", new { exportToGame = native });
            }

            var query = input["query"]!.GetValue<string>();
            Assert.Contains("author { name }", query);
            var profile = query.Contains("userGeneratedDocumentBySlugifiedName");
            var field = profile ? "userGeneratedDocumentBySlugifiedName" : "userGeneratedDocumentBySlug";
            Operations.Add(field);
            var document = JsonNode.Parse("""
                {
                  "id": "5e34fffe-0160-4b2d-bd17-dce56cacc467", "status": "PUBLISHED",
                  "data": { "name": "Cyclone [1.0] Build", "pobCode": null, "buildVariants": { "values": [
                    { "id": "early" }, { "id": "late" }, { "id": "missing" }
                  ] }},
                  "content": [{ "data": { "childrenVariants": [
                    { "id": "late", "title": "Late Endgame" }, { "id": "early", "title": "Leveling" }, { "id": "missing", "title": "Unavailable" }
                  ] }}]
                }
                """);
            document!["author"] = AuthorName == null ? null : new JsonObject { ["name"] = AuthorName };
            if (PatchTag != null)
            {
                document["tags"] = new JsonObject
                {
                    ["data"] = new JsonArray(new JsonObject { ["groupSlug"] = "patch", ["name"] = PatchTag }),
                };
            }
            if (IncludeAttributeMetadata)
            {
                Assert.Contains("mainTree { selectedSlugs }", query);
                Assert.Contains("set2Tree { selectedSlugs }", query);
                document["data"]!["buildVariants"]!["values"]![0]!["passiveTree"] = JsonNode.Parse("""
                    {
                        "mainTree":{"selectedSlugs":["node-4739","node-56935"]},
                        "set2Tree":{"selectedSlugs":["node-14543"]},
                        "attributeNodes":[
                            {"nodeSlug":"node-56935","attribute":"any"},
                            {"nodeSlug":"node-14543","attribute":"int"},
                            {"nodeSlug":"node-34058","attribute":"any"},
                            {"nodeSlug":"node-61042","attribute":"any"}
                        ]
                    }
                    """);
            }

            return Ok(field, document);
        }

        private static HttpResponseMessage Ok(string field, object data) => new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { data = new { poe2 = new { documents = new Dictionary<string, object> { [field] = new { error = (string)null, data } } } } }),
        };
    }
}
