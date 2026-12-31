//-----------------------------------------------------------------------
// <copyright file="SettingsService.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using System;
using PoeLurker.Core.Models;
using PoeLurker.Patreon.Models;

/// <summary>
/// The settings service.
/// </summary>
public class SettingsService
{
    #region Fields

    private readonly Settings _settings;
    private readonly Action _persist;
    private readonly object _saveLock = new();

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsService"/> class.
    /// </summary>
    public SettingsService()
    {
        var file = new SettingsFile();
        file.Initialize();
        _settings = file.Entity;
        _persist = () => file.Save();
        EnsureUserId();
    }

    internal SettingsService(Settings settings, Action persist)
    {
        _settings = settings;
        _persist = persist;
        EnsureUserId();
    }

    private static double ClampThreshold(double value, double defaultValue)
    {
        return double.IsNaN(value) ? defaultValue : Math.Clamp(value, 0.0, 1.0);
    }

    private void EnsureUserId()
    {

        if (string.IsNullOrEmpty(_settings.UserId))
        {
            _settings.UserId = Guid.NewGuid().ToString();
            Save();
        }
    }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when [on save].
    /// </summary>
    public event EventHandler OnSave;

    public event EventHandler MapEnabledChanged;

    public event EventHandler AffixLensEnabledChanged;

    public event EventHandler AffixLensStreamerModeChanged;

    #endregion

    #region Properties

    /// <summary>
    /// Gets the user identifier.
    /// </summary>
    public string UserId => _settings.UserId;

    /// <summary>
    /// Gets or sets the busy message.
    /// </summary>
    public string BusyMessage
    {
        get
        {
            return _settings.BusyMessage;
        }

        set
        {
            _settings.BusyMessage = value;
        }
    }

    /// <summary>
    /// Gets or sets the sold message.
    /// </summary>
    public string SoldMessage
    {
        get
        {
            return _settings.SoldMessage;
        }

        set
        {
            _settings.SoldMessage = value;
        }
    }

    /// <summary>
    /// Gets or sets the thank you message.
    /// </summary>
    public string ThankYouMessage
    {
        get
        {
            return _settings.ThankYouMessage;
        }

        set
        {
            _settings.ThankYouMessage = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [first launch].
    /// </summary>
    public bool FirstLaunch
    {
        get
        {
            return _settings.FirstLaunch;
        }

        set
        {
            _settings.FirstLaunch = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the welcome scrren needs to be shown.
    /// </summary>
    public bool ShowWelcome
    {
        get
        {
            return _settings.ShowWelcome;
        }

        set
        {
            _settings.ShowWelcome = value;
        }
    }

    /// <summary>
    /// Gets or sets the sill interested message.
    /// </summary>
    public string StillInterestedMessage
    {
        get
        {
            return _settings.StillInterestedMessage;
        }

        set
        {
            _settings.StillInterestedMessage = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [incoming trade enabled].
    /// </summary>
    public bool IncomingTradeEnabled
    {
        get
        {
            return _settings.IncomingTradeEnabled;
        }

        set
        {
            _settings.IncomingTradeEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [outgoing trade enabled].
    /// </summary>
    public bool OutgoingTradeEnabled
    {
        get
        {
            return _settings.OutgoingTradeEnabled;
        }

        set
        {
            _settings.OutgoingTradeEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [search enabled].
    /// </summary>
    public bool SearchEnabled
    {
        get
        {
            return _settings.SearchEnabled;
        }

        set
        {
            _settings.SearchEnabled = value;
        }
    }

    /// <summary>
    /// Gets the application-wide Map Lurker setting.
    /// </summary>
    public bool MapEnabled => _settings.MapEnabled;

    public void UpdateMapEnabled(bool enabled)
    {
        var previous = MapEnabled;
        if (previous == enabled)
        {
            return;
        }

        _settings.MapEnabled = enabled;
        try
        {
            Save(raiseEvent: false);
        }
        catch
        {
            _settings.MapEnabled = previous;
            throw;
        }

        MapEnabledChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool AffixLensEnabled
    {
        get => _settings.AffixLensEnabled;
        set
        {
            if (_settings.AffixLensEnabled == value)
            {
                return;
            }

            _settings.AffixLensEnabled = value;
            AffixLensEnabledChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool AffixLensStreamerMode
    {
        get => _settings.AffixLensStreamerMode;
        set
        {
            if (_settings.AffixLensStreamerMode == value)
            {
                return;
            }

            _settings.AffixLensStreamerMode = value;
            AffixLensStreamerModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ItemInspectionWindowBounds ItemInspectionWindowBounds
    {
        get => _settings.ItemInspectionWindowBounds;
        set
        {
            if (_settings.ItemInspectionWindowBounds == value)
            {
                return;
            }

            var previous = _settings.ItemInspectionWindowBounds;
            _settings.ItemInspectionWindowBounds = value;
            try
            {
                Save(raiseEvent: false);
            }
            catch
            {
                _settings.ItemInspectionWindowBounds = previous;
                throw;
            }
        }
    }

    public string ProtectedItemInspectionJoinCode
    {
        get => _settings.ProtectedItemInspectionJoinCode;
        set
        {
            lock (_saveLock)
            {
                var previous = _settings.ProtectedItemInspectionJoinCode;
                if (previous == value)
                {
                    return;
                }

                _settings.ProtectedItemInspectionJoinCode = value;
                try
                {
                    _persist();
                }
                catch
                {
                    _settings.ProtectedItemInspectionJoinCode = previous;
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [debug enabled].
    /// </summary>
    public bool DebugEnabled
    {
        get
        {
            return _settings.DebugEnabled;
        }

        set
        {
            _settings.DebugEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [alert enabled].
    /// </summary>
    public bool AlertEnabled
    {
        get
        {
            return _settings.AlertEnabled;
        }

        set
        {
            _settings.AlertEnabled = value;
        }
    }

    public bool PoeTrade
    {
        get
        {
            return _settings.PoeTrade;
        }

        set
        {
            _settings.PoeTrade = value;
        }
    }

    public bool CentredUI
    {
        get
        {
            return _settings.CentredUI;
        }

        set
        {
            _settings.CentredUI = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [alert enabled].
    /// </summary>
    public bool ItemAlertEnabled
    {
        get
        {
            return _settings.ItemAlertEnabled;
        }

        set
        {
            _settings.ItemAlertEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the item filter is enabled.
    /// </summary>
    public bool ItemFilterEnabled
    {
        get
        {
            return _settings.ItemFilterEnabled;
        }

        set
        {
            _settings.ItemFilterEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [join hideout enabled].
    /// </summary>
    public bool JoinHideoutEnabled
    {
        get
        {
            return _settings.JoinHideoutEnabled;
        }

        set
        {
            _settings.JoinHideoutEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [tool tip enabled].
    /// </summary>
    public bool ToolTipEnabled
    {
        get
        {
            return _settings.ToolTipEnabled;
        }

        set
        {
            _settings.ToolTipEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [clipboard enabled].
    /// </summary>
    public bool ClipboardEnabled
    {
        get
        {
            return _settings.ClipboardEnabled;
        }

        set
        {
            _settings.ClipboardEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [automatic kick enabled].
    /// </summary>
    public bool AutoKickEnabled
    {
        get
        {
            return _settings.AutoKickEnabled;
        }

        set
        {
            _settings.AutoKickEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [automatic whisper enabled].
    /// </summary>
    public bool AutoWhisperEnabled
    {
        get
        {
            return _settings.AutoWhisperEnabled;
        }

        set
        {
            _settings.AutoWhisperEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [dashboard enabled].
    /// </summary>
    public bool DashboardEnabled
    {
        get
        {
            return _settings.DashboardEnabled;
        }

        set
        {
            _settings.DashboardEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets the alert volume.
    /// </summary>
    public float AlertVolume
    {
        get
        {
            return _settings.AlertVolume;
        }

        set
        {
            _settings.AlertVolume = value;
        }
    }

    /// <summary>
    /// Gets or sets the alert volume.
    /// </summary>
    public float ItemAlertVolume
    {
        get
        {
            return _settings.ItemAlertVolume;
        }

        set
        {
            _settings.ItemAlertVolume = value;
        }
    }

    /// <summary>
    /// Gets or sets the item alert resistance threshold, clamped to 0.0-1.0.
    /// </summary>
    public double ItemAlertResistanceThreshold
    {
        get
        {
            return ClampThreshold(_settings.ItemAlertResistanceThreshold, ItemScoreOptions.DefaultResistanceThreshold);
        }

        set
        {
            _settings.ItemAlertResistanceThreshold = ClampThreshold(value, ItemScoreOptions.DefaultResistanceThreshold);
        }
    }

    /// <summary>
    /// Gets or sets the item alert life threshold, clamped to 0.0-1.0.
    /// </summary>
    public double ItemAlertLifeThreshold
    {
        get
        {
            return ClampThreshold(_settings.ItemAlertLifeThreshold, ItemScoreOptions.DefaultLifeThreshold);
        }

        set
        {
            _settings.ItemAlertLifeThreshold = ClampThreshold(value, ItemScoreOptions.DefaultLifeThreshold);
        }
    }

    /// <summary>
    /// Gets the item score options built from the item alert thresholds.
    /// </summary>
    public ItemScoreOptions ItemScoreOptions => new()
    {
        ResistanceThreshold = ItemAlertResistanceThreshold,
        LifeThreshold = ItemAlertLifeThreshold,
    };

    /// <summary>
    /// Gets or sets the join hideout volume.
    /// </summary>
    public float JoinHideoutVolume
    {
        get
        {
            return _settings.JoinHideoutVolume;
        }

        set
        {
            _settings.JoinHideoutVolume = value;
        }
    }

    /// <summary>
    /// Gets or sets the tool tip delay.
    /// </summary>
    public int ToolTipDelay
    {
        get
        {
            return _settings.ToolTipDelay;
        }

        set
        {
            _settings.ToolTipDelay = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [hide in background].
    /// </summary>
    public bool HideInBackground
    {
        get
        {
            return _settings.HideInBackground;
        }

        set
        {
            _settings.HideInBackground = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [delete item enabled].
    /// </summary>
    public bool DeleteItemEnabled
    {
        get
        {
            return _settings.DeleteItemEnabled;
        }

        set
        {
            _settings.DeleteItemEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the PoE 2 Divine ratio overlay is enabled.
    /// </summary>
    public bool DivineRatioEnabled
    {
        get => _settings.DivineRatioEnabled;
        set => _settings.DivineRatioEnabled = value;
    }

    public bool FactionWarEnabled
    {
        get => _settings.FactionWarEnabled;
        set => _settings.FactionWarEnabled = value;
    }

    public bool ShowBulbOverlaysInAllAreas
    {
        get => _settings.ShowBulbOverlaysInAllAreas;
        set => _settings.ShowBulbOverlaysInAllAreas = value;
    }

    /// <summary>
    /// Gets or sets the life foreground.
    /// </summary>
    public string LifeForeground
    {
        get
        {
            return _settings.LifeForeground;
        }

        set
        {
            _settings.LifeForeground = value;
        }
    }

    /// <summary>
    /// Gets or sets the tradebar scaling.
    /// </summary>
    public double TradebarScaling
    {
        get
        {
            return Math.Max(Settings.DefaultTradebarScaling, _settings.TradebarScaling);
        }

        set
        {
            _settings.TradebarScaling = Math.Max(Settings.DefaultTradebarScaling, value);
        }
    }

    /// <summary>
    /// Gets or sets the UI scaling relative to the default overlay size.
    /// </summary>
    public double UiScaling
    {
        get => TradebarScaling / Settings.DefaultTradebarScaling;
        set => TradebarScaling = value * Settings.DefaultTradebarScaling;
    }

    public bool ConnectedToPatreon
    {
        get
        {
            return _settings.ConnectedToPatreon;
        }

        set
        {
            _settings.ConnectedToPatreon = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [vulkan renderer].
    /// </summary>
    public bool VulkanRenderer
    {
        get
        {
            return _settings.VulkanRenderer;
        }

        set
        {
            _settings.VulkanRenderer = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [build helper].
    /// </summary>
    public bool BuildHelper
    {
        get
        {
            return _settings.BuildHelper;
        }

        set
        {
            _settings.BuildHelper = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [sold detection].
    /// </summary>
    public bool SoldDetection
    {
        get
        {
            return _settings.SoldDetection;
        }

        set
        {
            _settings.SoldDetection = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [show release note].
    /// </summary>
    public bool ShowReleaseNote
    {
        get
        {
            return _settings.ShowReleaseNote;
        }

        set
        {
            _settings.ShowReleaseNote = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [time line enabled].
    /// </summary>
    public bool TimelineEnabled
    {
        get
        {
            return _settings.TimelineEnabled;
        }

        set
        {
            _settings.TimelineEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [build automatic close].
    /// </summary>
    public bool BuildAutoClose
    {
        get
        {
            return _settings.BuildAutoClose;
        }

        set
        {
            _settings.BuildAutoClose = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [group by skill].
    /// </summary>
    public bool GroupBySkill
    {
        get
        {
            return _settings.GroupBySkill;
        }

        set
        {
            _settings.GroupBySkill = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [synchronize build].
    /// </summary>
    public bool SyncBuild
    {
        get
        {
            return _settings.SyncBuild;
        }

        set
        {
            _settings.SyncBuild = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [hideout enabled].
    /// </summary>
    public bool HideoutEnabled
    {
        get
        {
            return _settings.HideoutEnabled;
        }

        set
        {
            _settings.HideoutEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets whether the Build View overlay is enabled.
    /// </summary>
    public bool BuildViewEnabled
    {
        get => _settings.BuildViewEnabled;
        set => _settings.BuildViewEnabled = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether [hideout enabled].
    /// </summary>
    public bool KingsmarchEnabled
    {
        get
        {
            return _settings.KingsmarchEnabled;
        }

        set
        {
            _settings.KingsmarchEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating the recent league name.
    /// </summary>
    public string RecentLeagueName
    {
        get
        {
            return _settings.RecentLeagueName;
        }

        set
        {
            _settings.RecentLeagueName = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether we ignore already sold items.
    /// </summary>
    public bool IgnoreAlreadySold
    {
        get
        {
            return _settings.IgnoreAlreadySold;
        }

        set
        {
            _settings.IgnoreAlreadySold = value;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether we ignore already sold items.
    /// </summary>
    public double OutgoingDelayToClose
    {
        get
        {
            return _settings.OutgoingDelayToClose;
        }

        set
        {
            _settings.OutgoingDelayToClose = value;
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Saves this instance.
    /// </summary>
    /// <param name="raiseEvent">if set to <c>true</c> [raise event].</param>
    public void Save(bool raiseEvent = true)
    {
        lock (_saveLock)
        {
            _persist();
        }

        if (raiseEvent)
        {
            OnSave?.Invoke(this, EventArgs.Empty);
        }
    }

    #endregion
}
