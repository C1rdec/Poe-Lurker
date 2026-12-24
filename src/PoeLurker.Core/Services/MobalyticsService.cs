//-----------------------------------------------------------------------
// <copyright file="MobalyticsService.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using PoeLurker.Core.Models;

public class MobalyticsService : HttpServiceBase
{
    private const string Endpoint = "https://mobalytics.gg/api/poe-2/v1/graphql/query";
    private const string GuideFields = """
        id status updatedAt author { name } tags { data { groupSlug name } }
        content { ... on NgfDocumentCmWidgetContentVariantsV1 { data { childrenVariants { id title } } } }
        data { name pobCode buildVariants { values { id
            passiveTree {
                mainTree { selectedSlugs }
                set1Tree { selectedSlugs } set2Tree { selectedSlugs } set3Tree { selectedSlugs }
                ascendancyTree { selectedSlugs }
                attributeNodes { attribute nodeSlug }
            }
            skillGems {
                gemRequirements { str dex int }
                gems { activeSkill { name gemSlug level gemIconURL iconURL } subSkills { gemSlug iconURL } }
                priorityGems { gemSlug name }
            }
            equipment {
                mainHand { set1 { commonItem { ...Item } } set2 { commonItem { ...Item } } set3 { commonItem { ...Item } } }
                offHand { set1 { commonItem { ...Item } } set2 { commonItem { ...Item } } set3 { commonItem { ...Item } } }
                helmet { commonItem { ...Item } } body { commonItem { ...Item } } gloves { commonItem { ...Item } }
                boots { commonItem { ...Item } } amulet { commonItem { ...Item } } belt { commonItem { ...Item } }
                leftRing { commonItem { ...Item } } rightRing { commonItem { ...Item } } extraRing { commonItem { ...Item } }
                flask1 { commonItem { ...Item } } flask2 { commonItem { ...Item } }
                charm1 { commonItem { ...Item } } charm2 { commonItem { ...Item } } charm3 { commonItem { ...Item } }
            }
        } } }
        """;
    private const string ItemFragment = "fragment Item on Poe2DocumentUgWidgetEquipmentCommonV1 { name itemClassSlug isUnique }";
    private const string ExportQuery = """
        query ExportBuild($input: Poe2UserGeneratedDocumentInputById!, $variantId: String!) {
            poe2 { documents { userGeneratedDocumentById(input: $input) {
                error errorMessage data { exportToGame(variantId: $variantId) }
            } } }
        }
        """;

    private readonly PathOfBuildingService _pathOfBuildingService;

    public MobalyticsService(HttpClient client, PathOfBuildingService pathOfBuildingService) : base(client)
    {
        _pathOfBuildingService = pathOfBuildingService;
    }

    public async Task<string> GetPobCodeAsync(string buildUrl, CancellationToken token = default)
    {
        var link = ParseUrl(buildUrl);
        var document = await ResolveDocumentAsync(link, "data { pobCode }", string.Empty, token).ConfigureAwait(false);
        var code = Text(document["data"]?["pobCode"]);
        return string.IsNullOrWhiteSpace(code) ? null : code.Trim();
    }

    public async Task<ImportedGuide> GetGuideAsync(string buildUrl, CancellationToken token = default)
    {
        var link = ParseUrl(buildUrl);
        var document = await ResolveDocumentAsync(link, GuideFields, ItemFragment, token).ConfigureAwait(false);
        var data = document["data"] ?? throw new InvalidDataException("Mobalytics returned no guide data.");
        var id = Text(document["id"]);
        if (!Guid.TryParse(id, out _) || Text(document["status"]) != "PUBLISHED")
        {
            throw new InvalidDataException("Mobalytics returned an invalid or unpublished guide.");
        }

        var tags = Array(document["tags"]?["data"]);
        var guide = new ImportedGuide
        {
            DocumentId = id,
            SourceUrl = link.Original,
            CanonicalUrl = link.Canonical.AbsoluteUri,
            Name = Text(data["name"]),
            SourceAuthor = Text(document["author"]?["name"]),
            ClassName = Text(tags.FirstOrDefault(tag => Text(tag?["groupSlug"]) == "class")?["name"]),
            Ascendancy = Text(tags.FirstOrDefault(tag => Text(tag?["groupSlug"]) == "ascendancy")?["name"]),
            GameVersion = tags.Where(tag => Text(tag?["groupSlug"]) == "patch")
                .Select(tag => ImportedGuide.GetTagVersion(Text(tag["name"]))).FirstOrDefault(version => version != null),
            SourceUpdatedAt = DateTimeOffset.TryParse(Text(document["updatedAt"]), out var updated) ? updated : null,
        };
        if (string.IsNullOrWhiteSpace(guide.Name))
        {
            throw new InvalidDataException("Mobalytics returned a guide without a name.");
        }

        guide.GameVersion ??= guide.TitleVersion;
        var variants = Array(data["buildVariants"]?["values"]).ToDictionary(value => Text(value["id"]));
        var labels = Array(document["content"]).SelectMany(widget => Array(widget?["data"]?["childrenVariants"]));
        var added = new HashSet<string>(StringComparer.Ordinal);
        foreach (var label in labels)
        {
            var variantId = Text(label?["id"]);
            if (!string.IsNullOrWhiteSpace(variantId) && variants.TryGetValue(variantId, out var variant) && added.Add(variantId))
            {
                guide.Variants.Add(await ReadVariantAsync(link, id, variant, Text(label["title"]), token).ConfigureAwait(false));
            }
        }

        foreach (var (variantId, variant) in variants)
        {
            if (added.Add(variantId))
            {
                guide.Variants.Add(await ReadVariantAsync(link, id, variant, null, token).ConfigureAwait(false));
            }
        }

        if (!guide.Variants.Any(variant => variant.NativeBuild != null))
        {
            throw new InvalidDataException("This guide has no available Build Planner exports.");
        }

        guide.ImportedAt = DateTimeOffset.UtcNow;
        return guide;
    }

    private async Task<ImportedGuideVariant> ReadVariantAsync(GuideLink link, string documentId, JsonNode data, string name, CancellationToken token)
    {
        var id = Text(data["id"]);
        var variant = new ImportedGuideVariant { Id = id, Name = string.IsNullOrWhiteSpace(name) ? id : name };
        var result = await QueryAsync(link, "ExportBuild", ExportQuery, new { input = new { id = documentId }, variantId = id }, token).ConfigureAwait(false);
        var payload = result["userGeneratedDocumentById"];
        EnsureDocument(payload);
        var rawExport = Text(payload["data"]?["exportToGame"]);
        if (!string.IsNullOrWhiteSpace(rawExport))
        {
            if (JsonNode.Parse(rawExport) is not JsonObject native || Text(native["name"]) == null
                || new[] { "passives", "skills", "inventory_slots" }.Any(field => native[field] != null
                    && (native[field] is not JsonArray entries || entries.Any(entry => entry is not JsonObject))))
            {
                throw new InvalidDataException("Mobalytics returned an invalid Build Planner export.");
            }

            await ReconcileAttributePassivesAsync(native["passives"] as JsonArray, data["passiveTree"], token).ConfigureAwait(false);
            if (new[] { "passives", "skills", "inventory_slots" }.Any(field => native[field] is JsonArray { Count: > 0 }))
            {
                variant.NativeBuild = native;
            }
        }

        var equipment = data["equipment"];
        for (var set = 1; set <= 3; set++)
        {
            foreach (var hand in new[] { "mainHand", "offHand" })
            {
                AddItem(equipment?[hand]?[$"set{set}"]?["commonItem"], variant.Weapons, variant.UniqueItems);
            }
        }

        foreach (var slot in new[] { "helmet", "body", "gloves", "boots", "amulet", "belt", "leftRing", "rightRing", "extraRing", "flask1", "flask2", "charm1", "charm2", "charm3" })
        {
            AddItem(equipment?[slot]?["commonItem"], slot is "helmet" or "body" or "gloves" or "boots" ? variant.Armour : null, variant.UniqueItems);
        }

        variant.AttributeNodes = Array(data["passiveTree"]?["attributeNodes"]).Select(node => Text(node?["attribute"])).ToList();
        var gems = data["skillGems"];
        variant.GemRequirements = gems?["gemRequirements"]?.Deserialize<GuideAttributes>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        var priorityGems = Array(gems?["priorityGems"]).ToList();
        foreach (var group in Array(gems?["gems"]))
        {
            var active = group?["activeSkill"];
            if (active != null)
            {
                var supports = new List<GuideSupport>();
                foreach (var support in Array(group["subSkills"]))
                {
                    var slug = Text(support?["gemSlug"]);
                    if (!string.IsNullOrWhiteSpace(slug))
                    {
                        var supportName = Text(priorityGems.FirstOrDefault(gem => Text(gem?["gemSlug"]) == slug)?["name"]);
                        supports.Add(new GuideSupport(supportName, slug, Text(support["iconURL"])));
                    }
                }

                variant.Skills.Add(new GuideSkill(Text(active["name"]), Text(active["gemSlug"]), active["level"]?.GetValue<int>() ?? 0,
                    Text(active["gemIconURL"]) ?? Text(active["iconURL"]), supports));
            }
        }

        return variant;
    }

    private async Task ReconcileAttributePassivesAsync(JsonArray passives, JsonNode tree, CancellationToken token)
    {
        if (passives is not { Count: > 0 } || tree?["attributeNodes"] is not JsonArray { Count: > 0 } attributeNodes)
        {
            return;
        }

        var allocated = new[] { "mainTree", "set1Tree", "set2Tree", "set3Tree", "ascendancyTree" }
            .SelectMany(branch => Array(tree[branch]?["selectedSlugs"]))
            .Select(Text)
            .ToHashSet(StringComparer.Ordinal);
        if (allocated.Count == 0)
        {
            return;
        }

        var nodeIds = await _pathOfBuildingService.GetPassiveNodeIdsAsync(token).ConfigureAwait(false);
        string PlannerId(string slug)
        {
            const string prefix = "node-";
            return slug?.StartsWith(prefix, StringComparison.Ordinal) == true
                && nodeIds.TryGetValue(slug[prefix.Length..], out var id) ? id : null;
        }

        var allocatedIds = allocated.Select(PlannerId).ToHashSet(StringComparer.Ordinal);
        if (allocatedIds.Contains(null))
        {
            return;
        }

        var attributeIds = attributeNodes.Select(node => PlannerId(Text(node?["nodeSlug"]))).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var seenPlainAttributes = new HashSet<string>(StringComparer.Ordinal);

        // The native export can append attribute metadata as passive allocations, even for deselected nodes.
        foreach (var passive in passives.OfType<JsonObject>().ToArray())
        {
            if (passive["id"] is JsonValue value && value.TryGetValue<string>(out var id) && attributeIds.Contains(id)
                && (!allocatedIds.Contains(id) || (passive.Count == 1 && !seenPlainAttributes.Add(id))))
            {
                passives.Remove(passive);
            }
        }
    }

    private static void AddItem(JsonNode item, List<GuideItem> destination, List<string> uniqueItems)
    {
        if (item == null) return;
        var name = Text(item["name"]);
        if (string.IsNullOrWhiteSpace(name)) return;
        var isUnique = item["isUnique"]?.GetValue<bool>() == true;
        destination?.Add(new GuideItem(name, Text(item["itemClassSlug"]), isUnique));
        if (isUnique && !uniqueItems.Contains(name)) uniqueItems.Add(name);
    }

    private async Task<JsonNode> ResolveDocumentAsync(GuideLink link, string fields, string fragments, CancellationToken token)
    {
        var field = link.Profile == null ? "userGeneratedDocumentBySlug" : "userGeneratedDocumentBySlugifiedName";
        var inputType = link.Profile == null ? "Poe2UserGeneratedDocumentInputBySlug" : "NgfUserGeneratedDocumentInputBySlugifiedName";
        object input = link.Profile == null ? new { slug = link.Slug, type = "builds" } : new { slugifiedName = link.Slug, authorProfileName = link.Profile };
        var query = $$"""
            query GetGuide($input: {{inputType}}!) {
                poe2 { documents { {{field}}(input: $input) { error errorMessage data { {{fields}} } } } }
            }
            {{fragments}}
            """;
        var documents = await QueryAsync(link, "GetGuide", query, new { input }, token).ConfigureAwait(false);
        var payload = documents[field];
        EnsureDocument(payload);
        return payload["data"] ?? throw new InvalidDataException("Mobalytics returned no guide data.");
    }

    private async Task<JsonNode> QueryAsync(GuideLink link, string operation, string query, object variables, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new { operationName = operation, query, variables }),
        };
        request.Headers.UserAgent.ParseAdd("Poe-Lurker/1.0");
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Referrer = link.Canonical;
        request.Headers.Add("Origin", "https://mobalytics.gg");
        using var response = await Client.SendAsync(request, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken: token).ConfigureAwait(false);
        if (result?["errors"] is JsonArray { Count: > 0 } errors)
        {
            throw new InvalidDataException(Text(errors[0]?["message"]) ?? "Mobalytics returned a GraphQL error.");
        }

        return result?["data"]?["poe2"]?["documents"] ?? throw new InvalidDataException("Mobalytics returned no document data.");
    }

    private static void EnsureDocument(JsonNode payload)
    {
        if (payload == null || payload["error"] != null)
        {
            throw new InvalidDataException(Text(payload?["errorMessage"]) ?? "Mobalytics could not find the build.");
        }
    }

    private static string Text(JsonNode value) => value?.GetValue<string>();

    private static IEnumerable<JsonNode> Array(JsonNode value) => value is JsonArray array ? array : [];

    internal static GuideLink ParseUrl(string value)
    {
        var original = value?.Trim();
        if (original == null || original.Any(char.IsControl) || original.Contains('\\')
            || !Uri.TryCreate(original, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.Host is not ("mobalytics.gg" or "www.mobalytics.gg") || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new ArgumentException("Enter a public Mobalytics PoE 2 build guide URL.");
        }

        var segments = uri.AbsolutePath.Trim('/').Split('/');
        if (segments is ["poe-2", "builds", var slug] && IsSlug(slug))
        {
            return new GuideLink(original, new Uri($"https://mobalytics.gg/poe-2/builds/{slug}"), slug, null);
        }

        if (segments is ["poe-2", "profile", var profile, "builds", var profileSlug] && IsSlug(profile) && IsSlug(profileSlug))
        {
            return new GuideLink(original, new Uri($"https://mobalytics.gg/poe-2/profile/{profile}/builds/{profileSlug}"), profileSlug, profile);
        }

        throw new ArgumentException("Enter a public Mobalytics PoE 2 build guide URL.");
    }

    private static bool IsSlug(string value) => value.Length is > 0 and <= 160 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    internal sealed record GuideLink(string Original, Uri Canonical, string Slug, string Profile);
}
