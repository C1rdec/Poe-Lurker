namespace PoeLurker.Core.Services;

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PoeLurker.Core.Models;
using static MaxrollService;

internal sealed class MaxrollBuildConverter(JsonNode metadata, JsonNode tree, JsonNode uniques, JsonNode items)
{
    private readonly Lazy<Dictionary<string, string>> _statLabels = new(() => ReadStatLabels(metadata));
    private static readonly Dictionary<string, (string InventoryId, uint X)> Slots = new()
    {
        ["Weapon"] = ("Weapon1", 0), ["Offhand"] = ("Offhand1", 0),
        ["Weapon2"] = ("Weapon2", 0), ["Offhand2"] = ("Offhand2", 0),
        ["Weapon3"] = ("Weapon3", 0), ["Offhand3"] = ("Offhand3", 0),
        ["Helm"] = ("Helm1", 0), ["BodyArmour"] = ("BodyArmour1", 0),
        ["Gloves"] = ("Gloves1", 0), ["Boots"] = ("Boots1", 0),
        ["Belt"] = ("Belt1", 0), ["Amulet"] = ("Amulet1", 0),
        ["Ring"] = ("Ring1", 0), ["Ring2"] = ("Ring2", 0), ["Ring3"] = ("Ring3", 1),
        ["Flask1"] = ("Flask1", 0), ["Flask2"] = ("Flask1", 1),
        ["Charm1"] = ("Trinket1", 2), ["Charm2"] = ("Trinket1", 3), ["Charm3"] = ("Trinket1", 4),
    };

    public IEnumerable<ImportedGuideVariant> Convert(JsonNode profile, string id, string name, bool legacy)
    {
        var equipment = Array(profile["equipment"]?["variants"]);
        var skills = Array(profile["skills"]?["steps"]);
        var passives = Array(profile["passives"]?["variants"]);
        if (legacy)
        {
            // Older planners stored independently named gear, skill and tree sets in one profile.
            // Preserve the published progression order and reuse the last available set of each kind.
            var count = Math.Max(equipment.Count, Math.Max(skills.Count, passives.Count));
            for (var i = 0; i < count; i++)
            {
                var gear = At(equipment, i);
                var skill = At(skills, i);
                var passive = At(passives, i);
                var label = skills.Count == count ? Text(skill?["name"]) : Text(passive?["name"]) ?? Text(gear?["name"]);
                label ??= name;
                var stageId = Text(gear?["id"]) ?? Text(gear?["name"]) ?? string.Empty;
                yield return ConvertVariant(profile, $"{id}:{stageId}:{Text(passive?["name"])}:{Text(skill?["name"])}", label.Trim(), Single(gear), Single(skill), Single(passive));
            }

            yield break;
        }

        yield return ConvertVariant(profile, id, name, Stages(equipment), Stages(skills), Stages(passives));
    }

    private ImportedGuideVariant ConvertVariant(JsonNode profile, string id, string name,
        IReadOnlyList<Stage> equipment, IReadOnlyList<Stage> skills, IReadOnlyList<Stage> passives)
    {
        var ascendancy = Text(profile["ascendancy"]);
        var character = metadata["characters"]?[Text(profile["class"]) ?? string.Empty];
        var variant = new ImportedGuideVariant
        {
            Id = id,
            Name = name,
            ClassName = Text(character?["name"]),
            Ascendancy = ResolveAscendancyName(ascendancy, Text(character?["ascendancies"]?[ascendancy ?? string.Empty]?["name"])),
        };
        var native = new OfficialBuild
        {
            Name = name,
            Ascendancy = ascendancy,
            Passives = [],
            Skills = [],
            InventorySlots = [],
        };

        foreach (var stage in passives)
        {
            var nodes = ConvertPassives(stage, variant, stage == passives[^1]);
            native.Passives.AddRange(nodes);
        }
        foreach (var stage in skills)
        {
            native.Skills.AddRange(ConvertSkills(stage, variant, stage == skills[^1]));
        }
        foreach (var stage in equipment)
        {
            native.InventorySlots.AddRange(ConvertItems(stage, variant, stage == equipment[^1]));
        }

        // A passive that remains allocated into the next stage should keep its original start level.
        native.Passives = MergePassives(native.Passives);
        if (native.Passives.Count + native.Skills.Count + native.InventorySlots.Count > 0)
        {
            variant.NativeBuild = JsonSerializer.SerializeToNode(native).AsObject();
            RemoveLevelIntervals(variant.NativeBuild);
        }

        return variant;
    }

    internal static string ResolveAscendancyName(string id, string name)
    {
        if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith("[DNT-UNUSED]", StringComparison.OrdinalIgnoreCase))
        {
            return name;
        }

        // Maxroll's raw 1.0 data still contains placeholder names for these official ascendancies.
        return id switch
        {
            "Shadow1" => "Assassin",
            "Shadow2" => "Infiltrator",
            "Duelist1" => "Master at Arms",
            "Duelist2" => "Knight",
            _ => null,
        };
    }

    private List<OfficialBuildPassive> ConvertPassives(Stage stage, ImportedGuideVariant variant, bool finalStage)
    {
        var allocated = new Dictionary<int, uint?>();
        foreach (var step in Array(stage.Data["history"]))
        {
            if (step is JsonValue || step is JsonObject entry && entry.ContainsKey("id"))
            {
                AddNode(allocated, step);
                continue;
            }
            foreach (var removed in Array(step?["remove"])) allocated.Remove(Number(removed));
            foreach (var added in Array(step?["add"])) AddNode(allocated, added);
        }

        var result = new List<OfficialBuildPassive>();
        var attributes = stage.Data["attributes"] as JsonObject;
        var nodes = tree["passive_tree"]?["nodes"] ?? throw new InvalidDataException("Maxroll returned no passive tree nodes.");
        foreach (var (nodeId, weaponSet) in allocated)
        {
            var key = nodeId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var node = nodes[key];
            var skillId = Text(node?["skill_id"]) ?? Text(node?["ref_id"]);
            if (string.IsNullOrWhiteSpace(skillId)) continue;

            var passive = new OfficialBuildPassive { Id = skillId, WeaponSet = weaponSet, LevelInterval = stage.Interval };
            var passiveSkill = tree["passive_skills"]?[skillId];
            var attributeType = Text(passiveSkill?["variant_type"]);
            if (attributeType != null && attributes?[key] is JsonValue attributeValue
                && attributeValue.TryGetValue<int>(out var index))
            {
                var choices = Array(tree["passive_variants"]?[attributeType]?["skills"]);
                if (index >= 0 && index < choices.Count)
                {
                    var choice = Text(choices[index]);
                    var choiceName = Text(tree["passive_skills"]?[choice ?? string.Empty]?["name"]);
                    if (choiceName != null) passive.AdditionalText = $"{choiceName} is recommended";
                    if (finalStage && attributeType == "GenericAttribute")
                    {
                        var attribute = choice switch
                        {
                            "generic_attribute_strength" => "Str",
                            "generic_attribute_dexterity" => "Dex",
                            "generic_attribute_intelligence_" => "Int",
                            _ => null,
                        };
                        if (attribute != null) variant.AttributeNodes.Add(attribute);
                    }
                }
            }
            result.Add(passive);
        }

        if (finalStage) variant.AllocatedPassiveCount = result.Count;
        return result;
    }

    private static void AddNode(Dictionary<int, uint?> allocated, JsonNode node)
    {
        var id = node is JsonObject ? Number(node["id"]) : Number(node);
        if (id <= 0) return;
        var set = node is JsonObject ? Number(node["set"]) : 0;
        allocated[id] = set is >= 1 and <= 3 ? (uint)set : null;
    }

    private static List<OfficialBuildPassive> MergePassives(List<OfficialBuildPassive> passives)
    {
        var result = new List<OfficialBuildPassive>();
        foreach (var group in passives.GroupBy(node => (node.Id, node.WeaponSet, node.AdditionalText)))
        {
            OfficialBuildPassive previous = null;
            foreach (var node in group.OrderBy(node => node.LevelInterval?[0] ?? 0))
            {
                if (previous?.LevelInterval is { } previousInterval && node.LevelInterval is { } interval
                    && interval[0] <= previousInterval[1] + 1)
                {
                    previous.LevelInterval = [previousInterval[0], Math.Max(previousInterval[1], interval[1])];
                }
                else
                {
                    result.Add(node);
                    previous = node;
                }
            }
        }
        return result.OrderBy(node => node.LevelInterval?[0] ?? 0).ToList();
    }

    private IEnumerable<OfficialBuildSkill> ConvertSkills(Stage stage, ImportedGuideVariant variant, bool finalStage)
    {
        var str = 0;
        var dex = 0;
        var intelligence = 0;
        foreach (var group in Array(stage.Data["skills"]))
        {
            var gems = Array(group?["gems"]).Where(gem => Text(gem?["id"]) != null).ToArray();
            var active = gems.FirstOrDefault(gem => !IsSupport(gem));
            if (active == null) continue;
            var activeId = Text(active["id"]);
            var interval = stage.ForLevel(Number(active["buildMetadata"]?["minLevel"]));
            if (interval == null) continue;
            var skill = new OfficialBuildSkill { Id = activeId, LevelInterval = interval, SupportSkills = [] };
            var supports = new List<GuideSupport>();
            foreach (var gem in gems.Where(gem => gem != active && IsSupport(gem)).DistinctBy(gem => Text(gem["id"])))
            {
                var supportId = Text(gem["id"]);
                var supportInterval = stage.ForLevel(Math.Max((int)interval[0], Number(gem["buildMetadata"]?["minLevel"])));
                if (supportInterval == null) continue;
                skill.SupportSkills.Add(new OfficialBuildSupport { Id = supportId, LevelInterval = supportInterval });
                supports.Add(new GuideSupport(GemName(supportId), supportId, GemIcon(supportId)));
            }

            if (finalStage)
            {
                variant.Skills.Add(new GuideSkill(GemName(activeId), activeId, Number(active["level"]), GemIcon(activeId), supports));
                foreach (var gem in gems)
                {
                    var requirements = metadata["items"]?[Text(gem["id"])]?["skill_gem"]?["requirements"];
                    str = Math.Max(str, Number(requirements?["str"]));
                    dex = Math.Max(dex, Number(requirements?["dex"]));
                    intelligence = Math.Max(intelligence, Number(requirements?["int"]));
                }
            }
            yield return skill;
        }
        if (finalStage) variant.GemRequirements = new GuideAttributes(str, dex, intelligence);
    }

    private bool IsSupport(JsonNode gem)
    {
        var id = Text(gem["id"]);
        var type = metadata["items"]?[id]?["skill_gem"]?["type"];
        return Number(type) == 1 || type == null && id.Contains("SupportGem", StringComparison.Ordinal);
    }

    private string GemName(string id) => Text(metadata["items"]?[id]?["name"])
        ?? System.Text.RegularExpressions.Regex.Replace(id.Split('/').Last().Replace("SupportGem", "").Replace("SkillGem", ""), "([a-z0-9])([A-Z])", "$1 $2");

    private string GemIcon(string id)
    {
        var icon = Text(metadata["items"]?[id]?["visual_identity"]?["dds_file"]);
        return icon == null ? null : $"https://assets-ng.maxroll.gg/poe2/icons/{icon}.webp";
    }

    private IEnumerable<OfficialBuildItem> ConvertItems(Stage stage, ImportedGuideVariant variant, bool finalStage)
    {
        var equipped = stage.Data["items"] as JsonObject;
        if (equipped == null) yield break;
        foreach (var (slot, position) in Slots)
        {
            var reference = equipped[slot];
            var item = reference is JsonObject ? reference : items?[Number(reference).ToString(System.Globalization.CultureInfo.InvariantCulture)];
            var baseId = Text(item?["base"]);
            if (baseId == null)
            {
                if (finalStage && slot == "Weapon" && (reference is JsonObject || Number(reference) > 0))
                {
                    variant.HasUnresolvedPrimaryWeapon = true;
                }

                continue;
            }
            var baseItem = metadata["items"]?[baseId];
            var baseName = Text(baseItem?["name"]);
            var classId = Text(baseItem?["item_class"]);
            var itemClass = Text(metadata["item_classes"]?[classId ?? string.Empty]?["name"]);
            var uniqueId = Text(item["unique"]);
            var uniqueName = uniqueId == null ? null : Text(uniques[uniqueId]?["name"]);
            if (uniqueName != null) variant.UniqueItems.Add(uniqueName);

            if (finalStage)
            {
                if (slot.StartsWith("Weapon", StringComparison.Ordinal) || slot.StartsWith("Offhand", StringComparison.Ordinal))
                {
                    itemClass ??= InferItemClassFromDirectory(baseId);
                    if (baseName != null || itemClass != null)
                    {
                        variant.Weapons.Add(new GuideItem(baseName ?? Text(item["name"]), itemClass, uniqueName != null));
                    }
                    else if (slot == "Weapon")
                    {
                        variant.HasUnresolvedPrimaryWeapon = true;
                    }
                }
                else if (baseName != null && slot is "Helm" or "BodyArmour" or "Gloves" or "Boots")
                {
                    variant.Armour.Add(new GuideItem(baseName, itemClass, uniqueName != null));
                }
            }

            if (baseName == null && uniqueName == null) continue;
            var priorities = Array(stage.Data["priority"]?[slot]);
            var description = GetItemDescription(baseName, priorities);
            yield return new OfficialBuildItem
            {
                InventoryId = position.InventoryId,
                SlotX = position.X,
                UniqueName = uniqueName,
                AdditionalText = uniqueName == null ? description : null,
                LevelInterval = stage.Interval,
            };
        }
    }

    private string InferItemClassFromDirectory(string baseId)
    {
        var separator = baseId.LastIndexOf('/');
        if (separator < 0 || metadata["items"] is not JsonObject itemMetadata)
        {
            return null;
        }

        // A newly added base may appear in a planner before Maxroll's item metadata includes it.
        // Use the class of sibling bases only when they all agree.
        var directory = baseId[..(separator + 1)];
        var classes = itemMetadata.Where(item => item.Key.LastIndexOf('/') == separator
                && item.Key.StartsWith(directory, StringComparison.Ordinal))
            .Select(item => Text(item.Value?["item_class"]))
            .Where(itemClass => !string.IsNullOrWhiteSpace(itemClass))
            .Distinct(StringComparer.Ordinal)
            .Take(2).ToArray();
        return classes.Length == 1 ? Text(metadata["item_classes"]?[classes[0]]?["name"]) : null;
    }

    private string GetItemDescription(string baseName, JsonArray priorities)
    {
        if (priorities.Count == 0) return baseName;
        var stats = priorities.Select(priority => Text(priority?["id"]))
            .Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().Select(GetStatLabel).ToArray();
        return stats.Length == 0 ? baseName : $"{baseName}\n\nStat Priority:\n{string.Join('\n', stats.Select((stat, index) => $"{index + 1}. {stat}"))}";
    }

    private string GetStatLabel(string id)
    {
        return _statLabels.Value.GetValueOrDefault(id) ?? id.Replace('_', ' ').Replace('-', ' ');
    }

    private static Dictionary<string, string> ReadStatLabels(JsonNode metadata)
    {
        var global = Array(metadata["translations"]).FirstOrDefault(group => Text(group?["name"]) == "global");
        var labels = new Dictionary<string, string>();
        foreach (var entry in Array(global?["data"]))
        {
            if (entry?["hidden"]?.GetValue<bool>() == true) continue;
            var label = Text(Array(entry?["English"]).FirstOrDefault()?["string"]);
            if (string.IsNullOrWhiteSpace(label)) continue;
            label = Regex.Replace(label, @"\{\d+\}", "#");
            label = Regex.Replace(label, @"\[(?:[^\]|]+\|)?([^\]]+)\]", "$1");
            foreach (var id in Array(entry?["ids"]).Select(Text).Where(id => id != null)) labels.TryAdd(id, label);
        }

        return labels;
    }

    private static JsonNode At(JsonArray values, int index) => values.Count == 0 ? null : values[Math.Min(index, values.Count - 1)];

    private static List<Stage> Single(JsonNode stage) => stage == null ? [] : [new(stage, 0, 100)];

    private static List<Stage> Stages(JsonArray values)
    {
        var ordered = values.Where(value => value != null).GroupBy(value => Math.Clamp(Number(value["buildMetadata"]?["minLevel"]), 0, 100))
            .OrderBy(group => group.Key).Select(group => (Start: group.Key, Data: group.Last())).ToArray();
        return ordered.Select((entry, index) => new Stage(entry.Data, entry.Start, index + 1 < ordered.Length ? ordered[index + 1].Start - 1 : 100)).ToList();
    }

    internal static void RemoveLevelIntervals(JsonObject build)
    {
        if (build == null) return;

        // Temporarily remove Maxroll's level restrictions from explicitly selected variants.
        // We may restore level intervals once progression within each variant is reliable.
        var skills = Array(build["skills"]).OfType<JsonObject>();
        var recommendations = Array(build["passives"]).OfType<JsonObject>()
            .Concat(skills)
            .Concat(skills.SelectMany(skill => Array(skill["support_skills"]).OfType<JsonObject>()))
            .Concat(Array(build["inventory_slots"]).OfType<JsonObject>());
        foreach (var recommendation in recommendations) recommendation.Remove("level_interval");
    }

    private sealed record Stage(JsonNode Data, int Start, int End)
    {
        public List<uint> Interval => [(uint)Start, (uint)End];
        public List<uint> ForLevel(int level) => Math.Max(Start, level) <= End ? [(uint)Math.Max(Start, level), (uint)End] : null;
    }
}
