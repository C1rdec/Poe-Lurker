//-----------------------------------------------------------------------
// <copyright file="UpdateManager.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.Helpers;

using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using PoeLurker.Core.Services;
using Velopack;
using Velopack.Sources;


/// <summary>
/// Represents the update manager.
/// </summary>
public class PoeLurkerUpdateManager
{
    #region Fields

    private static readonly string PoeLukerGithubUrl = "https://github.com/C1rdec/Poe-Lurker";

    private readonly UpdateManager _updateManager = new(new GithubSource(PoeLukerGithubUrl, string.Empty, false));
    private readonly SettingsService _settingsService;
    private readonly ILogger<PoeLurkerUpdateManager> _logger;
    private readonly SemaphoreSlim _updateGate = new(1);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="UpdateManager" /> class.
    /// </summary>
    /// <param name="settingsService">The settings service.</param>
    public PoeLurkerUpdateManager(SettingsService settingsService, ILoggerFactory loggerFactory)
    {
        _settingsService = settingsService;
        _logger = loggerFactory.CreateLogger<PoeLurkerUpdateManager>();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Updates this instance.
    /// </summary>
    /// <param name="progress">Optional download progress callback (0-100).</param>
    /// <param name="beforeRestart">Optional cleanup to finish before restarting.</param>
    /// <returns>The task awaiter.</returns>
    public async Task Update(Action<int> progress = null, Func<Task> beforeRestart = null)
    {
        if (!await _updateGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            var newVersion = await _updateManager.CheckForUpdatesAsync();
            if (newVersion == null)
            {
                return;
            }

            await _updateManager.DownloadUpdatesAsync(newVersion, progress);
            _settingsService.FirstLaunch = true;
            _settingsService.Save(false);
            if (beforeRestart != null)
            {
                await beforeRestart();
            }
            _updateManager.ApplyUpdatesAndRestart(newVersion);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not apply the application update.");
            throw;
        }
        finally
        {
            _updateGate.Release();
        }
    }

    /// <summary>
    /// Updates this instance.
    /// </summary>
    /// <returns>True if needs update.</returns>
    public async Task<bool> CheckForUpdate()
    {
#if DEBUG
        return false;
#endif

#pragma warning disable CS0162
        try
        {
            var newVersion = await _updateManager.CheckForUpdatesAsync();

            return newVersion != null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not check for updates.");
            return false;
        }
#pragma warning restore CS0162
    }

    #endregion
}
