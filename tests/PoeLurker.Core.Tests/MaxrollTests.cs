using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using Xunit;

namespace PoeLurker.Core.Tests;

public class MaxrollTests
{
    private const string GuideUrl = "https://maxroll.gg/poe2/build-guides/test-build";
    private const string PlannerUrl = "https://maxroll.gg/poe2/planner/abc12345";

    [Fact]
    public async Task ImportsMaxrollGuideAndRestoresItsConfigurationsFromCache()
    {
        var root = Directory.CreateTempSubdirectory("LurkerMaxroll-");
        try
        {
            using var handler = new PlannerHandler();
            using var http = new HttpClient(handler);
            var pathOfBuilding = new PathOfBuildingService();
            var service = new BuildService(pathOfBuilding, new MobalyticsService(http, pathOfBuilding), root.FullName,
                Path.Combine(root.FullName, "pob"), new MaxrollService(http));
            var token = TestContext.Current.CancellationToken;

            var build = await service.ImportGuideAsync(GuideUrl + "#skills", token);
            Assert.Equal("Maxroll", build.ImportedGuide.Source);
            Assert.Equal("0.5.5", build.ImportedGuide.GameVersion);
            Assert.Equal("Plant Build", build.Name);
            Assert.Equal("GuideAuthor", build.ImportedGuide.Author);
            Assert.Equal(GuideUrl + "#skills", build.SourceUrl);
            Assert.Equal("Sorceress", build.Class);
            Assert.Equal("Disciple of Varashta", build.Ascendancy);
            Assert.Equal(["Campaign", "Maps", "Endgame"], build.SkillTrees.Select(configuration => configuration.Title));
            Assert.Equal("abc12345:campaign", build.SelectedVariant.Id);
            var native = build.SelectedVariant.NativeBuild;
            Assert.Equal("Sorceress3", native["ascendancy"].GetValue<string>());
            Assert.Equal(["attribute1", "spell_damage1"], native["passives"].AsArray().Select(node => node["id"].GetValue<string>()));
            AssertNoLevelIntervals(native);
            Assert.Equal(2, native["passives"][1]["weapon_set"].GetValue<int>());
            Assert.Equal(["Int"], build.SelectedVariant.AttributeNodes);
            Assert.Equal("Staves", build.SelectedVariant.Weapons.Single().ItemClassSlug);
            Assert.Equal("Bushwhack", build.Items.Single().Name);
            Assert.Equal("Entangle", build.SelectedVariant.Skills.Single().Name);
            Assert.Equal("Controlled Destruction", build.SelectedVariant.Skills.Single().Supports.Single().Name);
            Assert.Equal(5, build.SelectedVariant.GemRequirements.Int);

            pathOfBuilding.SelectGuideVariant(build, "abc12345:maps");
            Assert.Equal("Maps", build.SelectedVariant.Name);
            var mapping = build.SelectedVariant.NativeBuild;
            Assert.Equal(3, mapping["passives"].AsArray().Count);
            Assert.Equal(2, mapping["skills"].AsArray().Count);
            AssertNoLevelIntervals(mapping);
            pathOfBuilding.SelectGuideVariant(build, "abc12345:endgame");
            var endgame = build.SelectedVariant.NativeBuild;
            AssertNoLevelIntervals(endgame);
            var repeated = await service.ImportGuideAsync(PlannerUrl, token);
            Assert.Equal(build.FilePath, repeated.FilePath);
            Assert.Equal(build.SourceUrl, repeated.SourceUrl);

            // Simulate a cache written before Maxroll intervals were removed.
            var cachedEndgame = repeated.ImportedGuide.Variants.Single(variant => variant.Name == "Endgame").NativeBuild;
            cachedEndgame["passives"][0]["level_interval"] = new JsonArray(90, 100);
            cachedEndgame["skills"][0]["level_interval"] = new JsonArray(90, 100);
            cachedEndgame["skills"][0]["support_skills"][0]["level_interval"] = new JsonArray(90, 100);
            cachedEndgame["inventory_slots"][0]["level_interval"] = new JsonArray(0, 100);
            await File.WriteAllTextAsync(repeated.FilePath, JsonSerializer.Serialize(repeated.ImportedGuide), token);
            var restored = Assert.Single(service.Get());
            Assert.Equal("Maxroll", restored.ImportedGuide.Source);
            Assert.Equal("0.5.5", restored.GameVersion);
            Assert.Equal("GuideAuthor", restored.ImportedGuide.Author);
            Assert.Single(service.Get(searchText: "GuideAuthor"));
            Assert.Equal(3, restored.SkillTrees.Count);
            pathOfBuilding.SelectGuideVariant(restored, "abc12345:endgame");
            AssertNoLevelIntervals(restored.SelectedVariant.NativeBuild);
            using var export = JsonDocument.Parse(PathOfBuildingService.ConvertNativeBuild(restored.SelectedVariant.NativeBuild, "Poe Lurker", false, true, false));
            Assert.True(export.RootElement.TryGetProperty("passives", out _));
            Assert.False(export.RootElement.TryGetProperty("skills", out _));

            Assert.Null(await service.RefreshGuideAsync(restored, token));
            handler.EmbeddedPlannerId = "xyz98765";
            handler.PatchTag = "1.0 Conquerors of Wraeclast";
            var updated = await service.RefreshGuideAsync(restored, token);
            Assert.NotNull(updated);
            Assert.Equal(build.FilePath, updated.FilePath);
            Assert.Equal(build.SourceUrl, updated.SourceUrl);
            Assert.Equal("xyz98765:campaign", updated.SelectedVariant.Id);
            Assert.Equal("1.0", updated.GameVersion);
            Assert.Equal("xyz98765", Assert.Single(service.Get()).ImportedGuide.DocumentId);
            Assert.Null(await service.RefreshGuideAsync(updated, token));
            Assert.Equal(build.FilePath, (await service.ImportGuideAsync(GuideUrl, token)).FilePath);
            Assert.False(export.RootElement.TryGetProperty("inventory_slots", out _));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void AssertNoLevelIntervals(JsonObject build)
    {
        Assert.DoesNotContain("\"level_interval\"", build.ToJsonString());
    }

    [Theory]
    [InlineData(true, "Two Hand Swords")]
    [InlineData(false, null)]
    public void InfersWeaponClassForNewSwordBaseMissingFromMaxrollMetadata(bool hasKnownSword, string expectedClass)
    {
        const string missingSword = "Metadata/Items/Weapons/TwoHandWeapons/TwoHandSwords/FourTwoHandSword14Endgame";
        const string knownSword = "Metadata/Items/Weapons/TwoHandWeapons/TwoHandSwords/FourTwoHandSword5Endgame";
        const string talisman = "Metadata/Items/Weapons/TwoHandWeapons/Talismans/Talisman5Endgame";
        var metadata = new JsonObject
        {
            ["items"] = new JsonObject
            {
                [knownSword] = new JsonObject { ["name"] = "Crested Greatsword", ["item_class"] = "Two Hand Sword" },
                [talisman] = new JsonObject { ["name"] = "Fungal Talisman", ["item_class"] = "Talisman" },
            },
            ["item_classes"] = new JsonObject
            {
                ["Two Hand Sword"] = new JsonObject { ["name"] = "Two Hand Swords" },
                ["Talisman"] = new JsonObject { ["name"] = "Talismans" },
            },
        };
        if (!hasKnownSword)
        {
            metadata["items"].AsObject().Remove(knownSword);
        }
        var profile = new JsonObject
        {
            ["equipment"] = new JsonObject
            {
                ["variants"] = new JsonArray(new JsonObject
                {
                    ["items"] = new JsonObject
                    {
                        ["Weapon"] = new JsonObject { ["base"] = missingSword, ["name"] = "Honour Scratch" },
                        ["Weapon2"] = new JsonObject { ["base"] = talisman },
                    },
                }),
            },
        };

        var converter = new MaxrollBuildConverter(metadata, new JsonObject(), new JsonObject(), new JsonObject());
        var variant = Assert.Single(converter.Convert(profile, "endgame", "Endgame", false));
        var guide = new ImportedGuide { Source = "Maxroll", Variants = [variant] };
        Assert.Equal(!hasKnownSword, variant.HasUnresolvedPrimaryWeapon);
        Assert.Equal(hasKnownSword ? ["Two Hand Swords", "Talismans"] : new[] { "Talismans" }, variant.Weapons.Select(weapon => weapon.ItemClassSlug));
        Assert.Equal(expectedClass, guide.InferWeaponClass(value => value.Weapons.FirstOrDefault()?.ItemClassSlug));
        var restored = JsonSerializer.Deserialize<ImportedGuide>(JsonSerializer.Serialize(guide));
        Assert.Equal(expectedClass, restored.InferWeaponClass(value => value.Weapons.FirstOrDefault()?.ItemClassSlug));
    }

    [Fact]
    public async Task ResolvesShadowAscendancyDespiteMaxrollPlaceholderName()
    {
        var root = Directory.CreateTempSubdirectory("LurkerMaxrollShadow-");
        try
        {
            using var http = new HttpClient(new PlannerHandler(shadow: true));
            var pathOfBuilding = new PathOfBuildingService();
            var service = new BuildService(pathOfBuilding, new MobalyticsService(http, pathOfBuilding), root.FullName,
                Path.Combine(root.FullName, "pob"), new MaxrollService(http));
            var token = TestContext.Current.CancellationToken;

            var build = await service.ImportGuideAsync(PlannerUrl, token);
            Assert.Equal("Shadow", build.Class);
            Assert.Equal("Assassin", build.Ascendancy);
            Assert.Equal("Assassin", build.ImportedGuide.Ascendancy);
            Assert.All(build.ImportedGuide.Variants, variant =>
            {
                Assert.Equal("Assassin", variant.Ascendancy);
                Assert.Equal("Shadow1", variant.NativeBuild["ascendancy"].GetValue<string>());
                variant.Ascendancy = "[DNT-UNUSED] Ice Fisher";
            });

            build.ImportedGuide.Ascendancy = "[DNT-UNUSED] Ice Fisher";
            await File.WriteAllTextAsync(build.FilePath, JsonSerializer.Serialize(build.ImportedGuide), token);
            var restored = service.Get(build.FilePath);
            pathOfBuilding.SelectGuideVariant(restored, "abc12345:endgame");
            Assert.Equal("Assassin", restored.Ascendancy);
            Assert.Equal("Assassin", restored.ImportedGuide.Ascendancy);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("https://maxroll.gg.example.com/poe2/planner/abc12345")]
    [InlineData("https://maxroll.gg/poe/planner/abc12345")]
    [InlineData("https://maxroll.gg/poe2/planner/..%2fabc12345")]
    [InlineData("http://maxroll.gg/poe2/planner/abc12345")]
    public void RejectsUnsupportedUrls(string url) => Assert.Throws<ArgumentException>(() => MaxrollService.ParseUrl(url));

    private sealed class PlannerHandler(bool shadow = false) : HttpMessageHandler
    {
        public string EmbeddedPlannerId { get; set; } = "abc12345";
        public string PatchTag { get; set; } = "0.5.5 The Forbidden Rites";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            var payload = url switch
            {
                GuideUrl => """<script>window.__remixContext = {"state":{"loaderData":{"branch-posts":{"post":{"tags":[{"name":"PATCH_TAG"}],"gutenbergBlock":{"attributes":{"url":"https://maxroll.gg/poe2/planner/abc12345#planner"}}}}}}};</script>"""
                    .Replace("abc12345", EmbeddedPlannerId, StringComparison.Ordinal)
                    .Replace("PATCH_TAG", PatchTag, StringComparison.Ordinal),
                "https://planners.maxroll.gg/profiles/load/poe2/abc12345" => Profile("abc12345"),
                "https://planners.maxroll.gg/profiles/load/poe2/xyz98765" => Profile("xyz98765"),
                "https://planners.maxroll.gg/profiles/load/poe2/iac3702w" => JsonSerializer.Serialize(new { data = """{"FourUniqueBootsDex5":{"name":"Bushwhack"}}""" }),
                "https://assets-ng.maxroll.gg/poe2planner/game/data.min.json" => Metadata,
                "https://assets-ng.maxroll.gg/poe2planner/game/tree405.json" => Tree,
                _ => throw new InvalidOperationException(url),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) });
        }

        private string Profile(string id)
        {
            var configuration = JsonNode.Parse(Configuration)!;
            if (shadow)
            {
                configuration["class"] = "DexIntFour";
                configuration["ascendancy"] = "Shadow1";
            }
            configuration["buildMetadata"] = new JsonObject { ["minLevel"] = 0 };
            configuration["passives"]["variants"][0]["buildMetadata"] = new JsonObject { ["minLevel"] = 1 };
            configuration["skills"]["steps"][0]["buildMetadata"] = new JsonObject { ["minLevel"] = 1 };
            var maps = configuration.DeepClone();
            maps["id"] = "maps";
            maps["name"] = "Maps";
            maps["buildMetadata"] = new JsonObject { ["minLevel"] = 65 };
            var trees = maps["passives"]["variants"].AsArray();
            trees[0]["buildMetadata"] = new JsonObject { ["minLevel"] = 90 };
            trees.Add(JsonNode.Parse("""{"history":[11],"buildMetadata":{"minLevel":95}}"""));
            var skillSteps = maps["skills"]["steps"].AsArray();
            skillSteps[0]["buildMetadata"] = new JsonObject { ["minLevel"] = 90 };
            skillSteps[0]["skills"][0]["gems"][1]["buildMetadata"] = new JsonObject { ["minLevel"] = 75 };
            var laterSkills = skillSteps[0].DeepClone();
            laterSkills["buildMetadata"]["minLevel"] = 95;
            skillSteps.Add(laterSkills);
            var endgame = configuration.DeepClone();
            endgame["id"] = "endgame";
            endgame["name"] = "Endgame";
            endgame["buildMetadata"]["minLevel"] = 90;
            endgame["equipment"]["variants"][0]["buildMetadata"] = new JsonObject { ["minLevel"] = 90 };
            endgame["passives"]["variants"][0]["buildMetadata"]["minLevel"] = 90;
            endgame["skills"]["steps"][0]["buildMetadata"]["minLevel"] = 90;
            var data = new JsonObject
            {
                ["profiles"] = new JsonArray(configuration, maps, endgame),
                ["items"] = JsonNode.Parse("""{"1":{"base":"staff","rarity":"rare"},"2":{"base":"boots","rarity":"unique","unique":"FourUniqueBootsDex5"}}"""),
            };
            return JsonSerializer.Serialize(new { id, game = "poe2", name = "Plant Build by GuideAuthor", user = new { username = "GuideAuthor" }, date = "2026-12-14 05:26:43", data = data.ToJsonString() });
        }

        private const string Configuration = """
            {"id":"campaign","name":"Campaign","class":"IntFourb","ascendancy":"Sorceress3","version":405,
             "equipment":{"variants":[{"id":"gear","items":{"Weapon":1,"Boots":2}}]},
             "skills":{"steps":[{"skills":[{"gems":[{"id":"SkillGemEntangle","level":7},{"id":"SupportGemControlledDestruction"}]}]}]},
             "passives":{"variants":[{"history":[10,11,{"remove":[11],"add":[{"id":12,"set":2}]}],"attributes":{"10":2}}]}}
            """;
        private const string Metadata = """
            {"characters":{"IntFourb":{"name":"Sorceress","ascendancies":{"Sorceress3":{"name":"Disciple of Varashta"}}},
               "DexIntFour":{"name":"Shadow","ascendancies":{"Shadow1":{"name":"[DNT-UNUSED] Ice Fisher"}}}},
             "items":{"staff":{"name":"Voltaic Staff","item_class":"Staff"},"boots":{"name":"Lizardscale Boots","item_class":"Boots"},
               "SkillGemEntangle":{"name":"Entangle","skill_gem":{"type":0,"requirements":{"int":5}}},
               "SupportGemControlledDestruction":{"name":"Controlled Destruction","skill_gem":{"type":1}}},
             "item_classes":{"Staff":{"name":"Staves"},"Boots":{"name":"Boots"}}}
            """;
        private const string Tree = """
            {"passive_tree":{"nodes":{"10":{"skill_id":"attribute1"},"11":{"skill_id":"removed"},"12":{"skill_id":"spell_damage1"}}},
             "passive_skills":{"attribute1":{"variant_type":"GenericAttribute"},"generic_attribute_intelligence_":{"name":"Intelligence"}},
             "passive_variants":{"GenericAttribute":{"skills":["generic_attribute_strength","generic_attribute_dexterity","generic_attribute_intelligence_"]}}}
            """;
    }
}
