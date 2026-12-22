//-----------------------------------------------------------------------
// <copyright file="PlayerViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;

/// <summary>
/// Represent a player.
/// </summary>
public class PlayerViewModel : Caliburn.Micro.PropertyChangedBase, IDisposable
{
    #region Fields

    private readonly PlayerService _service;
    private readonly BuildService _buildService;
    private const int PageSize = 5;
    private Player _activePlayer;
    private Player _selectedPlayer;
    private bool _selectionVisible;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PlayerViewModel"/> class.
    /// </summary>
    /// <param name="service">The service.</param>
    public PlayerViewModel(PlayerService service, BuildService buildService)
    {
        _service = service;
        _buildService = buildService;
        _activePlayer = service.ActivePlayer;
        Players = [];

        _service.PlayerChanged += Service_PlayerChanged;
        _service.PlayerListChanged += Service_PlayerListChanged;

        PropertyChanged += PlayerViewModel_PropertyChanged;
    }

    #endregion

    #region Properties

    /// <summary>
    /// Gets the ignored mad mods.
    /// </summary>
    public IEnumerable<string> IgnoredMadMods => _activePlayer == null ? Enumerable.Empty<string>() : _activePlayer.IgnoredMapMods ?? [];

    /// <summary>
    /// Gets the display name.
    /// </summary>
    public string DisplayName => _activePlayer == null ? "Detecting character..." : $"{Name} ({Level})";

    /// <summary>
    /// Gets a value indicating whether there is no active player.
    /// </summary>
    public bool HasNoPlayer => _activePlayer == null;

    /// <summary>
    /// Gets the character dropdown entries.
    /// </summary>
    public ObservableCollection<PlayerChoice> Players { get; }

    public bool HasMorePlayers => Players.Count < _service.Players.Count();

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name => _activePlayer?.Name;

    /// <summary>
    /// Gets the level.
    /// </summary>
    public int Level => _activePlayer == null ? 0 : _activePlayer.GetCurrentLevel();

    /// <summary>
    /// Gets or sets the selected player.
    /// </summary>
    public Player SelectedPlayer
    {
        get
        {
            return _selectedPlayer;
        }

        set
        {
            if (_selectedPlayer != value)
            {
                _selectedPlayer = value;
                NotifyOfPropertyChange();
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether [selection visible].
    /// </summary>
    public bool SelectionVisible
    {
        get
        {
            return _selectionVisible;
        }

        set
        {
            if (_selectionVisible != value)
            {
                _selectionVisible = value;
                if (value)
                {
                    RefreshPlayers(PageSize);
                }

                NotifyOfPropertyChange();
            }
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens the player selection.
    /// </summary>
    public void Dispose()
    {
        _service.PlayerChanged -= Service_PlayerChanged;
        _service.PlayerListChanged -= Service_PlayerListChanged;
        PropertyChanged -= PlayerViewModel_PropertyChanged;
    }

    public void ShowSelection()
    {
        SelectionVisible = true;
    }

    public void LoadMore()
    {
        AddPlayerChoices(Players.Count, PageSize);
    }

    /// <summary>
    /// Clears the selected player to wait for a new character.
    /// </summary>
    public void NewCharacter()
    {
        SelectionVisible = false;
        SelectedPlayer = null;
        _service.ClearPlayer();
    }

    /// <summary>
    /// Adds the ignored map mod.
    /// </summary>
    /// <param name="id">The identifier.</param>
    public void AddIgnoredMapMod(string id)
    {
        if (_activePlayer != null && _activePlayer.IgnoredMapMods != null && !_activePlayer.IgnoredMapMods.Contains(id))
        {
            _activePlayer.IgnoredMapMods.Add(id);
            _service.Save();
        }
    }

    /// <summary>
    /// Removes the ignored map mod.
    /// </summary>
    /// <param name="id">The identifier.</param>
    public void RemoveIgnoredMapMod(string id)
    {
        if (_activePlayer == null)
        {
            return;
        }

        _activePlayer.IgnoredMapMods?.Remove(id);
        _service.Save();
    }

    /// <summary>
    /// Handles the PropertyChanged event of the PlayerViewModel control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="System.ComponentModel.PropertyChangedEventArgs"/> instance containing the event data.</param>
    private void PlayerViewModel_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SelectedPlayer) && SelectedPlayer != null)
        {
            _service.ChangePlayer(SelectedPlayer);
        }
    }

    /// <summary>
    /// Services the player changed.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The e.</param>
    private void Service_PlayerChanged(object sender, Player e)
    {
        _activePlayer = e;
        NotifyOfPropertyChange(() => DisplayName);
        NotifyOfPropertyChange(() => HasNoPlayer);
    }

    /// <summary>
    /// Services the player list changed.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The e.</param>
    private void Service_PlayerListChanged(object sender, IEnumerable<Player> e)
    {
        Caliburn.Micro.Execute.OnUIThread(() =>
        {
            if (SelectionVisible)
            {
                RefreshPlayers(Math.Max(PageSize, Players.Count));
            }
        });
    }

    private void RefreshPlayers(int count)
    {
        SelectedPlayer = null;
        Players.Clear();
        AddPlayerChoices(0, count);
    }

    private void AddPlayerChoices(int skip, int count)
    {
        foreach (var player in _service.Players.OrderByDescending(player => player.LastLevelUpAt).Skip(skip).Take(count))
        {
            Build build = null;
            if (!string.IsNullOrEmpty(player.BuildPath))
            {
                try
                {
                    build = _buildService.Get(player.BuildPath);
                }
                catch (Exception ex)
                {
                    NLog.LogManager.GetCurrentClassLogger().Warn(ex, "Could not load the character's build.");
                }
            }

            Players.Add(new PlayerChoice(player, build));
        }

        NotifyOfPropertyChange(() => HasMorePlayers);
    }

    #endregion

    public sealed class PlayerChoice(Player player, Build build = null)
    {
        public Player Player { get; } = player;
        public Build Build { get; } = build;
        public bool HasAvatar => Converters.AscendancyImageConverter.HasAvatar(Build);

        public int? Level
        {
            get
            {
                var level = Player.GetCurrentLevel();
                return level > 0 ? level : null;
            }
        }
    }
}
