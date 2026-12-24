namespace PoeLurker.Core.Services;

using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using PoeLurker.Core.Models;

/// <summary>
/// Imports shared Maxroll planners using their public profile and game-data endpoints.
/// </summary>
public class MaxrollService(HttpClient client) : HttpServiceBase(client)
{
    private const string Profiles = "https://planners.maxroll.gg/profiles/load/poe2/";
    private const string GameData = "https://assets-ng.maxroll.gg/poe2planner/game/";
    private const string UniqueDatabase = "iac3702w";

    public async Task<ImportedGuide> GetGuideAsync(string url, CancellationToken token = default)
    {
        var link = ParseUrl(url);
        (string[] plannerIds, string gameVersion) = link.IsPlanner
            ? ([link.Slug], null)
            : await GetArticleAsync(link.Canonical, token).ConfigureAwait(false);
        var profiles = new List<(JsonNode Record, JsonNode Data)>();
        foreach (var id in plannerIds)
        {
            var record = await GetJsonAsync(Profiles + id, token).ConfigureAwait(false);
            if (Text(record["id"]) != id || Text(record["game"]) != "poe2")
            {
                throw new InvalidDataException("Maxroll returned an invalid planner.");
            }

            var data = ReadProfileData(record);
            if (Array(data["profiles"]).Count > 0 || data["planner"] is JsonObject)
            {
                profiles.Add((record, data));
            }
        }

        if (profiles.Count == 0)
        {
            throw new InvalidDataException("No character build planner was found in the Maxroll guide.");
        }

        var metadataTask = GetJsonAsync(GameData + "data.min.json", token);
        var uniquesTask = GetJsonAsync(Profiles + UniqueDatabase, token);
        await Task.WhenAll(metadataTask, uniquesTask).ConfigureAwait(false);
        var metadata = await metadataTask.ConfigureAwait(false);
        var uniques = ReadProfileData(await uniquesTask.ConfigureAwait(false));
        var first = profiles[0].Record;
        var guide = new ImportedGuide
        {
            Source = "Maxroll",
            DocumentId = Text(first["id"]),
            SourceUrl = link.Original,
            CanonicalUrl = link.Canonical.AbsoluteUri,
            Name = Text(first["name"]),
            GameVersion = gameVersion,
            SourceUpdatedAt = profiles.Select(profile => DateTimeOffset.TryParse(Text(profile.Record["date"]), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var updated) ? (DateTimeOffset?)updated : null).Max(),
            ImportedAt = DateTimeOffset.UtcNow,
        };
        guide.GameVersion ??= guide.TitleVersion;

        var trees = new Dictionary<int, JsonNode>();
        foreach (var (record, data) in profiles)
        {
            var plannerId = Text(record["id"]);
            var configurations = Array(data["profiles"]);
            var legacy = configurations.Count == 0;
            if (legacy) configurations = new JsonArray(data["planner"].DeepClone());
            foreach (var configuration in configurations)
            {
                token.ThrowIfCancellationRequested();
                if (configuration?["hidden"]?.GetValue<bool>() == true) continue;
                var version = Number(configuration["version"]);
                if (version <= 0) throw new InvalidDataException("Maxroll did not provide the passive tree version.");
                if (!trees.TryGetValue(version, out var tree))
                {
                    tree = await GetJsonAsync(GameData + $"tree{version}.json", token).ConfigureAwait(false);
                    trees.Add(version, tree);
                }

                var configurationId = legacy ? plannerId : Text(configuration["id"]);
                if (string.IsNullOrWhiteSpace(configurationId)) throw new InvalidDataException("Maxroll returned a build without a configuration ID.");
                var name = Text(configuration["name"]) ?? guide.Name;
                var converter = new MaxrollBuildConverter(metadata, tree, uniques, data["items"]);
                foreach (var variant in converter.Convert(configuration, plannerId + ":" + configurationId, name, legacy))
                {
                    guide.ClassName ??= variant.ClassName;
                    guide.Ascendancy ??= variant.Ascendancy;
                    if (variant.NativeBuild != null)
                    {
                        variant.NativeBuild["link"] = guide.CanonicalUrl;
                        var author = Text(record["user"]?["username"]);
                        if (author != null) variant.NativeBuild["author"] = author;
                    }
                    guide.Variants.Add(variant);
                }
            }
        }

        if (string.IsNullOrWhiteSpace(guide.Name) || guide.Variants.Count == 0 || guide.Variants.All(variant => variant.NativeBuild == null)
            || guide.Variants.Select(variant => variant.Id).Distinct().Count() != guide.Variants.Count)
        {
            throw new InvalidDataException("Maxroll returned no valid Build Planner configurations.");
        }

        return guide;
    }

    private async Task<(string[] PlannerIds, string GameVersion)> GetArticleAsync(Uri url, CancellationToken token)
    {
        var html = await GetText(url.AbsoluteUri, token).ConfigureAwait(false);
        const string marker = "window.__remixContext = ";
        var start = html.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException("Maxroll returned no build guide data.");
        var end = html.IndexOf("</script>", start, StringComparison.OrdinalIgnoreCase);
        if (end < 0) throw new InvalidDataException("Maxroll returned an incomplete build guide.");
        // The loader data contains the published WordPress blocks and their planner embeds.
        var json = html[(start + marker.Length)..end].Trim().TrimEnd(';');
        var context = JsonNode.Parse(json);
        var post = context?["state"]?["loaderData"]?["branch-posts"]?["post"];
        if (post == null) throw new InvalidDataException("Maxroll could not find the build guide.");
        var ids = GetPlannerIds(post["gutenbergBlock"]).Distinct().ToArray();
        if (ids.Length == 0) throw new InvalidDataException("The Maxroll guide does not contain an embedded build planner.");
        var version = Array(post["tags"]).Select(tag => ImportedGuide.GetTagVersion(Text(tag?["name"])))
            .FirstOrDefault(value => value != null) ?? ImportedGuide.GetTitleVersion(Text(post["title"]));
        return (ids, version);
    }

    private static IEnumerable<string> GetPlannerIds(JsonNode blocks)
    {
        if (blocks is JsonArray array)
        {
            foreach (var id in array.SelectMany(GetPlannerIds)) yield return id;
        }
        else if (blocks is JsonObject block)
        {
            if (block["attributes"] is JsonObject attributes)
            {
                foreach (var key in new[] { "url", "link" })
                {
                    if (Uri.TryCreate(Text(attributes[key]), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
                        && (uri.Host is "maxroll.gg" or "www.maxroll.gg") && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo)
                        && uri.AbsolutePath.Trim('/').Split('/') is ["poe2", "planner", var id] && IsPlannerId(id))
                    {
                        yield return id.ToLowerInvariant();
                    }
                }
            }

            foreach (var id in GetPlannerIds(block["innerBlocks"])) yield return id;
        }
    }

    private async Task<JsonNode> GetJsonAsync(string url, CancellationToken token)
        => await Client.GetFromJsonAsync<JsonNode>(url, token).ConfigureAwait(false)
            ?? throw new InvalidDataException("Maxroll returned an empty response.");

    private static JsonNode ReadProfileData(JsonNode profile)
        => JsonNode.Parse(Text(profile["data"]) ?? throw new InvalidDataException("Maxroll returned no planner data."))
            ?? throw new InvalidDataException("Maxroll returned no planner data.");

    internal static string Text(JsonNode value) => value is JsonValue json && json.TryGetValue<string>(out var text) ? text : null;
    internal static int Number(JsonNode value) => value is JsonValue json && json.TryGetValue<int>(out var number) ? number : 0;
    internal static JsonArray Array(JsonNode value) => value as JsonArray ?? [];

    internal static bool IsPlannerId(string value) => value is { Length: 8 } && value.All(c => char.IsAsciiLetterOrDigit(c));

    internal static GuideLink ParseUrl(string value)
    {
        var original = value?.Trim();
        if (original == null || original.Any(char.IsControl) || original.Contains('\\')
            || !Uri.TryCreate(original, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.Host is not ("maxroll.gg" or "www.maxroll.gg") || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new ArgumentException("Enter a public Maxroll PoE 2 build guide or planner URL.");
        }

        var segments = uri.AbsolutePath.Trim('/').Split('/');
        if (segments is ["poe2", "planner", var id] && IsPlannerId(id))
        {
            id = id.ToLowerInvariant();
            return new(original, new Uri($"https://maxroll.gg/poe2/planner/{id}"), id, true);
        }

        if (segments is ["poe2", "build-guides", var slug] && slug.Length is > 0 and <= 160
            && slug.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            return new(original, new Uri($"https://maxroll.gg/poe2/build-guides/{slug}"), slug, false);
        }

        throw new ArgumentException("Enter a public Maxroll PoE 2 build guide or planner URL.");
    }

    internal sealed record GuideLink(string Original, Uri Canonical, string Slug, bool IsPlanner);
}
