//-----------------------------------------------------------------------
// <copyright file="WinookHelper.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.Core.Helpers;

using System;
using System.Threading.Tasks;
using Winook;

/// <summary>
/// Releases Winook hooks without blocking the calling thread.
/// </summary>
public static class WinookHelper
{
    #region Fields

    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromMilliseconds(500);

    #endregion

    #region Methods

    /// <summary>
    /// Uninstalls the hook, then disposes it on a background thread.
    /// </summary>
    /// <remarks>
    /// Winook's dispose waits without a timeout for its listener, which stays blocked reading
    /// the hooked process socket while that process is running, so it could hang the UI thread.
    /// </remarks>
    /// <param name="hook">The hook.</param>
    public static void ReleaseHook(HookBase hook)
    {
        if (hook == null)
        {
            return;
        }

        try
        {
            hook.Uninstall();
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Could not uninstall the Winook hook.");
        }

        var disposal = Task.Run(() =>
        {
            try
            {
                hook.Dispose();
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Could not dispose the Winook hook.");
            }
        });

        if (!disposal.Wait(DisposeTimeout))
        {
            Logger.Info("Winook hook disposal is still pending; continuing in the background.");
        }
    }

    #endregion
}
