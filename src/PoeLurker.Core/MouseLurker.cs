//-----------------------------------------------------------------------
// <copyright file="MouseLurker.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core;

using System;
using System.Threading.Tasks;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Models;
using Winook;

/// <summary>
/// Represents the mouse lurker.
/// </summary>
/// <seealso cref="System.IDisposable" />
public class MouseLurker : IDisposable
{
    #region Fields

    private readonly SettingsService _settingsService;
    private readonly int _processId;
    private readonly MouseHook _mouseHook;
    private bool _disposed = false;
    private int _x;
    private int _y;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="MouseLurker" /> class.
    /// </summary>
    /// <param name="processId">The process identifier.</param>
    /// <param name="settingsService">The settings service.</param>
    public MouseLurker(int processId, SettingsService settingsService)
    {
        _processId = processId;
        _settingsService = settingsService;
        _mouseHook = new MouseHook(processId, MouseMessageTypes.All);

        _mouseHook.LeftButtonDown += MouseHook_ButtonDown;
        _mouseHook.RightButtonDown += MouseHook_ButtonDown;
        _mouseHook.MiddleButtonDown += MouseHook_ButtonDown;
        _mouseHook.XButtonDown += MouseHook_ButtonDown;
        _mouseHook.RightButtonUp += MouseHook_RightButtonUp;
        _mouseHook.LeftButtonUp += MouseHook_LeftButtonUp;
        _mouseHook.MouseMove += MouseHook_MouseMove;
        _mouseHook.InstallAsync();
    }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when [item identified].
    /// </summary>
    public event EventHandler<(PoeItem Item, string ClipboardText)> ItemIdentified;

    /// <summary>Occurs when Alt + right-click captures and parses an item from the game.</summary>
    public event EventHandler<(PoeItem Item, string ClipboardText, int X)> ItemInspected;

    /// <summary>Receives Shift-click item selections during item inspection.</summary>
    public event EventHandler<InspectionSelectionEventArgs> InspectionItemSelected;

    /// <summary>
    /// Occurs when [mouse mouve].
    /// </summary>
    public event EventHandler<MouseMessageEventArgs> MouseMove;

    /// <summary>
    /// Occurs when [mouse mouve left button up].
    /// </summary>
    public event EventHandler MouseLeftButtonUp;

    /// <summary>Passes the native window that received a mouse press.</summary>
    public event EventHandler<IntPtr> MouseButtonDown;

    #endregion

    #region Properties

    /// <summary>
    /// Gets the x.
    /// </summary>
    public int X => _x;

    /// <summary>
    /// Gets the y.
    /// </summary>
    public int Y => _y;

    public Func<bool> HasSharedInspectionSession { private get; set; }

    private bool CanInspectItems => _settingsService.AffixLensEnabled || HasSharedInspectionSession?.Invoke() == true;

    #endregion

    #region Methods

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
        if (!_disposed)
        {
            if (disposing)
            {
                try
                {
                    _mouseHook.LeftButtonDown -= MouseHook_ButtonDown;
                    _mouseHook.RightButtonDown -= MouseHook_ButtonDown;
                    _mouseHook.MiddleButtonDown -= MouseHook_ButtonDown;
                    _mouseHook.XButtonDown -= MouseHook_ButtonDown;
                    _mouseHook.LeftButtonUp -= MouseHook_LeftButtonUp;
                    _mouseHook.RightButtonUp -= MouseHook_RightButtonUp;
                    _mouseHook.RemoveAllHandlers();
                }
                catch
                {
                }

                WinookHelper.ReleaseHook(_mouseHook);
            }

            _disposed = true;
        }
    }

    /// <summary>
    /// Handles the MouseMove event of the MouseHook control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="MouseMessageEventArgs"/> instance containing the event data.</param>
    private void MouseHook_MouseMove(object sender, MouseMessageEventArgs e)
    {
        _x = e.X;
        _y = e.Y;

        MouseMove?.Invoke(this, e);
    }

    private void MouseHook_ButtonDown(object sender, MouseMessageEventArgs e) =>
        MouseButtonDown?.Invoke(this, new IntPtr(e.Handle));

    /// <summary>
    /// Handles the MouseLeftButtonUp event of the MouseHookService control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="EventArgs"/> instance containing the event data.</param>
    private async void MouseHook_LeftButtonUp(object sender, MouseMessageEventArgs e)
    {
        MouseLeftButtonUp?.Invoke(this, e);

        var inspectionSelection = CanInspectItems ? InspectionItemSelected : null;
        if (e.Control || !e.Shift || (inspectionSelection == null &&
            !_settingsService.MapEnabled && !_settingsService.SearchEnabled && !_settingsService.ItemAlertEnabled))
        {
            return;
        }

        await Task.Delay(100);
        if (_disposed)
        {
            return;
        }

        if (inspectionSelection != null)
        {
            if (!CanInspectItems)
            {
                return;
            }

            var selection = await ClipboardHelper.GetItemWithClipboardText(_processId);
            if (_disposed || !CanInspectItems || selection.Item == null)
            {
                return;
            }

            var args = new InspectionSelectionEventArgs(selection.Item, selection.Text);
            inspectionSelection(this, args);
            if ((_settingsService.AffixLensStreamerMode || args.AllowItemIdentified) && !args.Handled &&
                selection.Item.Identified && selection.Item.ItemClass != ItemClass.Unknown &&
                (_settingsService.MapEnabled || _settingsService.SearchEnabled || _settingsService.ItemAlertEnabled))
            {
                ItemIdentified?.Invoke(this, selection);
                if (args.AllowItemIdentified)
                {
                    ClipboardHelper.ClearClipboard();
                }
            }

            return;
        }

        var copy = await ParseItem();
        if (copy.Item != null)
        {
            ItemIdentified?.Invoke(this, copy);
        }

        ClipboardHelper.ClearClipboard();
    }

    /// <summary>
    /// Handles the RightButtonUp event of the MouseHook control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="MouseMessageEventArgs"/> instance containing the event data.</param>
    private async void MouseHook_RightButtonUp(object sender, MouseMessageEventArgs e)
    {
        if (!e.Alt || !CanInspectItems)
        {
            return;
        }

        // Give the game time to process the click before sending its copy shortcut.
        await Task.Delay(100);
        if (_disposed || !CanInspectItems)
        {
            return;
        }

        var (item, clipboardText) = await ClipboardHelper.GetItemWithClipboardText(_processId);
        if (!_disposed && CanInspectItems && item != null && item.Rarity != Rarity.Unknown)
        {
            ItemInspected?.Invoke(this, (item, clipboardText, e.X));
        }
    }

    /// <summary>
    /// Parses the item.
    /// </summary>
    private async Task<(PoeItem Item, string ClipboardText)> ParseItem()
    {
        (PoeItem Item, string ClipboardText) copy = default;
        var retryCount = 2;
        for (var i = 0; i < retryCount; i++)
        {
            copy = await ClipboardHelper.GetItemWithClipboardText();
            if (copy.Item == null)
            {
                return default;
            }

            if (!copy.Item.Identified)
            {
                await Task.Delay(50);
                continue;
            }

            break;
        }

        if (copy.Item == null || !copy.Item.Identified)
        {
            return default;
        }

        if (copy.Item.ItemClass == ItemClass.Unknown)
        {
            return default;
        }

        return copy;
    }

    #endregion

    public sealed class InspectionSelectionEventArgs(PoeItem item, string clipboardText) : EventArgs
    {
        public PoeItem Item { get; } = item;
        public string ClipboardText { get; } = clipboardText;
        public bool Handled { get; set; }
        public bool AllowItemIdentified { get; set; }
    }
}
