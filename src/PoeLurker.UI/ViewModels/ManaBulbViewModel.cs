//-----------------------------------------------------------------------
// <copyright file="ManaBulbViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System;
using System.ComponentModel;
using Caliburn.Micro;
using PoeLurker.Core;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.UI.Models;
using PoeLurker.UI.Services;
using ProcessLurker;

/// <summary>
/// Represents the Manabulbviewmodel.
/// </summary>
public class ManaBulbViewModel : BulbViewModelBase, IHandle<ManaBulbMessage>
{
    #region Fields

    private readonly IEventAggregator _eventAggregator;
    private readonly ItemFilterService _itemFilterService;
    private GameSession _session;
    private System.Action _openAdvancedItemFilter;
    private bool _updateRequired;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ManaBulbViewModel" /> class.
    /// </summary>
    /// <param name="eventAggregator">The event aggregator.</param>
    /// <param name="dockingHelper">The docking helper.</param>
    /// <param name="clientLurker">The client lurker.</param>
    /// <param name="processLurker">The process lurker.</param>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="itemFilterService">The current game's item filter service.</param>
    public ManaBulbViewModel(
        IEventAggregator eventAggregator,
        DockingHelper dockingHelper,
        ClientLurker clientLurker,
        ProcessService processLurker,
        SettingsService settingsService,
        ItemFilterService itemFilterService)
        : base(dockingHelper, processLurker, settingsService, clientLurker)
    {
        _eventAggregator = eventAggregator;
        _eventAggregator.SubscribeOnPublishedThread(this);
        _itemFilterService = itemFilterService;
        _itemFilterService.BuildAttributeFilterChanged += ItemFilterService_BuildAttributeFilterChanged;
        PropertyChanged += ManaBulb_PropertyChanged;

        ClientLurker.LocationChanged += Lurker_LocationChanged;
        SettingsService.OnSave += SettingsService_OnSave;
    }

    #endregion

    #region Properties

    public bool ShowBuildAttributeStatus => PoeApplicationContext.Poe2
        && _session?.IsInHideoutOrTown == true
        && _itemFilterService.ItemFilterEnabled && _itemFilterService.HighlightBuildAttribute
        && _itemFilterService.HasAttributeSelection;

    public string BuildAttributeItemClass => _itemFilterService.BuildAttributeItemClass;

    public bool HasBuildAttributeItemClass => !string.IsNullOrWhiteSpace(BuildAttributeItemClass);

    public LeagueViewModel LeagueAction => ActionView as LeagueViewModel;

    /// <summary>
    /// Gets the default action.
    /// </summary>
    protected override Func<Task> DefaultAction
    {
        get
        {
            if (!SettingsService.DashboardEnabled)
            {
                return null;
            }

            return () => Task.CompletedTask;
        }
    }

    #endregion

    #region Methods

    internal void Initialize(GameSession session, System.Action openAdvancedItemFilter)
    {
        _session = session;
        _openAdvancedItemFilter = openAdvancedItemFilter;
        _session.HideoutOrTownChanged += Session_HideoutOrTownChanged;
        NotifyOfPropertyChange(nameof(ShowBuildAttributeStatus));
    }

    public void OpenAdvancedItemFilter()
    {
        if (ShowBuildAttributeStatus)
        {
            _openAdvancedItemFilter?.Invoke();
        }
    }

    private void ItemFilterService_BuildAttributeFilterChanged(object sender, EventArgs e)
    {
        NotifyOfPropertyChange(nameof(ShowBuildAttributeStatus));
        NotifyOfPropertyChange(nameof(BuildAttributeItemClass));
        NotifyOfPropertyChange(nameof(HasBuildAttributeItemClass));
    }

    private void Session_HideoutOrTownChanged(object sender, EventArgs e)
        => NotifyOfPropertyChange(nameof(ShowBuildAttributeStatus));

    private void ManaBulb_PropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ActionView))
        {
            NotifyOfPropertyChange(nameof(LeagueAction));
        }
    }

    /// <summary>
    /// Handles the message.
    /// </summary>
    /// <param name="message">The message.</param>
    public async Task HandleAsync(ManaBulbMessage message, CancellationToken token)
    {
        if (message.NeedToHide)
        {
            await HideView(8000);
        }

        if (_updateRequired && message.IsUpdate)
        {
            base.SetAction(message);
        }

        SetAction(message);

        if (message.IsUpdate)
        {
            _updateRequired = true;
        }
    }

    /// <summary>
    /// Sets the window position.
    /// </summary>
    /// <param name="windowInformation">The wndow information.</param>
    protected override void SetWindowPosition(PoeWindowInformation windowInformation)
    {
        var value = DefaultBulbHeight * windowInformation.Height / 1080;
        var margin = SettingsService.CentredUI ? windowInformation.FlaskBarWidth * 0.8 : 0;
        Execute.OnUIThread(() =>
        {
            View.Height = ApplyAbsoluteScalingY(value);
            View.Width = ApplyAbsoluteScalingX(value);
            View.Left = ApplyScalingX(windowInformation.Position.Right - value - margin);
            View.Top = ApplyScalingY(windowInformation.Position.Bottom - value);
        });
    }

    /// <summary>
    /// Called when deactivating.
    /// </summary>
    /// <param name="close">Inidicates whether this instance will be closed.</param>
    protected override Task OnDeactivateAsync(bool close, CancellationToken token)
    {
        if (close)
        {
            if (_session != null)
            {
                _session.HideoutOrTownChanged -= Session_HideoutOrTownChanged;
                _session = null;
            }

            _itemFilterService.BuildAttributeFilterChanged -= ItemFilterService_BuildAttributeFilterChanged;
            PropertyChanged -= ManaBulb_PropertyChanged;
            _openAdvancedItemFilter = null;
            ClientLurker.LocationChanged -= Lurker_LocationChanged;
            SettingsService.OnSave -= SettingsService_OnSave;
            _eventAggregator.Unsubscribe(this);
        }

        return base.OnDeactivateAsync(close, token);
    }

    /// <summary>
    /// Sets the action.
    /// </summary>
    /// <param name="message">The message.</param>
    protected override void SetAction(BulbMessage message)
    {
        if (_updateRequired)
        {
            return;
        }

        base.SetAction(message);
    }

    /// <summary>
    /// Handles the OnSave event of the SettingsService control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="EventArgs" /> instance containing the event data.</param>
    private void SettingsService_OnSave(object sender, EventArgs e)
    {
        SetDefaultAction();
    }

    /// <summary>
    /// Lurkers the remaining monsters.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The e.</param>
    private void Lurker_RemainingMonsters(object sender, PoeLurker.Patreon.Events.MonstersRemainEvent e)
    {
        SetAction(new ManaBulbMessage() { View = new RemainingMonsterViewModel(e), DisplayTime = TimeSpan.FromSeconds(3) });
    }

    /// <summary>
    /// Lurkers the location changed.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The e.</param>
    private void Lurker_LocationChanged(object sender, PoeLurker.Patreon.Events.LocationChangedEvent e)
    {
        if (e.Location.EndsWith("Hideout"))
        {
            if (!HasAction)
            {
                var message = new ManaBulbMessage()
                {
                    Action = DefaultAction,
                    View = new LeagueViewModel(_eventAggregator),
                };
                SetAction(message);
            }
        }
        else
        {
            if (IsDefaultAction)
            {
                SetAction(new ManaBulbMessage());
            }
        }
    }

    #endregion
}
