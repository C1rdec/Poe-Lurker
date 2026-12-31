//-----------------------------------------------------------------------
// <copyright file="AppBootstrapper.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI;

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using Caliburn.Micro;
using Microsoft.Extensions.Logging;
using NLog.Extensions.Logging;
using PoeLurker.Core.Helpers;
using PoeLurker.Core.Services;
using PoeLurker.Patreon.Services;
using PoeLurker.UI.Helpers;
using PoeLurker.UI.Services;
using PoeLurker.UI.ViewModels;

/// <summary>
/// Represents AppBootstrapper.
/// </summary>
/// <seealso cref="BootstrapperBase" />
public class AppBootstrapper : BootstrapperBase
{
    #region Fields

    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
    private SimpleContainer _container;
    private Mutex _instance;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="AppBootstrapper"/> class.
    /// </summary>
    public AppBootstrapper()
    {
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        Initialize();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Override to configure the framework and setup your IoC container.
    /// </summary>
    protected override void Configure()
    {
        _container = new SimpleContainer();
        var httpClient = new HttpClient(new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        _container.Instance(httpClient);
        var loggerFactory = LoggerFactory.Create(builder => builder.AddNLog());
        _container.Instance<ILoggerFactory>(loggerFactory);
        System.Windows.Application.Current.Exit += (_, _) =>
        {
            ItemDataLoader.Default.Stop();
            loggerFactory.Dispose();
            httpClient.Dispose();
        };
        _container.Singleton<IWindowManager, WindowManager>();
        _container.Singleton<IEventAggregator, EventAggregator>();
        _container.Singleton<KeyboardHelper, KeyboardHelper>();
        _container.Singleton<PoeNinjaService, PoeNinjaService>();
        _container.Singleton<SettingsService, SettingsService>();
        _container.Singleton<ItemInspectionSession, ItemInspectionSession>();
        _container.Singleton<ItemInspectionWindowService, ItemInspectionWindowService>();
        _container.Singleton<HotkeyService, HotkeyService>();
        _container.Singleton<StashTabService, StashTabService>();
        _container.Singleton<BuildService, BuildService>();
        _container.Singleton<SoundService, SoundService>();
        _container.Singleton<CollaborationService, CollaborationService>();
        _container.Singleton<WinookService, WinookService>();
        _container.Singleton<PoeLurkerPatreonService, PoeLurkerPatreonService>();

        _container.PerRequest<PushBulletService, PushBulletService>();
        _container.PerRequest<PushHoverService, PushHoverService>();
        _container.Singleton<GithubService, GithubService>();
        _container.Singleton<PathOfBuildingService, PathOfBuildingService>();
        _container.Singleton<MobalyticsService, MobalyticsService>();
        _container.Singleton<MaxrollService, MaxrollService>();
        _container.Singleton<ItemFilterFiles, ItemFilterFiles>();

        _container.Singleton<SettingsViewModel, SettingsViewModel>();
        _container.Singleton<TutorialViewModel, TutorialViewModel>();
        _container.Singleton<WelcomeViewModel, WelcomeViewModel>();
        _container.Singleton<PoeLurkerUpdateManager, PoeLurkerUpdateManager>();
        _container.PerRequest<AfkService, AfkService>();
        _container.PerRequest<ShellViewModel, ShellViewModel>();
        _container.PerRequest<WikiViewModel, WikiViewModel>();
        _container.PerRequest<StashTabGridViewModel, StashTabGridViewModel>();
        _container.PerRequest<TradebarViewModel, TradebarViewModel>();
        _container.PerRequest<PopupViewModel, PopupViewModel>();
        _container.PerRequest<BuildTimelineViewModel, BuildTimelineViewModel>();
        _container.PerRequest<BuildViewModel, BuildViewModel>();
        _container.PerRequest<OutgoingbarViewModel, OutgoingbarViewModel>();
        _container.PerRequest<LifeBulbViewModel, LifeBulbViewModel>();
        _container.PerRequest<FactionWarViewModel, FactionWarViewModel>();
        _container.PerRequest<ManaBulbViewModel, ManaBulbViewModel>();
        _container.PerRequest<HideoutViewModel, HideoutViewModel>();
        _container.PerRequest<HelpViewModel, HelpViewModel>();

        _container.RegisterInstance(typeof(SimpleContainer), null, _container);
    }

    /// <summary>
    /// Override this to provide an IoC specific implementation.
    /// </summary>
    /// <param name="service">The service to locate.</param>
    /// <param name="key">The key to locate.</param>
    /// <returns>
    /// The located service.
    /// </returns>
    protected override object GetInstance(Type service, string key)
    {
        return _container.GetInstance(service, key);
    }

    /// <summary>
    /// Override this to provide an IoC specific implementation.
    /// </summary>
    /// <param name="service">The service to locate.</param>
    /// <returns>
    /// The located services.
    /// </returns>
    protected override IEnumerable<object> GetAllInstances(Type service)
    {
        return _container.GetAllInstances(service);
    }

    /// <summary>
    /// Override this to provide an IoC specific implementation.
    /// </summary>
    /// <param name="instance">The instance to perform injection on.</param>
    protected override void BuildUp(object instance)
    {
        _container.BuildUp(instance);
    }

    /// <summary>
    /// Override this to add custom behavior to execute after the application starts.
    /// </summary>
    /// <param name="sender">The sender.</param>
    /// <param name="e">The args.</param>
    protected override async void OnStartup(object sender, System.Windows.StartupEventArgs e)
    {
        var invite = e.Args.FirstOrDefault(ItemInspectionActivation.IsInvite);
        _instance = new Mutex(false, @"Local\PoeLurker", out var firstInstance);
        if (!firstInstance)
        {
            if (invite != null)
            {
                await ItemInspectionActivation.ForwardAsync(invite);
            }

            _instance.Dispose();
            System.Windows.Application.Current.Shutdown();
            return;
        }

        System.Windows.Application.Current.Exit += (_, _) => _instance.Dispose();

        _ = ItemDataLoader.Default.Current;

        try
        {
            _container.GetInstance<ItemFilterFiles>().EnsureFilterFileExists();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn(ex, "Could not create the item filter file at startup.");
        }

        try
        {
            _container.GetInstance<PathOfBuildingService>().EnsurePlannerFileExists();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn(ex, "Could not create the Build Planner file at startup.");
        }

        var settings = _container.GetInstance<SettingsService>();
        if (settings.ShowWelcome)
        {
            settings.ShowWelcome = false;
            settings.Save();
        }

        await DisplayRootViewForAsync<ShellViewModel>();
        var activation = new ItemInspectionActivation(_container.GetInstance<ItemInspectionWindowService>());
        System.Windows.Application.Current.Exit += (_, _) =>
        {
            activation.Dispose();
            _container.GetInstance<ItemInspectionSession>().LeaveAsync().GetAwaiter().GetResult();
        };
        activation.Start();
        if (invite != null)
        {
            await _container.GetInstance<ItemInspectionWindowService>().JoinAsync(invite);
        }

        if (System.Windows.Application.Current?.MainWindow?.DataContext is ShellViewModel shell)
        {
            try
            {
                await shell.CheckForUpdate();
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }
    }

    /// <summary>
    /// Handles the UnhandledException event of the CurrentDomain control.
    /// </summary>
    /// <param name="sender">The source of the event.</param>
    /// <param name="e">The <see cref="UnhandledExceptionEventArgs"/> instance containing the event data.</param>
    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception;
        Logger.Error(exception, exception?.Message ?? "Unhandled application error.");
    }

    #endregion
}
