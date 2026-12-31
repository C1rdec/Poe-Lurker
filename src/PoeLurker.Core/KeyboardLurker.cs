//-----------------------------------------------------------------------
// <copyright file="KeyboardLurker.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core;

using System;
using System.Threading;
using System.Threading.Tasks;
using Desktop.Robot;
using Desktop.Robot.Extensions;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Parsers;
using PoeLurker.Patreon.Services;
using Winook;
using static Winook.KeyboardHook;

/// <summary>
/// Represents the keyboard lurker.
/// </summary>
public class KeyboardLurker
{
    #region Fields

    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

    private readonly Robot _robot;
    private CancellationTokenSource _tokenSource;
    private readonly KeyboardHook _keyboardHook;
    private readonly ItemParser _itemParser;
    private readonly SettingsService _settingsService;
    private readonly HotkeyService _hotkeyService;
    private readonly PoeKeyboardHelper _keyboardHelper;
    private readonly object _handlerLock = new();
    private Task _currentHoldTask;
    private bool _disposed;
    private HotkeySettings _installedHotkeys;
    private readonly int _processId;
    private bool _disabled;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="KeyboardLurker" /> class.
    /// </summary>
    /// <param name="processId">The process identifier.</param>
    /// <param name="settingsService">The settings service.</param>
    /// <param name="hotkeyService">The key code service.</param>
    /// <param name="keyboardHelper">The keyboard helper.</param>
    public KeyboardLurker(int processId, SettingsService settingsService, HotkeyService hotkeyService, PoeKeyboardHelper keyboardHelper)
    {
        _robot = new Robot();
        _processId = processId;
        _settingsService = settingsService;
        _hotkeyService = hotkeyService;
        _keyboardHelper = keyboardHelper;

        _itemParser = new ItemParser();
        if (settingsService.ConnectedToPatreon)
        {
            _itemParser.CheckPledgeStatus();
        }

        _keyboardHook = new KeyboardHook(_processId);
        _hotkeyService.Saved += HotkeysSaved;
        _ = ObserveAsync(_keyboardHook.InstallAsync());
    }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when [build toggled].
    /// </summary>
    public event EventHandler<Hotkey> BuildToggled;

    public event EventHandler<Hotkey> ItemInspectorToggled;

    /// <summary>Occurs when Escape is released in the game.</summary>
    public event EventHandler EscapePressed;

    /// <summary>
    /// Occurs when [invite pressed].
    /// </summary>
    public event KeyboardEventHandler InvitePressed;

    /// <summary>
    /// Occurs when [whisper pressed].
    /// </summary>
    public event KeyboardEventHandler WhisperPressed;

    /// <summary>
    /// Occurs when [busy pressed].
    /// </summary>
    public event KeyboardEventHandler BusyPressed;

    /// <summary>
    /// Occurs when [dismiss pressed].
    /// </summary>
    public event KeyboardEventHandler DismissPressed;

    /// <summary>
    /// Occurs when [main action pressed].
    /// </summary>
    public event KeyboardEventHandler MainActionPressed;

    /// <summary>
    /// Occurs when [wiki action pressed].
    /// </summary>
    public event KeyboardEventHandler OpenWikiPressed;

    #endregion

    #region Properties

    /// <summary>
    /// Gets the hotkey.
    /// </summary>
    public Hotkey OpenWikiHotkey => _hotkeyService.OpenWiki;

    #endregion

    #region Methods

    public bool IsCurrentBuildHotkey(Hotkey hotkey) => ReferenceEquals(Volatile.Read(ref _installedHotkeys)?.BuildView, hotkey);

    public bool IsCurrentItemInspectorHotkey(Hotkey hotkey) =>
        ReferenceEquals(Volatile.Read(ref _installedHotkeys)?.ItemInspector, hotkey);

    private bool IsGameProcessInForeground() =>
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var foregroundProcess) != 0 &&
        foregroundProcess == _processId;

    private void ToggleBuild(Hotkey hotkey)
    {
        if (IsCurrentBuildHotkey(hotkey) && IsGameProcessInForeground())
        {
            BuildToggled?.Invoke(this, hotkey);
        }
    }

    private void ToggleItemInspector(Hotkey hotkey)
    {
        if (IsCurrentItemInspectorHotkey(hotkey) && IsGameProcessInForeground())
        {
            ItemInspectorToggled?.Invoke(this, hotkey);
        }
    }

    /// <summary>
    /// Releases unmanaged and - optionally - managed resources.
    /// </summary>
    public void Dispose() => Dispose(true);

    /// <summary>
    /// Releases unmanaged and - optionally - managed resources.
    /// </summary>
    /// <param name="disposing"><c>true</c> to release both managed and unmanaged resources; <c>false</c> to release only unmanaged resources.</param>
    protected virtual void Dispose(bool disposing)
    {
        lock (_handlerLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (disposing)
            {
                _hotkeyService.Saved -= HotkeysSaved;
                UninstallHandlers();
            }
        }

        if (disposing)
        {
            WinookHelper.ReleaseHook(_keyboardHook);
        }
    }

    /// <summary>
    /// Mains the action toggled.
    /// </summary>
    /// <param name="e">The <see cref="KeyboardMessageEventArgs"/> instance containing the event data.</param>
    private async Task MainActionToggled(KeyboardMessageEventArgs e)
    {
        if (_disabled)
        {
            return;
        }

        if (e.Direction == KeyDirection.Down)
        {
            if (_currentHoldTask != null)
            {
                return;
            }

            try
            {
                _tokenSource = new CancellationTokenSource();
                _currentHoldTask = Task.Delay(500);
                await _currentHoldTask;
                if (_tokenSource.IsCancellationRequested)
                {
                    _currentHoldTask = null;
                    return;
                }

                InvitePressed?.Invoke(this, e);
            }
            finally
            {
                _tokenSource.Dispose();
                _tokenSource = null;
            }

            return;
        }

        if (e.Direction == KeyDirection.Up)
        {
            if (_currentHoldTask == null)
            {
                return;
            }

            if (_currentHoldTask.IsCompleted)
            {
                _tokenSource = new CancellationTokenSource();
                _currentHoldTask = null;
                return;
            }

            _tokenSource.Cancel();
            MainActionPressed?.Invoke(this, e);

            return;
        }
    }

    private void HotkeysSaved(object sender, EventArgs e)
    {
        lock (_handlerLock)
        {
            if (_installedHotkeys != null)
            {
                UninstallHandlers();
                InstallHandlers();
            }
        }
    }

    /// <summary>
    /// Installs the hook handlers.
    /// </summary>
    public void InstallHandlers()
    {
        lock (_handlerLock)
        {
            if (_disposed || _installedHotkeys != null)
            {
                return;
            }

            var hotkeys = _hotkeyService.CreateDraft();
            _keyboardHook.MessageReceived += KeyboardHook_MessageReceived;
            _keyboardHook.AddHandler(KeyCode.Delete, DeleteItem);

            hotkeys.Main.Install(_keyboardHook, e => _ = ObserveAsync(MainActionToggled(e)), true);
            hotkeys.Whisper.Install(_keyboardHook, e => HandleKeyboardMessage(e, WhisperPressed));
            hotkeys.Busy.Install(_keyboardHook, e => HandleKeyboardMessage(e, BusyPressed));
            hotkeys.Dismiss.Install(_keyboardHook, e => HandleKeyboardMessage(e, DismissPressed));
            hotkeys.OpenWiki.Install(_keyboardHook, e => HandleKeyboardMessage(e, OpenWikiPressed));
            hotkeys.JoinKingsmarch.Install(_keyboardHook, e => HandleKeyboardMessage(e, JoinKingsmarch));
            hotkeys.JoinHideout.Install(_keyboardHook, e => HandleKeyboardMessage(e, JoinHideout));
            hotkeys.RemainingMonster.Install(_keyboardHook, e => HandleKeyboardMessage(e, RemainingMonsters));
            hotkeys.SearchItem.Install(_keyboardHook, ignored => _ = ObserveAsync(SearchItem()));
            hotkeys.PoeTrade.Install(_keyboardHook, ignored => _ = ObserveAsync(OpenPoeTrade()));
            hotkeys.BuildView.Install(_keyboardHook, ignored => ToggleBuild(hotkeys.BuildView));
            hotkeys.ItemInspector.Install(_keyboardHook, ignored => ToggleItemInspector(hotkeys.ItemInspector));
            Volatile.Write(ref _installedHotkeys, hotkeys);
        }
    }

    private static async Task ObserveAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "A keyboard hook operation failed.");
        }
    }

    private void HandleKeyboardMessage(KeyboardMessageEventArgs message, KeyboardEventHandler handler)
    {
        if (_disabled)
        {
            return;
        }

        handler?.Invoke(this, message);
    }

    private async void KeyboardHook_MessageReceived(object sender, KeyboardMessageEventArgs e)
    {
        var keyCode = (KeyCode)e.KeyValue;
        if (keyCode == KeyCode.Escape && e.Direction == KeyDirection.Up)
        {
            EscapePressed?.Invoke(this, EventArgs.Empty);
        }

        if (!_disabled && keyCode == KeyCode.Enter)
        {
            _disabled = true;
            await Task.Delay(2500);
            _disabled = false;
        }
    }

    /// <summary>
    /// Uninstalls the hook handlers.
    /// </summary>
    private void UninstallHandlers()
    {
        var hotkeys = Interlocked.Exchange(ref _installedHotkeys, null);
        if (hotkeys == null)
        {
            return;
        }

        _keyboardHook.MessageReceived -= KeyboardHook_MessageReceived;
        _keyboardHook.RemoveHandler(KeyCode.Delete, Modifiers.None, KeyDirection.Up, DeleteItem);

        hotkeys.BuildView.Uninstall();
        hotkeys.ItemInspector.Uninstall();
        hotkeys.Main.Uninstall();
        hotkeys.Whisper.Uninstall();
        hotkeys.SearchItem.Uninstall();
        hotkeys.PoeTrade.Uninstall();
        hotkeys.Busy.Uninstall();
        hotkeys.Dismiss.Uninstall();
        hotkeys.OpenWiki.Uninstall();
        hotkeys.RemainingMonster.Uninstall();
        hotkeys.JoinKingsmarch.Uninstall();
        hotkeys.JoinHideout.Uninstall();
    }

    /// <summary>
    /// Searches the item.
    /// </summary>
    private async Task SearchItem()
    {
        var baseType = await GetItemSearchValueInClipboard();
        if (string.IsNullOrEmpty(baseType))
        {
            return;
        }

        await _keyboardHelper.Search(baseType);
    }

    private async Task OpenPoeTrade()
    {
        var itemText = await GetClipboardTextAsync();
        if (string.IsNullOrEmpty(itemText))
        {
            return;
        } 

        try
        {
            PoeTradeService.Open(itemText, _settingsService.RecentLeagueName);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, ex.Message);
        }
    }

    /// <summary>
    /// Join the Guild Hideout.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The event.</param>
    private async void JoinKingsmarch(object sender, KeyboardMessageEventArgs e)
    {
        await _keyboardHelper.JoinKingsmarch();
    }

    /// <summary>
    /// Join the Hideout.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The event.</param>
    private async void JoinHideout(object sender, KeyboardMessageEventArgs e)
    {
        await _keyboardHelper.JoinHideout();
    }

    /// <summary>
    /// Deletes the item.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The <see cref="KeyboardMessageEventArgs" /> instance containing the event data.</param>
    private async void DeleteItem(object sender, KeyboardMessageEventArgs e)
    {
        if (_settingsService.DeleteItemEnabled)
        {
            _robot.Click();
            await Task.Delay(50);
            await _keyboardHelper.Destroy();
        }
    }

    /// <summary>
    /// Remainings the monsters.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The <see cref="KeyboardMessageEventArgs"/> instance containing the event data.</param>
    private async void RemainingMonsters(object sender, KeyboardMessageEventArgs e)
    {
        await _keyboardHelper.RemainingMonster();
    }

    /// <summary>
    /// Gets the item base type in clipboard.
    /// </summary>
    /// <returns>The item search value.</returns>
    private async Task<string> GetItemSearchValueInClipboard()
    {
        try
        {
            var text = await GetClipboardTextAsync();
            ClipboardHelper.ClearClipboard();

            return _itemParser.GetSearchValue(text);
        }
        catch
        {
            return null;
        }
    }

    private async Task<string> GetClipboardTextAsync()
    {
        _robot.CombineKeys(Key.Control, Key.C);
        await Task.Delay(50);
        return ClipboardHelper.GetClipboardText();
    }

    #endregion
}
