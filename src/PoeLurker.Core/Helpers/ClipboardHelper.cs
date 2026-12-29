//-----------------------------------------------------------------------
// <copyright file="ClipboardHelper.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Helpers;

using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Desktop.Robot;
using Desktop.Robot.Extensions;
using PoeLurker.Patreon.Models;
using PoeLurker.Patreon.Parsers;

/// <summary>
/// Represents the Clipboard helper.
/// </summary>
public static class ClipboardHelper
{
    #region Fields

    private static readonly Robot Robot = new();
    private static readonly ItemParser ItemParser = new();
    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private static readonly SemaphoreSlim ClipboardAccess = new(1, 1);
    private static volatile PendingRestore _pendingRestore;
    private static volatile string _pasteText;

    private sealed record PendingRestore(string Text, string PasteText, uint ClipboardSequence);

    #endregion

    #region Methods

    /// <summary>
    /// Gets the clipboard data.
    /// </summary>
    /// <returns>The clipboard text.</returns>
    public static string GetClipboardText()
    {
        return GetLegacy();
    }

    /// <summary>
    /// Clears the clipboard.
    /// </summary>
    public static void ClearClipboard()
    {
        RetryOnMainThread(() =>
        {
            Clipboard.Clear();
        });
    }

    internal static bool IsPastedText(string text)
    {
        if (text == _pasteText)
        {
            return true;
        }

        var pending = _pendingRestore;
        return pending != null && text == pending.PasteText && pending.ClipboardSequence == Native.GetClipboardSequenceNumber();
    }

    internal static async Task PasteTextAsync(string text, Action paste)
    {
        await ClipboardAccess.WaitAsync();
        try
        {
            var pending = _pendingRestore;
            var previousText = pending != null && pending.ClipboardSequence == Native.GetClipboardSequenceNumber()
                ? pending.Text
                : await TextCopy.ClipboardService.GetTextAsync();

            if (pending == null && previousText == text)
            {
                paste();
                return;
            }

            _pasteText = text;
            await TextCopy.ClipboardService.SetTextAsync(text);
            var restore = new PendingRestore(previousText, text, Native.GetClipboardSequenceNumber());
            _pendingRestore = restore;

            try
            {
                paste();
            }
            finally
            {
                _ = RestoreTextAsync(restore);
            }
        }
        finally
        {
            _pasteText = null;
            ClipboardAccess.Release();
        }
    }

    private static async Task RestoreTextAsync(PendingRestore restore)
    {
        await Task.Delay(200).ConfigureAwait(false);
        await ClipboardAccess.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!ReferenceEquals(_pendingRestore, restore))
            {
                return;
            }

            if (Native.GetClipboardSequenceNumber() == restore.ClipboardSequence)
            {
                await TextCopy.ClipboardService.SetTextAsync(restore.Text ?? string.Empty).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not restore clipboard text.");
        }
        finally
        {
            if (ReferenceEquals(_pendingRestore, restore))
            {
                _pendingRestore = null;
            }

            ClipboardAccess.Release();
        }
    }

    /// <summary>
    /// Gets the item in clipboard.
    /// </summary>
    /// <returns>The item in the clipboard.</returns>
    public static async Task<PoeItem> GetItemInClipboard()
        => (await GetItemWithClipboardText()).Item;

    internal static async Task<(PoeItem Item, string Text)> GetItemWithClipboardText()
    {
        try
        {
            Robot.CombineKeys(Key.Control, Key.C);
            await Task.Delay(100);
            var text = GetClipboardText();
            return (ItemParser.Parse(text), text);
        }
        catch
        {
            return default;
        }
    }

    /// <summary>
    /// Checks the pledge asynchronous.
    /// </summary>
    /// <returns>The task awaiter.</returns>
    public static Task CheckPledgeStatusAsync()
    {
        return ItemParser.CheckPledgeStatus();
    }

    /// <summary>
    /// Retries the on main thread.
    /// </summary>
    /// <param name="action">The action.</param>
    private static void RetryOnMainThread(Action action)
    {
        Thread thread = new(() =>
        {
            var retryCount = 3;
            while (retryCount != 0)
            {
                try
                {
                    action();
                    break;
                }
                catch
                {
                    retryCount--;
                    Thread.Sleep(200);
                }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    private static string GetLegacy()
    {
        var clipboardText = string.Empty;
        RetryOnMainThread(() =>
        {
            clipboardText = Clipboard.GetText();
        });

        if (string.IsNullOrEmpty(clipboardText))
        {
            return string.Empty;
        }

        return clipboardText;
    }

    #endregion
}
