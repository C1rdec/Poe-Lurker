//-----------------------------------------------------------------------
// <copyright file="PlayerService.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Services;

using System;
using System.Collections.Generic;
using System.Linq;
using PoeLurker.Core.Models;
using PoeLurker.Patreon.Events;

/// <summary>
/// Represent the player Service.
/// </summary>
public class PlayerService : IDisposable
{
    #region Fields

    private readonly ClientLurker _clientLurker;
    private readonly PlayerBankFile _playerBank;
    private Player _pendingPlayer;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="PlayerService"/> class.
    /// </summary>
    public PlayerService()
        : this(null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PlayerService"/> class.
    /// </summary>
    /// <param name="clientLurker">The lurker.</param>
    public PlayerService(ClientLurker clientLurker)
        : this(clientLurker, new PlayerBankFile())
    {
    }

    internal PlayerService(ClientLurker clientLurker, PlayerBankFile playerBank)
    {
        _playerBank = playerBank;
        _playerBank.Initialize();
        _pendingPlayer = _playerBank.Entity.PendingPlayer ?? new Player();

        if (clientLurker != null)
        {
            _clientLurker = clientLurker;
            _clientLurker.PlayerLevelUp += Lurker_PlayerLevelUp;
            _clientLurker.PlayerJoined += AddExternalPlayer;
            _clientLurker.PlayerLeft += AddExternalPlayer;
        }
    }

    #endregion

    #region Properties

    /// <summary>
    /// Gets the first player.
    /// </summary>
    public Player FirstPlayer => _playerBank.Entity.Players.FirstOrDefault();

    /// <summary>
    /// Gets the active player, or null when cleared until a new character is detected.
    /// </summary>
    public Player ActivePlayer => IsCleared ? null : FirstPlayer;

    /// <summary>
    /// Gets a value indicating whether the active player was cleared (New Character option).
    /// </summary>
    public bool IsCleared => _playerBank.Entity.PendingPlayer != null;

    /// <summary>
    /// Gets the character whose build and filter preferences are being edited.
    /// </summary>
    public Player SettingsPlayer => ActivePlayer ?? _pendingPlayer;

    /// <summary>
    /// Gets a value indicating whether the current player change was a manual selection of an existing player.
    /// </summary>
    public bool IsManualSelection { get; private set; }

    /// <summary>
    /// Gets the players.
    /// </summary>
    public IEnumerable<Player> Players => _playerBank.Entity.Players;

    #endregion

    #region Events

    /// <summary>
    /// Gets or sets the player updated.
    /// </summary>
    public event EventHandler<Player> PlayerChanged;

    /// <summary>
    /// Gets or sets the player list changed.
    /// </summary>
    public event EventHandler<IEnumerable<Player>> PlayerListChanged;

    #endregion

    #region Methods

    /// <summary>
    /// Changes the player.
    /// </summary>
    /// <param name="player">The player.</param>
    public void ChangePlayer(Player player)
    {
        MoveFirst(player);
        ClearPending();
        Save();

        IsManualSelection = true;
        try
        {
            PlayerChanged?.Invoke(this, player);
        }
        finally
        {
            IsManualSelection = false;
        }
    }

    /// <summary>
    /// Clears the active player until a new character is detected.
    /// </summary>
    public void ClearPlayer()
    {
        _pendingPlayer = new Player();
        _playerBank.Entity.PendingPlayer = _pendingPlayer;
        Save();
        PlayerChanged?.Invoke(this, null);
    }

    /// <summary>
    /// Removes the specified player.
    /// </summary>
    /// <param name="player">The player.</param>
    public void Remove(Player player)
    {
        var knownPlayer = _playerBank.GetKnownPlayer(player.Name);
        if (knownPlayer != null)
        {
            var index = _playerBank.Entity.Players.IndexOf(knownPlayer);
            _playerBank.Entity.Players.Remove(knownPlayer);
            Save();

            if (index == 0)
            {
                // invoke change
            }
        }
    }

    /// <summary>
    /// Adds the specified player.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>if succeed.</returns>
    public bool Add(Player player)
    {
        var knownPlayer = _playerBank.GetKnownPlayer(player.Name);
        if (knownPlayer == null)
        {
            _playerBank.Entity.Players.Add(player);
            Save();

            return true;
        }

        return false;
    }

    /// <summary>
    /// Releases unmanaged and - optionally - managed resources.
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
    }

    /// <summary>
    /// Saves the specified raise event.
    /// </summary>
    public void Save()
    {
        _playerBank.Save();
    }

    /// <summary>
    /// Releases unmanaged and - optionally - managed resources.
    /// </summary>
    /// <param name="isDisposing"><c>true</c> to release both managed and unmanaged resources; <c>false</c> to release only unmanaged resources.</param>
    protected virtual void Dispose(bool isDisposing)
    {
        if (isDisposing && _clientLurker != null)
        {
            _clientLurker.PlayerLevelUp -= Lurker_PlayerLevelUp;
            _clientLurker.PlayerJoined -= AddExternalPlayer;
            _clientLurker.PlayerLeft -= AddExternalPlayer;
        }
    }

    /// <summary>
    /// Cleans the external players.
    /// </summary>
    private void CleanExternalPlayers()
    {
        var playersToRemove = _playerBank.Entity.ExternalPlayers.Where(p => p.Levels.FirstOrDefault() == 0).ToArray();
        foreach (var player in playersToRemove)
        {
            _playerBank.Entity.ExternalPlayers.Remove(player);
        }

        Save();
    }

    /// <summary>
    /// Adds the external player.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The e.</param>
    private void AddExternalPlayer(object sender, PlayerEvent e)
    {
        var player = _playerBank.GetExternalPlayer(e.PlayerName);
        if (player == null)
        {
            _playerBank.Entity.ExternalPlayers.Add(new Player() { Name = e.PlayerName, Levels = [0] });
            Save();
        }

        var knownPlayer = _playerBank.GetKnownPlayer(e.PlayerName);
        if (knownPlayer != null)
        {
            RemovePlayer(knownPlayer);
            if (FirstPlayer != null && !IsCleared)
            {
                PlayerChanged?.Invoke(this, FirstPlayer);
            }

            Save();
        }
    }

    /// <summary>
    /// Lurkers the player level up.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The event.</param>
    internal void Lurker_PlayerLevelUp(object sender, PlayerLevelUpEvent e)
    {
        if (PoeApplicationContext.Location.Contains("The Rogue Harbour"))
        {
            return;
        }

        try
        {
            var knownPlayer = _playerBank.GetKnownPlayer(e.PlayerName);
            if (knownPlayer != null)
            {
                knownPlayer.AddLevel(e.Level, e.Date);
                _playerBank.Entity.Players.Remove(knownPlayer);
                _playerBank.Entity.Players.Insert(0, knownPlayer);
                ApplyPendingTo(knownPlayer);
                PlayerListChanged?.Invoke(this, _playerBank.Entity.Players);
                PlayerChanged?.Invoke(this, knownPlayer);
                return;
            }

            var externalPlayer = _playerBank.GetExternalPlayer(e.PlayerName);
            if (externalPlayer != null)
            {
                externalPlayer.AddLevel(e.Level, e.Date);
                return;
            }

            // Wait for location changed event to confirm the new player
            var newPlayer = new Player() { Name = e.PlayerName };
            newPlayer.AddLevel(e.Level, e.Date);
            InsertPlayer(newPlayer);
            PlayerChanged?.Invoke(this, newPlayer);
        }
        finally
        {
            Save();
        }
    }

    private void ClearPending()
    {
        _playerBank.Entity.PendingPlayer = null;
        _pendingPlayer = new Player();
    }

    private void ApplyPendingTo(Player player)
    {
        var pending = _pendingPlayer;
        if (string.IsNullOrEmpty(player.BuildPath) && !string.IsNullOrEmpty(pending.BuildPath))
        {
            player.BuildPath = pending.BuildPath;
            player.SkillTreeIndex = pending.SkillTreeIndex;
            player.BuildWeaponClass = pending.BuildWeaponClass;
            player.BuildWeaponElement = pending.BuildWeaponElement;
            player.MobalyticsVariantId = pending.MobalyticsVariantId;
        }

        if (!string.IsNullOrWhiteSpace(pending.SelectedBaseFilter) && string.IsNullOrWhiteSpace(player.SelectedBaseFilter))
        {
            player.SelectedBaseFilter = pending.SelectedBaseFilter;
        }

        if (!string.IsNullOrWhiteSpace(pending.SelectedFilterStyle) && string.IsNullOrWhiteSpace(player.SelectedFilterStyle))
        {
            player.SelectedFilterStyle = pending.SelectedFilterStyle;
        }

        if (!string.IsNullOrWhiteSpace(pending.AdditionalFilter) && string.IsNullOrWhiteSpace(player.AdditionalFilter))
        {
            player.AdditionalFilter = pending.AdditionalFilter;
        }

        player.HighlightWeapon |= pending.HighlightWeapon;
        player.HighlightValuableItems |= pending.HighlightValuableItems;
        player.HideExaltedOrbs |= pending.HideExaltedOrbs;
        player.HideSupportGems |= pending.HideSupportGems;
        player.HideLowValueUniques |= pending.HideLowValueUniques;
        player.FilterTablets |= pending.FilterTablets;
        player.MinimumUniqueExaltedValue ??= pending.MinimumUniqueExaltedValue;
        player.HighlightBuildAttribute |= pending.HighlightBuildAttribute;
        player.StandaloneWeaponClass ??= pending.StandaloneWeaponClass;
        if (string.Equals(player.StandaloneWeaponClass, pending.StandaloneWeaponClass, StringComparison.Ordinal))
        {
            player.StandaloneWeaponElement ??= pending.StandaloneWeaponElement;
        }

        if (pending.StandaloneAttributes is { Length: > 0 } && player.StandaloneAttributes is not { Length: > 0 })
        {
            player.StandaloneAttributes = pending.StandaloneAttributes;
        }

        if (pending.BuildAttributeSelection is { Length: > 0 } && player.BuildAttributeSelection is not { Length: > 0 }
            && string.Equals(player.BuildPath, pending.BuildPath, StringComparison.OrdinalIgnoreCase))
        {
            player.BuildAttributeSelection = pending.BuildAttributeSelection;
        }

        ClearPending();
    }

    /// <summary>
    /// Removes the player.
    /// </summary>
    /// <param name="player">The player.</param>
    private void RemovePlayer(Player player)
    {
        _playerBank.Entity.Players.Remove(player);
        PlayerListChanged?.Invoke(this, _playerBank.Entity.Players);
    }

    /// <summary>
    /// Inserts the player.
    /// </summary>
    /// <param name="player">The player.</param>
    private void InsertPlayer(Player player)
    {
        _playerBank.Entity.Players.Insert(0, player);
        ApplyPendingTo(player);
        PlayerListChanged?.Invoke(this, _playerBank.Entity.Players);
    }

    private void MoveFirst(Player player)
    {
        var knownPlayer = _playerBank.GetKnownPlayer(player.Name);
        if (knownPlayer != null)
        {
            _playerBank.Entity.Players.Remove(knownPlayer);
            _playerBank.Entity.Players.Insert(0, knownPlayer);

            return;
        }
    }

    #endregion
}
