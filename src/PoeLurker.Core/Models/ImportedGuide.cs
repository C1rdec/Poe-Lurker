namespace PoeLurker.Core.Models;

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

public sealed class ImportedGuide
{
    private const string PatchNumber = @"\d+(?:\.\d+)+[a-z]?";
    private const string PatchLabel = $@"(?:(?i:v(?:ersion)?\.?|patch)\s*)?(?<patch>{PatchNumber})";
    private const string PatchInTitle = $@"(?<![\w.])(?:\[\s*{PatchLabel}\s*\]|\(\s*{PatchLabel}\s*\)|{PatchLabel})(?![\w.])";

    public string Source { get; set; } = "Mobalytics";
    public string DocumentId { get; set; }
    public string SourceUrl { get; set; }
    public string CanonicalUrl { get; set; }
    public string Name { get; set; }
    public string SourceAuthor { get; set; }
    public string ClassName { get; set; }
    public string Ascendancy { get; set; }
    public string GameVersion { get; set; }
    public DateTimeOffset? SourceUpdatedAt { get; set; }
    public DateTimeOffset ImportedAt { get; set; }
    public List<ImportedGuideVariant> Variants { get; set; } = [];

    [JsonIgnore]
    public string Author
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(SourceAuthor))
            {
                return SourceAuthor;
            }

            var match = MatchAuthor(TitleWithoutVersion);
            return match.Success ? match.Groups["author"].Value : NativeAuthor ?? ProfileAuthor;
        }
    }

    internal string DisplayName
    {
        get
        {
            var title = TitleWithoutVersion;
            var author = Author;
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(author))
            {
                return title;
            }

            var attribution = $@"(?:\bby\s+)?{Regex.Escape(author)}(?:['’]s\b|['’](?=\s))?";
            var cleaned = Regex.Replace(title, $@"\[\s*{attribution}\s*\]|\(\s*{attribution}\s*\)|(?<!\w){attribution}(?!\w)",
                string.Empty, RegexOptions.IgnoreCase);
            return cleaned == title ? title : NormalizeTitle(cleaned);
        }
    }

    private string NativeAuthor => Variants.Select(variant => variant.NativeBuild?["author"])
        .OfType<JsonValue>()
        .Select(value => value.TryGetValue<string>(out var author) ? author : null)
        .FirstOrDefault(author => !string.IsNullOrWhiteSpace(author));

    private string ProfileAuthor => Source == "Mobalytics"
        && Uri.TryCreate(CanonicalUrl, UriKind.Absolute, out var uri)
        && uri.AbsolutePath.Trim('/').Split('/') is ["poe-2", "profile", var profile, "builds", _]
            ? profile : null;

    private Match MatchAuthor(string title)
    {
        var pattern = @"\S+?";
        if ((NativeAuthor ?? ProfileAuthor) is { } author)
        {
            pattern = $@"(?:{Regex.Escape(author)}|\S+?)";
        }

        return Regex.Match(title ?? string.Empty, $@"^(?<author>{pattern})['’]s\s+(?=\S)", RegexOptions.IgnoreCase);
    }

    private string TitleWithoutVersion
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                return Name;
            }

            var title = Regex.Replace(Name, PatchInTitle, string.Empty);
            if (title == Name)
            {
                return Name;
            }

            title = NormalizeTitle(title);
            return string.IsNullOrWhiteSpace(title) ? Name : title;
        }
    }

    internal string TitleVersion => GetTitleVersion(Name);

    internal static string GetTitleVersion(string title)
        => GetVersionMatch(title, PatchInTitle);

    internal static string GetTagVersion(string tag)
        => GetVersionMatch(tag, $@"^\s*{PatchLabel}(?=\s|$)");

    private static string GetVersionMatch(string value, string pattern)
        => Regex.Match(value ?? string.Empty, pattern) is { Success: true } match ? match.Groups["patch"].Value : null;

    private static string NormalizeTitle(string title)
    {
        title = Regex.Replace(title, @"\s+", " ");
        return Regex.Replace(title, @"([|:–—•,-])\s+[|:–—•,-]", "$1").Trim(' ', '|', ':', '–', '—', '•', ',', '-');
    }

    public string InferWeaponClass(Func<ImportedGuideVariant, string> resolveVariantWeapon)
        => GetWeaponVariant() is { } variant ? resolveVariantWeapon(variant) : null;

    public ImportedGuideVariant GetWeaponVariant()
        => GetMostAllocatedVariant() is { HasUnresolvedPrimaryWeapon: false } variant ? variant : null;

    public IReadOnlyList<string> InferAttributes(Func<ImportedGuideVariant, IReadOnlyDictionary<string, decimal>> getArmourVotes)
    {
        return GetMostAllocatedVariant() is { } variant ? variant.InferAttributes(getArmourVotes(variant)) : [];
    }

    private ImportedGuideVariant GetMostAllocatedVariant()
        => Variants.Where(variant => variant.NativeBuild != null)
            .OrderByDescending(variant => variant.AllocatedPassiveCount ?? (variant.NativeBuild["passives"] as JsonArray)?.Count ?? 0)
            .FirstOrDefault();
}

public sealed class ImportedGuideVariant
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string ClassName { get; set; }
    public string Ascendancy { get; set; }
    public int? AllocatedPassiveCount { get; set; }
    public JsonObject NativeBuild { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasUnresolvedPrimaryWeapon { get; set; }
    public List<GuideItem> Weapons { get; set; } = [];
    public List<GuideItem> Armour { get; set; } = [];
    public List<string> UniqueItems { get; set; } = [];
    public List<string> AttributeNodes { get; set; } = [];
    public GuideAttributes GemRequirements { get; set; }
    public List<GuideSkill> Skills { get; set; } = [];

    public IReadOnlyList<string> InferAttributes(IReadOnlyDictionary<string, decimal> armourVotes)
    {
        string[] attributes = ["Str", "Dex", "Int"];
        var explicitCounts = attributes.ToDictionary(attribute => attribute,
            attribute => (decimal)AttributeNodes.Count(node => string.Equals(node, attribute, StringComparison.OrdinalIgnoreCase)));
        var gemCounts = new Dictionary<string, decimal>
        {
            ["Str"] = GemRequirements?.Str ?? 0,
            ["Dex"] = GemRequirements?.Dex ?? 0,
            ["Int"] = GemRequirements?.Int ?? 0,
        };

        // Recommended armour bases directly identify compatible filter bases.
        // Passive allocations and support gem requirements can resolve equal armour votes.
        var armour = attributes.Select(attribute => (Attribute: attribute, Votes: armourVotes.GetValueOrDefault(attribute)))
            .Where(attribute => attribute.Votes > 0)
            .OrderByDescending(attribute => attribute.Votes)
            .ThenByDescending(attribute => explicitCounts[attribute.Attribute])
            .ThenByDescending(attribute => gemCounts[attribute.Attribute])
            .ToArray();
        if (armour.Length > 0 && (armour.Length < 3 || armour[0].Votes > armour[2].Votes))
        {
            var preferred = armour.Where(attribute => attribute.Votes * 2 >= armour[0].Votes).ToArray();
            // When both secondary attributes have equal support, keep only the clear primary.
            var count = preferred.Length == 3 && preferred[1].Votes == preferred[2].Votes ? 1 : 2;
            return preferred.Take(count).Select(attribute => attribute.Attribute).ToArray();
        }

        var explicitTotal = explicitCounts.Values.Sum();
        if (explicitTotal > 0 && explicitTotal * 2 >= AttributeNodes.Count)
        {
            return Rank(explicitCounts);
        }

        return Rank(gemCounts);
    }

    private static IReadOnlyList<string> Rank(IReadOnlyDictionary<string, decimal> values)
    {
        var ranked = values.Where(value => value.Value > 0)
            .OrderByDescending(value => value.Value).ToArray();
        if (ranked.Length == 0 || (ranked.Length > 1 && ranked[0].Value == ranked[1].Value))
        {
            return [];
        }

        return ranked.Where(value => value.Value >= ranked[0].Value * 0.75m).Take(2).Select(value => value.Key).ToArray();
    }
}

public sealed record GuideItem(string Name, string ItemClassSlug, bool IsUnique);

public sealed record GuideAttributes(int Str, int Dex, int Int);

public sealed record GuideSkill(string Name, string Slug, int Level, string IconUrl, List<GuideSupport> Supports);

public sealed record GuideSupport(string Name, string Slug, string IconUrl);
