//-----------------------------------------------------------------------
// <copyright file="StashTab.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Models;

using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Represent tree information.
/// </summary>
public class SkillTreeInformation
{
    /// <summary>
    /// Gets or Sets the one-based spec index in the Path of Building tree.
    /// </summary>
    public int Index { get; set; }

    /// <summary>
    /// Gets or Sets the url.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or Sets the version.
    /// </summary>
    public string Version { get; set; }

    /// <summary>
    /// Gets or Sets the title.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or Sets the estimated required character level.
    /// </summary>
    public int RequiredLevel { get; set; }

    /// <summary>
    /// Gets the most common attribute among allocated PoE 2 travel nodes with a saved choice.
    /// </summary>
    public string DominantTravelAttribute => TravelAttributes.FirstOrDefault();

    /// <summary>
    /// Gets the distinct attributes chosen on allocated PoE 2 travel nodes, most common first.
    /// </summary>
    public IReadOnlyList<string> TravelAttributes { get; internal set; } = [];

    /// <summary>
    /// Gets the display name.
    /// </summary>
    /// <returns>The display name.</returns>
    public string DisplayName => string.IsNullOrEmpty(Title) ? Version : Title;
}
