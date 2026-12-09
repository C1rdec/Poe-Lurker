//-----------------------------------------------------------------------
// <copyright file="HotkeyService.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using PoeLurker.Core.Models;
using Winook;

/// <summary>
/// Persists application-wide hotkeys and provides independent copies for editing and registration.
/// </summary>
public class HotkeyService
{
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private readonly object _saveLock = new();
    private readonly HotkeySettingsFile _file;
    private HotkeySettings _saved;

    public HotkeyService(SettingsService settings)
        : this(LoadFile(), settings.BuildHelper)
    {
    }

    internal HotkeyService(HotkeySettingsFile file, bool buildHelper)
    {
        _file = file;
        var settings = file.Entity;
        _saved = settings.Copy();
        if (settings.HasBuildViewEntry)
        {
            return;
        }

        var legacyKey = settings.ToggleBuild;
        if (buildHelper && Hotkey.GetAssignmentError(legacyKey, Modifiers.None) == null &&
            settings.FindConflict(null, legacyKey, Modifiers.None) == null)
        {
            _saved.BuildView.KeyCode = legacyKey;
        }

        try
        {
            _file.SaveSettings(_saved);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn(ex, "Could not save the Build View hotkey migration.");
        }
    }

    public event EventHandler Saved;

    public HotkeySettings CreateDraft() => Volatile.Read(ref _saved).Copy();

    internal Hotkey OpenWiki => Volatile.Read(ref _saved).OpenWiki;

    public void Save(HotkeySettings draft)
    {
        var updated = draft.Copy();
        lock (_saveLock)
        {
            _file.SaveSettings(updated);
            Volatile.Write(ref _saved, updated);
        }

        Saved?.Invoke(this, EventArgs.Empty);
    }

    private static HotkeySettingsFile LoadFile()
    {
        var file = new HotkeySettingsFile();
        file.Initialize();
        return file;
    }
}
