//-----------------------------------------------------------------------
// <copyright file="HotkeySettings.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Models;

using System.Text.Json.Serialization;
using Winook;

/// <summary>
/// Represents the key settings.
/// </summary>
public sealed class HotkeySettings
{
    private Hotkey _buildView;

    public HotkeySettings()
    {
        Main = new();
        Busy = new();
        Whisper = new();
        Dismiss = new();
        StillInterested = new();
        OpenWiki = new();
        JoinKingsmarch = new();
        JoinHideout = new();
        SearchItem = new();
        RemainingMonster = new();
        PoeTrade = new();
        ItemInspector = new();
    }

    #region Properties

    /// <summary>
    /// Gets or sets the toggle build.
    /// </summary>
    public KeyCode ToggleBuild { get; set; }

    internal bool HasBuildViewEntry { get; private set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Hotkey BuildView
    {
        get => _buildView;
        set
        {
            _buildView = value;
            HasBuildViewEntry = true;
        }
    }

    /// <summary>
    /// Gets or sets the main.
    /// </summary>
    public Hotkey Main { get; set; }

    /// <summary>
    /// Gets or sets the busy.
    /// </summary>
    public Hotkey Busy { get; set; }

    /// <summary>
    /// Gets or sets the whisper.
    /// </summary>
    public Hotkey Whisper { get; set; }

    /// <summary>
    /// Gets or sets the dismiss.
    /// </summary>
    public Hotkey Dismiss { get; set; }

    /// <summary>
    /// Gets or sets the still interested.
    /// </summary>
    public Hotkey StillInterested { get; set; }

    /// <summary>
    /// Gets or sets the open wiki.
    /// </summary>
    public Hotkey OpenWiki { get; set; }

    /// <summary>
    /// Gets or sets the join guild hideout.
    /// </summary>
    public Hotkey JoinKingsmarch { get; set; }

    /// <summary>
    /// Gets or sets the join guild hideout.
    /// </summary>
    public Hotkey JoinHideout { get; set; }

    /// <summary>
    /// Gets or sets the open wiki.
    /// </summary>
    public Hotkey SearchItem { get; set; }

    public Hotkey PoeTrade { get; set; }

    public Hotkey ItemInspector { get; set; }

    /// <summary>
    /// Gets or sets the open wiki.
    /// </summary>
    public Hotkey RemainingMonster { get; set; }

    #endregion

    public Hotkey FindConflict(Hotkey edited, KeyCode key, Modifiers modifier)
    {
        Hotkey[] actions = [BuildView, Main, Busy, Whisper, Dismiss, OpenWiki, JoinKingsmarch,
            JoinHideout, SearchItem, RemainingMonster, PoeTrade, ItemInspector];
        return Array.Find(actions, action => action != null && action != edited &&
            action.IsDefined() && action.KeyCode == key && action.Modifier == modifier);
    }

    internal HotkeySettings Copy() => new()
    {
        ToggleBuild = ToggleBuild,
        BuildView = CopyHotkey(BuildView),
        Main = CopyHotkey(Main),
        Busy = CopyHotkey(Busy),
        Whisper = CopyHotkey(Whisper),
        Dismiss = CopyHotkey(Dismiss),
        StillInterested = CopyHotkey(StillInterested),
        OpenWiki = CopyHotkey(OpenWiki),
        JoinKingsmarch = CopyHotkey(JoinKingsmarch),
        JoinHideout = CopyHotkey(JoinHideout),
        SearchItem = CopyHotkey(SearchItem),
        RemainingMonster = CopyHotkey(RemainingMonster),
        PoeTrade = CopyHotkey(PoeTrade),
        ItemInspector = CopyHotkey(ItemInspector),
    };

    private static Hotkey CopyHotkey(Hotkey hotkey) => new()
    {
        KeyCode = hotkey?.KeyCode ?? KeyCode.None,
        Modifier = hotkey?.Modifier ?? Modifiers.None,
    };
}
