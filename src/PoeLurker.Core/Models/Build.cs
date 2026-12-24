namespace PoeLurker.Core.Models;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Represents a build.
/// </summary>
public class Build
{
    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="Build"/> class.
    /// </summary>
    public Build()
    {
        Id = Guid.NewGuid();
        Skills = [];
        Items = [];
        SkillTrees = [];
    }

    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the name associated with the current instance.
    /// </summary>
    public string Name { get; set; }

    public string FilePath { get; set; }

    public ImportedGuide ImportedGuide { get; internal set; }

    public bool IsImportedGuide => ImportedGuide != null;

    public ImportedGuideVariant SelectedVariant => ImportedGuide?.Variants.FirstOrDefault(variant => variant.Id == SelectedSkillTree?.VariantId);

    public string SourceUrl => ImportedGuide?.SourceUrl;
    public string GameVersion => ImportedGuide?.GameVersion ?? ImportedGuide?.TitleVersion;

    public IReadOnlyList<string> InferredAttributes { get; set; } = [];

    /// <summary>
    /// List
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets the skills.
    /// </summary>
    public IList<Skill> Skills { get; private set; }

    /// <summary>
    /// Gets the items.
    /// </summary>
    public IList<UniqueItem> Items { get; private set; }

    /// <summary>
    /// Gets or sets the tree URL.
    /// </summary>
    public List<SkillTreeInformation> SkillTrees { get; set; }

    /// <summary>
    /// Gets or sets the selected skill tree.
    /// </summary>
    public SkillTreeInformation SelectedSkillTree { get; set; }

    /// <summary>
    /// Gets or sets the default skill tree (active tree detected from Path of Building).
    /// </summary>
    public SkillTreeInformation DefaultSkillTree { get; set; }

    public string SelectedWeaponClass { get; set; }

    public IReadOnlyList<(string Name, bool IsMagic)> EquippedWeapons { get; internal set; } = [];

    /// <summary>
    /// Gets or sets the value.
    /// </summary>
    public string Value { get; set; }

    /// <summary>
    /// Gets or sets the XML.
    /// </summary>
    public string Xml { get; set; }

    /// <summary>
    /// Gets or sets the class.
    /// </summary>
    /// <value>The class.</value>
    public string Class { get; set; }

    /// <summary>
    /// Gets or sets the ascendancy.
    /// </summary>
    /// <value>The ascendancy.</value>
    public string Ascendancy { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the build is for Path of Exile 2.
    /// </summary>
    public bool IsPoe2 { get; set; }

    /// <summary>
    /// Gets or sets the notes.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets the damage.
    /// </summary>
    public DamageValue Damage { get; set; }

    /// <summary>
    /// Gets the attribute totals calculated by Path of Building for the exported configuration.
    /// </summary>
    public (int Strength, int Dexterity, int Intelligence)? AttributeTotals { get; internal set; }

    /// <summary>
    /// Gets the attribute with the highest exported total.
    /// </summary>
    public string DominantAttribute => PreferredAttributes.FirstOrDefault();

    /// <summary>
    /// Gets the highest attribute and the runner-up if it reaches 75% of the highest total.
    /// </summary>
    public IReadOnlyList<string> PreferredAttributes
    {
        get
        {
            if (IsImportedGuide)
            {
                return InferredAttributes;
            }

            if (AttributeTotals is not { } totals)
            {
                return [];
            }

            (string Name, int Total)[] attributes =
                [("Str", totals.Strength), ("Dex", totals.Dexterity), ("Int", totals.Intelligence)];
            var highest = attributes.Max(attribute => attribute.Total);
            return attributes.Where(attribute => attribute.Total > 0 && attribute.Total >= highest * 0.75m)
                .OrderByDescending(attribute => attribute.Total)
                .Take(2)
                .Select(attribute => attribute.Name)
                .ToArray();
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds the skill.
    /// </summary>
    /// <param name="skill">The skill.</param>
    public void AddSkill(Skill skill)
    {
        Skills.Add(skill);
    }

    /// <summary>
    /// Adds the item.
    /// </summary>
    /// <param name="item">The item.</param>
    public void AddItem(UniqueItem item)
    {
        if (Items.Any(i => i.Name == item.Name))
        {
            return;
        }

        Items.Add(item);
    }

    #endregion
}
