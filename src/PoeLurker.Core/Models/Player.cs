//-----------------------------------------------------------------------
// <copyright file="Player.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Models;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Represents a player.
/// </summary>
public sealed class Player
{
    public Player()
    {
        IgnoredMapMods = [];
        Levels = [];
    }

    #region Properties

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the build.
    /// </summary>
    public string BuildPath { get; set; }

    /// <summary>
    /// Gets or sets the selected skill tree index for the build (null uses the build's active tree).
    /// </summary>
    public int? SkillTreeIndex { get; set; }

    public string MobalyticsVariantId { get; set; }

    // Null follows the build's equipped weapon; an empty string explicitly disables weapon rules.
    public string BuildWeaponClass { get; set; }

    public string StandaloneWeaponClass { get; set; }

    // Null follows the build's inferred element; an empty string explicitly selects any element.
    public string BuildWeaponElement { get; set; }

    public string StandaloneWeaponElement { get; set; }

    public bool HighlightWeapon { get; set; }

    public bool HighlightValuableItems { get; set; }

    public bool HideLowValueUniques { get; set; }

    public bool FilterTablets { get; set; }

    public int? MinimumUniqueExaltedValue { get; set; }

    /// <summary>
    /// Gets or sets the selected base filter strictness.
    /// </summary>
    public string SelectedBaseFilter { get; set; }

    public bool HideExaltedOrbs { get; set; }

    public bool HideSupportGems { get; set; }

    public string SelectedFilterStyle { get; set; }

    /// <summary>
    /// Gets or sets the additional filter.
    /// </summary>
    public string AdditionalFilter { get; set; }

    public bool HighlightBuildAttribute { get; set; }


    // The first attribute is dominant; an optional second attribute forms a hybrid.
    public string[] StandaloneAttributes { get; set; }

    // Null follows the selected build's inferred attributes.
    public string[] BuildAttributeSelection { get; set; }

    /// <summary>
    /// Gets or sets the ignored map mods.
    /// </summary>
    public List<string> IgnoredMapMods { get; set; }

    public Dictionary<string, string> WaystoneIcons { get; set; } = [];

    /// <summary>
    /// Gets or sets the levels.
    /// </summary>
    public List<int> Levels { get; set; }

    /// <summary>
    /// Gets or sets the most recent level-up timestamp recorded in the game log.
    /// </summary>
    public DateTime? LastLevelUpAt { get; set; }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the current level.
    /// </summary>
    /// <returns>The current known level.</returns>
    public int GetCurrentLevel()
    {
        return Levels.FirstOrDefault();
    }

    /// <summary>
    /// Adds the level.
    /// </summary>
    /// <param name="level">The level.</param>
    /// <param name="date">The timestamp from the game log.</param>
    public void AddLevel(int level, DateTime date)
    {
        // The log watcher can deliver a batch of level-ups newest first.
        if (LastLevelUpAt > date || (LastLevelUpAt == date && GetCurrentLevel() > level))
        {
            Levels.Add(level);
            return;
        }

        Levels.Insert(0, level);
        LastLevelUpAt = date;
    }

    /// <summary>
    /// Sets the build.
    /// </summary>
    /// <param name="id">The identifier.</param>
    public void SetBuild(string buildPath)
    {
        BuildPath = buildPath;
    }

    #endregion
}
