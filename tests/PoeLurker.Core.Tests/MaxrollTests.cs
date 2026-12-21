using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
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
            var service = new BuildService(pathOfBuilding, new MobalyticsService(http), root.FullName,
                Path.Combine(root.FullName, "pob"), new MaxrollService(http));
            var token = TestContext.Current.CancellationToken;

            var build = await service.ImportGuideAsync(GuideUrl + "#skills", token);
            Assert.Equal("Maxroll", build.ImportedGuide.Source);
            Assert.Equal(GuideUrl + "#skills", build.SourceUrl);
            Assert.Equal("Sorceress", build.Class);
            Assert.Equal("Disciple of Varashta", build.Ascendancy);
            Assert.Equal(["Campaign", "Maps"], build.SkillTrees.Select(configuration => configuration.Title));
            Assert.Equal("abc12345:campaign", build.SelectedVariant.Id);
            var native = build.SelectedVariant.NativeBuild;
            Assert.Equal("Sorceress3", native["ascendancy"].GetValue<string>());
            Assert.Equal(["attribute1", "spell_damage1"], native["passives"].AsArray().Select(node => node["id"].GetValue<string>()));
            Assert.Equal(2, native["passives"][1]["weapon_set"].GetValue<int>());
            Assert.Equal(["Int"], build.SelectedVariant.AttributeNodes);
            Assert.Equal("Staves", build.SelectedVariant.Weapons.Single().ItemClassSlug);
            Assert.Equal("Bushwhack", build.Items.Single().Name);
            Assert.Equal("Entangle", build.SelectedVariant.Skills.Single().Name);
            Assert.Equal("Controlled Destruction", build.SelectedVariant.Skills.Single().Supports.Single().Name);
            Assert.Equal(5, build.SelectedVariant.GemRequirements.Int);

            pathOfBuilding.SelectGuideVariant(build, "abc12345:maps");
            Assert.Equal("Maps", build.SelectedVariant.Name);
            var repeated = await service.ImportGuideAsync(PlannerUrl, token);
            Assert.Equal(build.FilePath, repeated.FilePath);
            Assert.Equal(build.SourceUrl, repeated.SourceUrl);
            var restored = Assert.Single(service.Get());
            Assert.Equal("Maxroll", restored.ImportedGuide.Source);
            Assert.Equal(2, restored.SkillTrees.Count);
            using var export = JsonDocument.Parse(PathOfBuildingService.ConvertNativeBuild(restored.SelectedVariant.NativeBuild, "Poe Lurker", false, true, false));
            Assert.True(export.RootElement.TryGetProperty("passives", out _));
            Assert.False(export.RootElement.TryGetProperty("skills", out _));
            Assert.False(export.RootElement.TryGetProperty("inventory_slots", out _));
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

    private sealed class PlannerHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            var payload = url switch
            {
                GuideUrl => """<script>window.__remixContext = {"state":{"loaderData":{"branch-posts":{"post":{"gutenbergBlock":{"attributes":{"url":"https://maxroll.gg/poe2/planner/abc12345#planner"}}}}}}};</script>""",
                "https://planners.maxroll.gg/profiles/load/poe2/abc12345" => Profile(),
                "https://planners.maxroll.gg/profiles/load/poe2/iac3702w" => JsonSerializer.Serialize(new { data = """{"FourUniqueBootsDex5":{"name":"Bushwhack"}}""" }),
                "https://assets-ng.maxroll.gg/poe2planner/game/data.min.json" => Metadata,
                "https://assets-ng.maxroll.gg/poe2planner/game/tree405.json" => Tree,
                _ => throw new InvalidOperationException(url),
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) });
        }

        private static string Profile()
        {
            var configuration = JsonNode.Parse(Configuration)!;
            var maps = configuration.DeepClone();
            maps["id"] = "maps";
            maps["name"] = "Maps";
            var data = new JsonObject
            {
                ["profiles"] = new JsonArray(configuration, maps),
                ["items"] = JsonNode.Parse("""{"1":{"base":"staff","rarity":"rare"},"2":{"base":"boots","rarity":"unique","unique":"FourUniqueBootsDex5"}}"""),
            };
            return JsonSerializer.Serialize(new { id = "abc12345", game = "poe2", name = "Plant Build", date = "2026-12-14 05:26:43", data = data.ToJsonString() });
        }

        private const string Configuration = """
            {"id":"campaign","name":"Campaign","class":"IntFourb","ascendancy":"Sorceress3","version":405,
             "equipment":{"variants":[{"id":"gear","items":{"Weapon":1,"Boots":2}}]},
             "skills":{"steps":[{"skills":[{"gems":[{"id":"SkillGemEntangle","level":7},{"id":"SupportGemControlledDestruction"}]}]}]},
             "passives":{"variants":[{"history":[10,11,{"remove":[11],"add":[{"id":12,"set":2}]}],"attributes":{"10":2}}]}}
            """;
        private const string Metadata = """
            {"characters":{"IntFourb":{"name":"Sorceress","ascendancies":{"Sorceress3":{"name":"Disciple of Varashta"}}}},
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
