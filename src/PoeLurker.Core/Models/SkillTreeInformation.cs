//-----------------------------------------------------------------------
// <copyright file="StashTab.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Models;

/// <summary>
/// Represent tree information.
/// </summary>
public class SkillTreeInformation
{
    /// <summary>
    /// Gets or Sets the one-based spec index in the Path of Building tree.
    /// </summary>
    public int Index { get; set; }

    public string VariantId { get; set; }

    public bool IsAvailable { get; set; } = true;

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

    public bool HasRequiredLevel => RequiredLevel > 0;

    /// <summary>
    /// Gets the display name.
    /// </summary>
    /// <returns>The display name.</returns>
    public string DisplayName => (string.IsNullOrEmpty(Title) ? Version : Title) + (IsAvailable ? string.Empty : " (unavailable)");
}
