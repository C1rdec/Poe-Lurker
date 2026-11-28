//-----------------------------------------------------------------------
// <copyright file="BuildSelectorViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PoeLurker.Core.Models;
using PoeLurker.Core.Services;

/// <summary>
/// Represents the build selector.
/// </summary>
/// <seealso cref="Caliburn.Micro.ActivationProcessedEventArgs" />
public class BuildSelectorViewModel : Caliburn.Micro.ActivationProcessedEventArgs, System.ComponentModel.INotifyPropertyChanged
{
    #region Fields

    private readonly BuildService _buildService;
    private bool _hasMore = true;
    private bool _isLoading;
    private int _loadVersion;
    private string _selectedPath;

    #endregion

    #region Contructors

    /// <summary>
    /// Initializes a new instance of the <see cref="BuildSelectorViewModel"/> class.
    /// </summary>
    /// <param name="buildService">The build service.</param>
    public BuildSelectorViewModel(BuildService buildService, string activeBuildPath)
    {
        _buildService = buildService;
        Builds = new ObservableCollection<BuildConfigurationViewModel>();
        _selectedPath = activeBuildPath;
        _ = LoadAsync(reset: true);
    }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when [build selected].
    /// </summary>
    public event EventHandler<Build> BuildSelected;

    /// <summary>
    /// Occurs when the build list has been (re)loaded from the first page.
    /// </summary>
    public event EventHandler BuildsReloaded;

    /// <inheritdoc />
    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets the builds.
    /// </summary>
    public ObservableCollection<BuildConfigurationViewModel> Builds { get; set; }

    /// <summary>
    /// Gets a value indicating whether the skeleton placeholders should be displayed.
    /// </summary>
    public bool ShowSkeleton => _isLoading && Builds.Count == 0;

    /// <summary>
    /// Gets the skeleton placeholder rows.
    /// </summary>
    public int[] SkeletonItems { get; } = Enumerable.Range(0, 6).ToArray();

    #endregion

    #region Methods

    /// <summary>
    /// Reloads the builds, keeping the current selection.
    /// </summary>
    public void Refresh()
    {
        _selectedPath = Builds.FirstOrDefault(b => b.Selected)?.Build.FilePath ?? _selectedPath;
        _ = LoadAsync(reset: true);
    }

    /// <summary>
    /// Loads the next builds and appends them to the list.
    /// </summary>
    public void LoadMore()
    {
        if (!_hasMore || _isLoading)
        {
            return;
        }

        _ = LoadAsync(reset: false);
    }

    private void SetLoading(bool value)
    {
        _isLoading = value;
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(ShowSkeleton)));
    }

    private async Task LoadAsync(bool reset)
    {
        var version = reset ? ++_loadVersion : _loadVersion;
        SetLoading(true);
        var skip = reset ? 0 : Builds.Count;

        List<Build> builds;
        try
        {
            builds = await _buildService.GetAsync(skip, BuildService.DefaultRecentCount);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            builds = [];
        }

        if (version != _loadVersion)
        {
            return;
        }

        if (reset)
        {
            Builds.Clear();
        }

        _hasMore = builds.Count == BuildService.DefaultRecentCount;

        foreach (var build in builds)
        {
            Builds.Add(new BuildConfigurationViewModel(build)
            {
                Selected = !string.IsNullOrEmpty(_selectedPath) && build.FilePath == _selectedPath,
            });
        }

        SetLoading(false);

        if (reset)
        {
            BuildsReloaded?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Updates the selected build without raising the selection event.
    /// </summary>
    /// <param name="buildPath">The build path.</param>
    public void SetSelected(string buildPath)
    {
        _selectedPath = buildPath;
        foreach (var build in Builds)
        {
            build.Selected = !string.IsNullOrEmpty(buildPath) && build.Build.FilePath == buildPath;
        }
    }

    /// <summary>
    /// Selects the specified build.
    /// </summary>
    /// <param name="build">The build.</param>
    public void Select(BuildConfigurationViewModel viewModel)
    {
        foreach (var build in Builds)
        {
            build.Selected = false;
        }

        viewModel.Selected = true;
        _selectedPath = viewModel.Build.FilePath;
        BuildSelected?.Invoke(this, viewModel.Build);
    }

    #endregion
}