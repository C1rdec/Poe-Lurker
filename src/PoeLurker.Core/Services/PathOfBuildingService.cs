//-----------------------------------------------------------------------
// <copyright file="PathOfBuildingService.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using PoeLurker.Core.Extensions;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

/// <summary>
/// Represents the service for Path ofBuilding.
/// </summary>
public class PathOfBuildingService : HttpServiceBase
{
    #region Fields

    private const string SkillTreeDataUrl = "https://raw.githubusercontent.com/grindinggear/poe2-skilltree-export/main/data.json";

    private static readonly Regex ActiveBuildsPattern = new(
        @"^[ \t]*active_builds[ \t]*=[ \t]*(?<builds>[^\r\n]*)",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly object _initializeLock = new();
    private Task _initializeTask;
    private List<Gem> _knownGems = [];
    private List<UniqueItem> _knownUniques = [];
    private Dictionary<string, string> _nodeIdMap = [];

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PathOfBuildingService"/> class.
    /// </summary>
    public PathOfBuildingService() : this(null)
    {
    }

    internal PathOfBuildingService(System.Net.Http.HttpClient client) : base(client)
    {
    }

    #endregion

    #region Properties

    public string BuildPlannerFolder =>Path.Combine( Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Path of Exile 2");

    public string PlannerConfigPath => Path.Combine(BuildPlannerFolder, "poe2_production_Config.ini");

    #endregion

    #region Methods

    /// <summary>
    /// The name of the single Build Planner entry managed by Poe Lurker.
    /// </summary>
    public const string PlannerBuildName = "Poe Lurker";

    private const string PlannerBuildFileName = PlannerBuildName + ".build";

    /// <summary>
    /// Gets the Build Planner .build file path managed by Poe Lurker.
    /// </summary>
    /// <returns>The .build file path.</returns>
    public string GetPlannerFilePath()
    {
        return Path.Combine(BuildPlannerFolder, "BuildPlanner", PlannerBuildFileName);
    }

    public void EnsurePlannerFileExists()
    {
        var path = GetPlannerFilePath();
        if (!Path.IsPathFullyQualified(path) || new FileInfo(path) is { Exists: true, Length: > 0 })
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using var file = File.Open(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
        if (file.Length != 0)
        {
            return;
        }

        JsonSerializer.Serialize(file, new OfficialBuild
        {
            Name = PlannerBuildName,
            Passives = [],
            Skills = [],
            InventorySlots = [],
        });
    }

    public bool IsPlannerBuildSelected()
    {
        try
        {
            using var stream = File.Open(PlannerConfigPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            // The client stores active_builds as a JSON array on a single INI line.
            var match = ActiveBuildsPattern.Match(reader.ReadToEnd());
            if (!match.Success)
            {
                return false;
            }

            using var activeBuilds = JsonDocument.Parse(match.Groups["builds"].Value);
            return activeBuilds.RootElement.ValueKind == JsonValueKind.Array
                && activeBuilds.RootElement.EnumerateArray().Any(build =>
                    build.ValueKind == JsonValueKind.Object
                    && build.TryGetProperty("path", out var path)
                    && path.ValueKind == JsonValueKind.String
                    && string.Equals(Path.GetFileName(path.GetString()), PlannerBuildFileName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Validate the build.
    /// </summary>
    /// <param name="value">the value.</param>
    /// <returns>If the build is valid.</returns>
    public static bool IsValid(string value)
    {
        var xml = GetXml(value);
        if (string.IsNullOrEmpty(xml))
        {
            return false;
        }

        try
        {
            return XDocument.Parse(xml).Root?.Element("Build") != null;
        }
        catch (System.Xml.XmlException)
        {
            return false;
        }
    }

    /// <summary>
    /// Initializes the asynchronous.
    /// </summary>
    /// <returns>
    /// The task awaiter.
    /// </returns>
    public Task InitializeAsync()
    {
        lock (_initializeLock)
        {
            return _initializeTask ??= LoadAsync();
        }
    }

    internal async Task<IReadOnlyDictionary<string, string>> GetPassiveNodeIdsAsync(CancellationToken token)
    {
        await InitializeAsync().WaitAsync(token).ConfigureAwait(false);
        return _nodeIdMap;
    }

    private async Task LoadAsync()
    {
        _nodeIdMap = await LoadNodeIdMapAsync();
        IsInitialize = true;
    }

    /// <summary>
    /// Decodes the specified build.
    /// </summary>
    /// <param name="buildValue">The build value.</param>
    /// <returns>
    /// The xml structure.
    /// </returns>
    public Build Decode(string buildValue)
    {
        var build = new Build()
        {
            Value = buildValue,
        };

        var xml = GetXml(buildValue);
        if (string.IsNullOrEmpty(xml))
        {
            return build;
        }

        build.Xml = xml;
        var document = XDocument.Parse(build.Xml);
        build.IsPoe2 = document.Root.Name == "PathOfBuilding2";
        var buildElement = document.Root.Element("Build");
        if (buildElement != null)
        {
            if (build.IsPoe2)
            {
                var stats = buildElement.Elements("PlayerStat").ToList();
                if (TryGetAttributeTotal(stats, "Str", out var strength)
                    && TryGetAttributeTotal(stats, "Dex", out var dexterity)
                    && TryGetAttributeTotal(stats, "Int", out var intelligence))
                {
                    build.AttributeTotals = (strength, dexterity, intelligence);
                }
            }

            double totalDps = 0;
            double totalDotDps = 0;

            var totalDpsElement = buildElement.Elements("PlayerStat").FirstOrDefault(e => e.Attribute("stat").Value == "TotalDPS");
            if (totalDpsElement != null)
            {
                totalDps = GetDoubleValue(totalDpsElement.Attribute("value"));
            }

            var totalDotDpsElement = buildElement.Elements("PlayerStat").FirstOrDefault(e => e.Attribute("stat").Value == "TotalDotDPS");
            if (totalDotDpsElement != null)
            {
                totalDotDps = GetDoubleValue(totalDotDpsElement.Attribute("value"));
            }

            build.Damage = new DamageValue()
            {
                IsDot = totalDotDps > totalDps,
                Value = totalDotDps > totalDps ? totalDotDps : totalDps,
            };

            var classAttribute = buildElement.Attribute("className");
            if (classAttribute != null)
            {
                build.Class = classAttribute.Value;
            }

            var ascendancyAttribute = buildElement.Attribute("ascendClassName");
            if (ascendancyAttribute != null)
            {
                build.Ascendancy = ascendancyAttribute.Value;
            }
        }

        var notesElement = document.Root.Element("Notes");
        if (notesElement != null)
        {
            build.Notes = notesElement.Value.Trim();
        }

        var skillsElement = document.Root.Element("Skills");
        if (skillsElement != null)
        {
            foreach (var element in skillsElement.Descendants("Skill"))
            {
                var skill = Skill.FromXml(element, _knownGems ?? []);
                if (skill.Gems.Any())
                {
                    build.AddSkill(skill);
                }
            }
        }

        var treeElement = document.Root.Element("Tree");
        if (treeElement != null)
        {
            var index = 1;
            foreach (var element in treeElement.Elements("Spec"))
            {
                var urlElement = element.Element("URL");
                var information = new SkillTreeInformation
                {
                    Index = index++,
                    Url = urlElement?.Value.Trim().Replace("passive-skill-tree", "fullscreen-passive-skill-tree"),
                    Version = element?.Attribute("treeVersion")?.Value.Replace('_', '.'),
                    Title = element?.Attribute("title")?.Value,
                    RequiredLevel = EstimateRequiredLevel(element),
                };

                build.SkillTrees.Add(information);
            }

            var sorted = build.SkillTrees.OrderByDescending(t => t.RequiredLevel).ThenByDescending(t => t.Index).ToList();
            build.SkillTrees.Clear();
            build.SkillTrees.AddRange(sorted);
            build.SelectedSkillTree = build.SkillTrees.FirstOrDefault();
            build.DefaultSkillTree = build.SelectedSkillTree;
        }

        var itemsElement = document.Root.Element("Items");
        if (itemsElement != null)
        {
            build.EquippedWeapons = GetEquippedWeapons(itemsElement);
            foreach (var element in itemsElement.Elements())
            {
                var value = element.Value.GetLineAfter("Rarity: ");
                if (value != null)
                {
                    var lines = value.Split('\n');
                    var rarity = lines.FirstOrDefault();
                    if (rarity == "UNIQUE" && lines.Length > 2)
                    {
                        var name = lines[1];
                        var uniqueItem = _knownUniques.FirstOrDefault(u => u.Name == name);
                        if (uniqueItem != null)
                        {
                            build.AddItem(uniqueItem);
                        }
                    }
                }
            }
        }

        return build;
    }

    public Build CreateImportedBuild(ImportedGuide guide, string path)
    {
        var build = new Build
        {
            ImportedGuide = guide,
            Name = guide.DisplayName,
            Class = guide.ClassName,
            Ascendancy = guide.Ascendancy,
            IsPoe2 = true,
            FilePath = path,
            SkillTrees = guide.Variants.Select((variant, index) => new SkillTreeInformation
            {
                Index = index + 1,
                VariantId = variant.Id,
                Title = variant.Name,
                IsAvailable = variant.NativeBuild != null,
            }).ToList(),
        };

        build.DefaultSkillTree = build.SkillTrees.FirstOrDefault(tree => tree.IsAvailable);
        SelectGuideVariant(build, build.DefaultSkillTree?.VariantId);
        return build;
    }

    public void SelectGuideVariant(Build build, string variantId)
    {
        if (!build.IsImportedGuide)
        {
            return;
        }

        build.SelectedSkillTree = build.SkillTrees.FirstOrDefault(tree => tree.IsAvailable && tree.VariantId == variantId)
            ?? build.DefaultSkillTree;
        var variant = build.SelectedVariant;
        build.Skills.Clear();
        build.Items.Clear();
        if (variant == null)
        {
            return;
        }

        build.Class = variant.ClassName ?? build.ImportedGuide.ClassName;
        build.Ascendancy = variant.Ascendancy ?? build.ImportedGuide.Ascendancy;

        foreach (var group in variant.Skills)
        {
            if (string.IsNullOrWhiteSpace(group.Name) && string.IsNullOrWhiteSpace(group.Slug))
            {
                continue;
            }

            var skill = new Skill();
            skill.AddGem(CreateGuideGem(group.Slug, group.Name, group.IconUrl, group.Level, false));
            foreach (var support in group.Supports)
            {
                skill.AddGem(CreateGuideGem(support.Slug, support.Name, support.IconUrl, 0, true));
            }

            build.AddSkill(skill);
        }

        if (build.Skills.Count == 0 && variant.NativeBuild?["skills"] is JsonArray nativeSkills)
        {
            foreach (var group in nativeSkills)
            {
                var id = group?["id"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                var skill = new Skill();
                skill.AddGem(CreateNativeGem(id, false));
                foreach (var support in group["support_skills"] as JsonArray ?? [])
                {
                    var supportId = support?["id"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(supportId))
                    {
                        skill.AddGem(CreateNativeGem(supportId, true));
                    }
                }
                build.AddSkill(skill);
            }
        }

        var nativeItems = variant.NativeBuild?["inventory_slots"] as JsonArray ?? [];
        var uniqueNames = variant.UniqueItems.Concat(nativeItems.Select(item => item?["unique_name"]?.GetValue<string>()))
            .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var name in uniqueNames)
        {
            build.AddItem(_knownUniques.FirstOrDefault(item => item.Name == name) ?? new UniqueItem { Name = name, WikiUrl = PoeDBHelper.CreateItemUri(name) });
        }
    }

    private static Gem CreateGuideGem(string slug, string name, string iconUrl, int level, bool isSupport)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            name = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(slug.Replace('-', ' '));
        }

        return new Gem
        {
            Id = slug,
            Name = name,
            Level = level,
            Support = isSupport,
            ImageUrl = Uri.TryCreate(iconUrl, UriKind.Absolute, out var image) && image.Scheme == Uri.UriSchemeHttps ? image : null,
            WikiUrl = PoeDBHelper.CreateItemUri(name),
        };
    }

    private static Gem CreateNativeGem(string id, bool isSupport)
    {
        var name = id.Split('/').Last();
        var prefix = isSupport ? "SupportGem" : "SkillGem";
        if (name.StartsWith(prefix, StringComparison.Ordinal))
        {
            name = name[prefix.Length..];
        }

        name = Regex.Replace(name, "([a-z0-9])([A-Z])", "$1 $2");
        return CreateGuideGem(id, name, null, 0, isSupport);
    }

    private static IReadOnlyList<(string Name, bool IsMagic)> GetEquippedWeapons(XElement itemsElement)
    {
        var activeItemSet = (string)itemsElement.Attribute("activeItemSet");
        var itemSets = itemsElement.Elements("ItemSet");
        var itemSet = itemSets.FirstOrDefault(set => (string)set.Attribute("id") == activeItemSet)
            ?? itemSets.FirstOrDefault() ?? itemsElement;
        var weapons = new List<(string Name, bool IsMagic)>();
        foreach (var slotName in new[] { "Weapon 1", "Weapon 2" })
        {
            var slot = itemSet.Elements("Slot").FirstOrDefault(element => (string)element.Attribute("name") == slotName);
            var itemId = (string)slot?.Attribute("itemId");
            if (string.IsNullOrEmpty(itemId) || itemId == "0")
            {
                continue;
            }

            var item = itemsElement.Elements("Item").FirstOrDefault(element => (string)element.Attribute("id") == itemId);
            var lines = item?.Value.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var rarityIndex = lines == null ? -1 : Array.FindIndex(lines, line => line.StartsWith("Rarity:", StringComparison.Ordinal));
            if (rarityIndex < 0)
            {
                continue;
            }

            var rarity = lines[rarityIndex];
            var baseIndex = rarityIndex + (rarity is "Rarity: RARE" or "Rarity: UNIQUE" ? 2 : 1);
            if (baseIndex < lines.Length)
            {
                weapons.Add((lines[baseIndex], rarity == "Rarity: MAGIC"));
            }
        }

        return weapons;
    }

    /// <summary>
    /// Saves a Path of Building XML as an official PoE2 .build file to the Build Planner directory.
    /// </summary>
    /// <param name="pobXmlOrCode">The PoB XML content or encoded build code.</param>
    /// <param name="buildName">The name for the build.</param>
    /// <returns>The path to the saved .build file, or null if conversion failed.</returns>
    public void AddToPlanner(Build build, bool includeInventorySlots = true, bool includePassives = true, bool includeSkills = true)
    {
        if (!PoeApplicationContext.Poe2)
        {
            return;
        }

        var json = build.IsImportedGuide
            ? ConvertNativeBuild(build.SelectedVariant?.NativeBuild, PlannerBuildName, includeInventorySlots, includePassives, includeSkills)
            : ConvertToOfficialBuild(build.Value, PlannerBuildName, includeInventorySlots, includePassives, includeSkills, build.SelectedSkillTree?.Index);
        if (json == null)
        {
            return;
        }

        if (!Directory.Exists(BuildPlannerFolder))
        {
            return;
        }

        try
        {
            var buildPlannerFolder = Path.Combine(BuildPlannerFolder, "BuildPlanner");
            Directory.CreateDirectory(buildPlannerFolder);

            var path = GetPlannerFilePath();
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, json);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    internal static string ConvertNativeBuild(JsonObject nativeBuild, string name, bool includeInventorySlots, bool includePassives, bool includeSkills)
    {
        if (nativeBuild == null)
        {
            return null;
        }

        var output = (JsonObject)nativeBuild.DeepClone();
        output["name"] = name;
        if (!includeInventorySlots) output.Remove("inventory_slots");
        if (!includePassives) output.Remove("passives");
        if (!includeSkills) output.Remove("skills");
        return output.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Encodes the specified build.
    /// </summary>
    /// <param name="build">The build.</param>
    /// <returns>The Path of Building code.</returns>
    public string Encode(string build)
    {
        using var output = new MemoryStream();
        using (var compressor = new ZLibStream(output, CompressionMode.Compress, leaveOpen: true))
        {
            compressor.Write(Encoding.UTF8.GetBytes(build));
        }

        return Convert.ToBase64String(output.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static bool TryGetAttributeTotal(List<XElement> stats, string name, out int total)
    {
        var stat = stats.FirstOrDefault(element => (string)element.Attribute("stat") == name);
        return int.TryParse((string)stat?.Attribute("value"), out total) && total >= 0;
    }

    private static int EstimateRequiredLevel(XElement spec)
    {
        var nodes = spec?.Attribute("nodes")?.Value;
        if (string.IsNullOrWhiteSpace(nodes))
        {
            return 1;
        }

        var allocated = nodes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
        int questPoints;
        if (PoeApplicationContext.Poe2)
        {
            const int totalQuestPoints = 24;
            const int campaignEndPoints = 88;
            questPoints = allocated >= campaignEndPoints
                ? totalQuestPoints
                : (int)Math.Round((double)allocated * totalQuestPoints / campaignEndPoints, MidpointRounding.AwayFromZero);
        }
        else
        {
            questPoints = 22;
        }

        return Math.Clamp(allocated - questPoints + 1, 1, 100);
    }

    private static int GetActiveSpecIndex(XElement treeElement, int specCount)
    {
        if (specCount == 0)
        {
            return 0;
        }

        var activeSpec = treeElement.Attribute("activeSpec")?.Value;
        return activeSpec != null && int.TryParse(activeSpec, out var specIndex) && specIndex > 0 && specIndex <= specCount
            ? specIndex
            : 1;
    }

    private static double GetDoubleValue(XAttribute attribute)
    {
        if (attribute != null)
        {
            var attributeValue = attribute.Value;
            if (double.TryParse(attributeValue, out var result))
            {
                return result;
            }
        }

        return 0;
    }

    /// <summary>
    /// Gets the XML.
    /// </summary>
    /// <param name="build">The build.</param>
    /// <returns>System.String.</returns>
    private static string GetXml(string build)
    {
        if (IsValidXml(build))
        {
            return build;
        }

        try
        {
            var compressed = Base64UrlDecode(build);

            using var input = new MemoryStream(compressed);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);

            return Encoding.UTF8.GetString(output.ToArray());
        }
        catch
        {
            return string.Empty;
        }
    }

    private static byte[] Base64UrlDecode(string s)
    {
        s = s.Trim();

        // handle URL-safe base64 (sometimes present)
        s = s.Replace('-', '+').Replace('_', '/');

        // padding
        switch (s.Length % 4)
        {
            case 2: s += "=="; break;
            case 3: s += "="; break;
        }

        return Convert.FromBase64String(s);
    }

    /// <summary>
    /// Determines whether [is valid XML].
    /// </summary>
    /// <param name="xml">The XML.</param>
    /// <returns>
    ///   <c>true</c> if [is valid XML] [the specified XML]; otherwise, <c>false</c>.
    /// </returns>
    private static bool IsValidXml(string xml)
    {
        try
        {
            XDocument.Parse(xml);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Converts a Path of Building XML string to the official PoE2 Build Planner JSON format.
    /// </summary>
    /// <param name="pobXmlOrCode">The PoB XML content or encoded build code.</param>
    /// <param name="buildName">The name for the build.</param>
    /// <returns>The JSON string in the official .build format.</returns>
    internal string ConvertToOfficialBuild(
        string pobXmlOrCode,
        string buildName = "Imported Build",
        bool includeInventorySlots = true,
        bool includePassives = true,
        bool includeSkills = true,
        int? specIndex = null)
    {
        var xml = GetXml(pobXmlOrCode);
        if (string.IsNullOrEmpty(xml))
        {
            return null;
        }

        var document = XDocument.Parse(xml);
        var officialBuild = new OfficialBuild
        {
            Name = buildName,
        };

        // Ascendancy
        var buildElement = document.Root.Element("Build");
        if (buildElement != null)
        {
            var ascendancy = buildElement.Attribute("ascendClassName")?.Value;
            if (!string.IsNullOrEmpty(ascendancy) && ascendancy != "None")
            {
                officialBuild.Ascendancy = MapAscendancy(ascendancy);
            }

            // Description from notes
            var notesElement = document.Root.Element("Notes");
            if (notesElement != null)
            {
                var notes = notesElement.Value.Trim();
                if (!string.IsNullOrEmpty(notes))
                {
                    officialBuild.Description = notes;
                }
            }
        }

        // Passives
        if (includePassives)
        {
            var treeElement = document.Root.Element("Tree");
            if (treeElement != null)
            {
                var specs = treeElement.Elements("Spec").ToList();
                var index = specIndex is int selected && selected > 0 && selected <= specs.Count
                    ? selected
                    : GetActiveSpecIndex(treeElement, specs.Count);
                var spec = index > 0 ? specs[index - 1] : null;

                if (spec != null)
                {
                    officialBuild.Passives = ConvertPassives(spec);
                }
            }
        }

        // Skills
        if (includeSkills)
        {
            var skillsElement = document.Root.Element("Skills");
            if (skillsElement != null)
            {
                officialBuild.Skills = ConvertSkills(skillsElement);
            }
        }

        // Inventory slots
        if (includeInventorySlots)
        {
            var itemsElement = document.Root.Element("Items");
            if (itemsElement != null)
            {
                officialBuild.InventorySlots = ConvertItems(itemsElement);
            }
        }

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        };

        return JsonSerializer.Serialize(officialBuild, options);
    }

    private async Task<Dictionary<string, string>> LoadNodeIdMapAsync()
    {
        var map = new Dictionary<string, string>();
        string json;
        try
        {
            json = await Client.GetStringAsync(SkillTreeDataUrl);
        }
        catch
        {
            return map;
        }

        if (string.IsNullOrEmpty(json))
        {
            return map;
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return map;
        }

        using var _ = document;
        if (!document.RootElement.TryGetProperty("nodes", out var nodes))
        {
            return map;
        }

        foreach (var node in nodes.EnumerateObject())
        {
            if (node.Value.ValueKind == JsonValueKind.Object
                && node.Value.TryGetProperty("id", out var id)
                && id.ValueKind == JsonValueKind.String)
            {
                map[node.Name] = id.GetString();
            }
        }

        return map;
    }

    private List<OfficialBuildPassive> ConvertPassives(XElement spec)
    {
        var passives = new List<OfficialBuildPassive>();
        var nodesAttr = spec.Attribute("nodes");
        if (nodesAttr == null)
        {
            return passives;
        }

        var allNodes = nodesAttr.Value.Split(',', StringSplitOptions.RemoveEmptyEntries);

        // Weapon set specific nodes
        var weaponSet1Nodes = new HashSet<string>(
            spec.Element("WeaponSet1")?.Attribute("nodes")?.Value.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? []);
        var weaponSet2Nodes = new HashSet<string>(
            spec.Element("WeaponSet2")?.Attribute("nodes")?.Value.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? []);

        foreach (var nodeId in allNodes)
        {
            var trimmed = nodeId.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            var passive = new OfficialBuildPassive
            {
                Id = _nodeIdMap.TryGetValue(trimmed, out var mappedId) ? mappedId : trimmed,
            };

            if (weaponSet1Nodes.Contains(trimmed))
            {
                passive.WeaponSet = 1;
            }
            else if (weaponSet2Nodes.Contains(trimmed))
            {
                passive.WeaponSet = 2;
            }

            passives.Add(passive);
        }

        return passives;
    }

    private static List<OfficialBuildSkill> ConvertSkills(XElement skillsElement)
    {
        var skills = new List<OfficialBuildSkill>();

        var activeSkillSet = skillsElement.Attribute("activeSkillSet")?.Value;
        var skillSets = skillsElement.Elements("SkillSet").ToList();
        var skillSet = activeSkillSet != null && int.TryParse(activeSkillSet, out var setIndex) && setIndex > 0 && setIndex <= skillSets.Count
            ? skillSets[setIndex - 1]
            : skillSets.FirstOrDefault();

        var skillElements = skillSet?.Elements("Skill") ?? skillsElement.Elements("Skill");

        foreach (var skillElement in skillElements)
        {
            if (skillElement.Attribute("enabled")?.Value == "false")
            {
                continue;
            }

            var gems = skillElement.Elements("Gem").ToList();
            if (gems.Count == 0)
            {
                continue;
            }

            // Find the active skill gem (first non-support gem)
            var activeGem = gems.FirstOrDefault(g =>
            {
                var skillId = g.Attribute("skillId")?.Value;
                return skillId != null && !skillId.Contains("Support");
            });

            if (activeGem == null)
            {
                continue;
            }

            var gemId = activeGem.Attribute("gemId")?.Value;
            if (string.IsNullOrEmpty(gemId))
            {
                continue;
            }

            var officialSkill = new OfficialBuildSkill
            {
                Id = gemId,
            };

            // Support gems
            var supports = new List<OfficialBuildSupport>();
            foreach (var gem in gems)
            {
                if (gem == activeGem)
                {
                    continue;
                }

                var supportGemId = gem.Attribute("gemId")?.Value;
                if (string.IsNullOrEmpty(supportGemId))
                {
                    continue;
                }

                supports.Add(new OfficialBuildSupport
                {
                    Id = supportGemId,
                });
            }

            AddEarlierSupportTiers(supports);

            if (supports.Count > 0)
            {
                officialSkill.SupportSkills = supports;
            }

            skills.Add(officialSkill);
        }

        return skills;
    }

    private static readonly (string Suffix, int Tier)[] TierSuffixes =
    {
        ("Three", 3),
        ("III", 3),
        ("Two", 2),
        ("II", 2),
    };

    private static void AddEarlierSupportTiers(List<OfficialBuildSupport> supports)
    {
        var existing = new HashSet<string>(supports.Select(s => s.Id));
        var toAdd = new List<OfficialBuildSupport>();

        foreach (var support in supports)
        {
            foreach (var (suffix, tier) in TierSuffixes)
            {
                if (!support.Id.EndsWith(suffix, StringComparison.Ordinal))
                {
                    continue;
                }

                var baseId = support.Id.Substring(0, support.Id.Length - suffix.Length);
                var roman = suffix.Contains('I');
                var earlier = new List<string> { baseId };
                if (tier == 3)
                {
                    earlier.Add(baseId + (roman ? "II" : "Two"));
                }

                foreach (var id in earlier)
                {
                    if (existing.Add(id))
                    {
                        toAdd.Add(new OfficialBuildSupport { Id = id });
                    }
                }

                break;
            }
        }

        supports.AddRange(toAdd);
    }

    private static List<OfficialBuildItem> ConvertItems(XElement itemsElement)
    {
        var items = new List<OfficialBuildItem>();

        // Map PoB
        var slotMapping = new Dictionary<string, string>
        {
            ["Weapon 1"] = "Weapon1",
            ["Weapon 2"] = "Weapon2",
            ["Body Armour"] = "BodyArmour1",
            ["Boots"] = "Boots1",
            ["Helmet"] = "Helm1",
            ["Gloves"] = "Gloves1",
            ["Belt"] = "Belt1",
            ["Ring 1"] = "Ring1",
            ["Ring 2"] = "Ring2",
            ["Amulet"] = "Amulet1",
        };

        // Build item lookup by id
        var itemLookup = new Dictionary<string, XElement>();
        foreach (var itemElement in itemsElement.Elements("Item"))
        {
            var id = itemElement.Attribute("id")?.Value;
            if (id != null)
            {
                itemLookup[id] = itemElement;
            }
        }

        // Find the active item set
        var activeItemSet = itemsElement.Attribute("activeItemSet")?.Value;
        var itemSets = itemsElement.Elements("ItemSet").ToList();
        var itemSet = activeItemSet != null && int.TryParse(activeItemSet, out var setIdx) && setIdx > 0 && setIdx <= itemSets.Count
            ? itemSets[setIdx - 1]
            : itemSets.FirstOrDefault();

        if (itemSet == null)
        {
            return items;
        }

        foreach (var slot in itemSet.Elements("Slot"))
        {
            var slotName = slot.Attribute("name")?.Value;
            var itemId = slot.Attribute("itemId")?.Value;

            if (slotName == null || itemId == null || itemId == "0")
            {
                continue;
            }

            if (!slotMapping.TryGetValue(slotName, out var inventoryId))
            {
                continue;
            }

            // Only include unique items
            if (!itemLookup.TryGetValue(itemId, out var itemData))
            {
                continue;
            }

            var lines = itemData.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var rarityLine = lines.FirstOrDefault(l => l.Trim().StartsWith("Rarity:"));
            if (rarityLine == null || !rarityLine.Contains("UNIQUE"))
            {
                continue;
            }

            var rarityIndex = Array.IndexOf(lines, rarityLine);
            if (rarityIndex < 0 || rarityIndex + 1 >= lines.Length)
            {
                continue;
            }

            var uniqueName = lines[rarityIndex + 1].Trim();

            items.Add(new OfficialBuildItem
            {
                InventoryId = inventoryId,
                SlotX = 0,
                SlotY = 0,
                UniqueName = uniqueName,
            });
        }

        return items;
    }

    private static string MapAscendancy(string ascendancy)
    {
        // The official format uses internal IDs like "Ranger3" for Pathfinder
        // PoB stores ascendancyInternalId in the Spec element, fall back to className + ascendancy
        var mapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Deadeye"] = "Ranger1",
            ["Warden"] = "Ranger2",
            ["Pathfinder"] = "Ranger3",
            ["Gladiator"] = "Warrior1",
            ["Titan"] = "Warrior2",
            ["Warbringer"] = "Warrior3",
            ["Chronomancer"] = "Sorceress1",
            ["Stormweaver"] = "Sorceress2",
            ["Infernalist"] = "Witch1",
            ["Blood Mage"] = "Witch2",
            ["Invoker"] = "Monk1",
            ["Acolyte of Chayula"] = "Monk2",
            ["Martial Artist"] = "Monk3",
            ["Assassin"] = "Shadow1",
            ["Infiltrator"] = "Shadow2",
            ["Master at Arms"] = "Duelist1",
            ["Knight"] = "Duelist2",
            ["Witchhunter"] = "Mercenary1",
            ["Gemling Legionnaire"] = "Mercenary2",
            ["Tactician"] = "Mercenary3",
            ["Oracle"] = "Druid1",
            ["Shaman"] = "Druid2",
            ["Amazon"] = "Huntress1",
            ["Ritualist"] = "Huntress2",
            ["Spirit Walker"] = "Huntress3",
            ["Smith of Kitava"] = "Warrior4",
            ["Lich"] = "Witch3",
            ["Abyssal Lich"] = "Witch3b",
            ["Disciple of Varashta"] = "Sorceress3",
        };

        if (mapping.TryGetValue(ascendancy, out var mapped))
        {
            return mapped;
        }

        // Fallback: return as-is
        return ascendancy;
    }

    #endregion

    #region Properties

    /// <summary>
    /// Gets a value indicating whether this instance is initialize.
    /// </summary>
    public bool IsInitialize { get; private set; }

    #endregion
}
