namespace PoeLurker.UI.Services;

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;

internal sealed class ItemBaseTypes
{
    internal const string WandsAndStaves = "Wands & Staves";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters =
        {
            new JsonStringEnumConverter<WeaponHandedness>(allowIntegerValues: false),
            new JsonStringEnumConverter<ItemAttribute>(allowIntegerValues: false),
            new JsonStringEnumConverter<ItemElement>(allowIntegerValues: false),
        },
    };

    private readonly JsonElement _content;
    private readonly int[] _version;
    private readonly ImmutableArray<string> _weaponClasses;
    private readonly ImmutableArray<BaseType> _weapons;
    private readonly ImmutableArray<BaseType> _attributeBases;

    private ItemBaseTypes(ItemData data, int[] version, ImmutableArray<BaseType> bases, JsonElement content)
    {
        _content = content;
        GameVersion = data.GameVersion;
        _version = version;
        All = bases;
        BaseNames = bases.Select(item => item.Name).ToFrozenSet(StringComparer.Ordinal);
        ItemClasses = [.. data.ItemClasses];
        _weaponClasses = [.. data.WeaponClasses.Keys];
        WeaponClasses = [.. _weaponClasses.Select(GroupWeaponClass).Distinct().Order(StringComparer.Ordinal)];
        _weapons = [.. bases.Where(item => item.IsWeapon)];
        _attributeBases = [.. bases.Where(item => item.ItemClass is "Body Armours" or "Boots" or "Gloves" or "Helmets")];
    }

    internal string GameVersion { get; }
    internal string GamePatch => GameVersion.Split('.', 4) is { Length: 4 } parts
        ? string.Join(".", parts, 0, 3)
        : GameVersion;
    internal ImmutableArray<BaseType> All { get; }
    internal FrozenSet<string> BaseNames { get; }
    internal ImmutableArray<string> ItemClasses { get; }
    internal ImmutableArray<string> WeaponClasses { get; }

    internal string GetSelectedWeaponClass(Build build, string weaponClassOverride)
    {
        if (weaponClassOverride != null || build == null)
        {
            var weaponClass = GroupWeaponClass(weaponClassOverride);
            return WeaponClasses.Contains(weaponClass) ? weaponClass : null;
        }

        if (build.IsImportedGuide)
        {
            return GroupWeaponClass(build.ImportedGuide.InferWeaponClass(GetGuideVariantWeaponClass));
        }

        foreach (var (name, isMagic) in build.EquippedWeapons)
        {
            var weapon = FindWeaponBase(name, isMagic);
            if (weapon != null)
            {
                return GroupWeaponClass(weapon.ItemClass);
            }
        }

        return null;
    }

    private BaseType FindWeaponBase(string name, bool allowAffixes = false)
    {
        var weapon = _weapons.FirstOrDefault(item => item.Name == name);
        return weapon == null && allowAffixes
            ? _weapons.Where(item => $" {name} ".Contains($" {item.Name} ", StringComparison.Ordinal))
                .OrderByDescending(item => item.Name.Length).FirstOrDefault()
            : weapon;
    }

    internal string InferWeaponElement(Build build, string weaponClass)
    {
        if (!SupportsWeaponElement(weaponClass))
        {
            return null;
        }

        var weapons = build.IsImportedGuide
            ? build.ImportedGuide.GetWeaponVariant()?.Weapons.Select(item => FindWeaponBase(item.Name)) ?? []
            : build.EquippedWeapons.Select(item => FindWeaponBase(item.Name, item.IsMagic));
        var elements = weapons.Where(weapon => GroupWeaponClass(weapon?.ItemClass) == weaponClass)
            .SelectMany(weapon => weapon.Element).Distinct().Take(2).ToArray();
        return elements.Length == 1 ? elements[0].ToString() : null;
    }

    private string GetGuideVariantWeaponClass(ImportedGuideVariant variant)
    {
        foreach (var item in variant.Weapons)
        {
            var mapped = item.ItemClassSlug switch
            {
                "one-hand-sword" => "One Hand Swords",
                "two-hand-sword" => "Two Hand Swords",
                "one-hand-axe" => "One Hand Axes",
                "two-hand-axe" => "Two Hand Axes",
                "one-hand-mace" => "One Hand Maces",
                "two-hand-mace" => "Two Hand Maces",
                "bow" => "Bows",
                "crossbow" => "Crossbows",
                "dagger" => "Daggers",
                "claw" => "Claws",
                "flail" => "Flails",
                "quarterstaff" => "Quarterstaves",
                "sceptre" => "Sceptres",
                "spear" => "Spears",
                "staff" => "Staves",
                "talisman" => "Talismans",
                "trap" => "Traps",
                "wand" => "Wands",
                _ => null,
            };
            mapped ??= _weaponClasses.Contains(item.ItemClassSlug) ? item.ItemClassSlug : FindWeaponBase(item.Name)?.ItemClass;
            if (mapped != null && _weaponClasses.Contains(mapped))
            {
                return mapped;
            }
        }

        return null;
    }

    internal IReadOnlyList<string> InferGuideAttributes(Build build)
        => build.ImportedGuide?.InferAttributes(GetGuideArmourVotes) ?? [];

    private IReadOnlyDictionary<string, decimal> GetGuideArmourVotes(ImportedGuideVariant variant)
    {
        var votes = new Dictionary<string, decimal> { ["Str"] = 0, ["Dex"] = 0, ["Int"] = 0 };
        foreach (var item in variant.Armour)
        {
            var baseType = _attributeBases.FirstOrDefault(baseType => baseType.Name == item.Name);
            if (baseType == null || baseType.AttributeRequirements.Length != 1)
            {
                continue;
            }

            var matching = new[] { ItemAttribute.Str, ItemAttribute.Dex, ItemAttribute.Int }
                .Where(attribute => baseType.AttributeRequirements[0].HasFlag(attribute)).ToArray();
            foreach (var attribute in matching)
            {
                votes[attribute.ToString()] += 1m / matching.Length;
            }
        }

        return votes;
    }

    private static string GroupWeaponClass(string weaponClass) => weaponClass is "Wands" or "Staves" ? WandsAndStaves : weaponClass;

    internal static bool SupportsWeaponElement(string weaponClass) => weaponClass == WandsAndStaves;

    internal string GetWeaponRule(string weaponClass, string weaponElement)
    {
        var bases = _weapons.Where(item => GroupWeaponClass(item.ItemClass) == weaponClass);
        var supportsElement = SupportsWeaponElement(weaponClass);
        if (supportsElement
            && Enum.TryParse<ItemElement>(weaponElement, out var element) && Enum.IsDefined(element))
        {
            bases = bases.Where(item => item.Element.Contains(element));
        }

        return FilterText.GetWeaponRule(
            bases.Select(item => (item.Name, item.RequiredLevel)), hideOutdatedBases: !supportsElement);
    }

    internal string GetAttributeRule(IReadOnlyList<string> preferredAttributes)
    {
        if (preferredAttributes == null || preferredAttributes.Count == 0)
        {
            return null;
        }

        var dominantAttribute = Enum.Parse<ItemAttribute>(preferredAttributes[0]);
        var preferredCombination = Enum.Parse<ItemAttribute>(string.Join(", ", preferredAttributes));
        var matches = _attributeBases.Where(item => item.AttributeRequirements.Any(attributes =>
            attributes == dominantAttribute || attributes == preferredCombination));
        var names = QuoteNames(matches);
        if (names.Length == 0)
        {
            return null;
        }

        return $"Show\n    BaseType == {names}\n    Rarity >= Magic\n    Rarity < Unique\n    AreaLevel < {FilterText.CampaignEndAreaLevel}\n    SetBorderColor 80 235 210\n    Continue";
    }

    private static string QuoteNames(IEnumerable<BaseType> items) => string.Join(' ', items.Select(item => $"\"{item.Name}\""));

    internal bool HasSameContent(ItemBaseTypes other) => JsonElement.DeepEquals(_content, other._content);

    internal int CompareVersionTo(ItemBaseTypes other) => _version.AsSpan().SequenceCompareTo(other._version);

    internal static ItemBaseTypes LoadBundled()
    {
        using var stream = typeof(ItemBaseTypes).Assembly.GetManifestResourceStream("PoeLurker.UI.Assets.Filter.ItemData.json")
            ?? throw new FileNotFoundException("The bundled PoE 2 item catalog is missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    internal static ItemBaseTypes Parse(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var data = document.RootElement.Deserialize<ItemData>(JsonOptions);
        if (PoeGameVersion.ParseNumericComponents(data?.GameVersion) is not { } version
            || data.ItemClasses is not { Length: > 0 } || data.WeaponClasses is not { Count: > 0 }
            || data.BaseTypes is not { Length: > 0 })
        {
            throw new JsonException("The item catalog requires a numeric game version and populated collections.");
        }

        var classes = new HashSet<string>(StringComparer.Ordinal);
        if (data.ItemClasses.Any(name => string.IsNullOrWhiteSpace(name) || !classes.Add(name))
            || data.WeaponClasses.Any(weapon => !classes.Contains(weapon.Key)
                || weapon.Value is not (WeaponHandedness.OneHanded or WeaponHandedness.TwoHanded)))
        {
            throw new JsonException("The item catalog contains invalid item or weapon classes.");
        }

        const ItemAttribute allAttributes = ItemAttribute.Str | ItemAttribute.Dex | ItemAttribute.Int;
        var names = new HashSet<string>(StringComparer.Ordinal);
        var bases = ImmutableArray.CreateBuilder<BaseType>(data.BaseTypes.Length);
        foreach (var item in data.BaseTypes)
        {
            if (string.IsNullOrWhiteSpace(item?.Name) || !names.Add(item.Name))
            {
                throw new JsonException("The item catalog contains a blank or duplicate base type name.");
            }

            var handedness = item.ItemClass == null ? WeaponHandedness.None : data.WeaponClasses.GetValueOrDefault(item.ItemClass);
            if ((item.ItemClass != null && !classes.Contains(item.ItemClass))
                || (item.RequiredLevel.HasValue && (item.RequiredLevel < 1 || handedness == WeaponHandedness.None))
                || (item.AttributeRequirements != null && (item.AttributeRequirements.Length == 0
                    || item.AttributeRequirements.Any(attributes => (attributes & ~allAttributes) != 0))))
            {
                throw new JsonException($"Invalid equipment metadata for '{item.Name}'.");
            }

            bases.Add(new BaseType(item.Name, item.ItemClass, [.. item.AttributeRequirements ?? []], item.RequiredLevel, handedness,
                [.. item.Element ?? []]));
        }

        return new ItemBaseTypes(data, version, bases.MoveToImmutable(), document.RootElement.Clone());
    }

    private sealed record ItemData(string GameVersion, string[] ItemClasses, Dictionary<string, WeaponHandedness> WeaponClasses, BaseTypeData[] BaseTypes);

    private sealed record BaseTypeData(string Name, string ItemClass, ItemAttribute[] AttributeRequirements, int? RequiredLevel,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ItemElement[] Element);

    internal enum WeaponHandedness
    {
        None = 0,
        OneHanded = 1,
        TwoHanded = 2,
    }

    [Flags]
    internal enum ItemAttribute
    {
        None = 0,
        Str = 1,
        Dex = 2,
        Int = 4,
    }

    internal enum ItemElement
    {
        Fire,
        Cold,
        Lightning,
        Chaos,
    }

    internal sealed record BaseType(string Name, string ItemClass, ImmutableArray<ItemAttribute> AttributeRequirements,
        int? RequiredLevel, WeaponHandedness Handedness, ImmutableArray<ItemElement> Element)
    {
        internal bool IsWeapon => Handedness != WeaponHandedness.None;
    }
}
