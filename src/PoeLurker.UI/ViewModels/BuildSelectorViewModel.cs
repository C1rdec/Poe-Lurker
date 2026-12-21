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
    private readonly Func<string, CancellationToken, Task> _importGuide;
    private readonly Func<Build, Task> _deleteBuild;
    private CancellationTokenSource _importCancellation;
    private string _importUrl = string.Empty;
    private string _importStatus;
    private bool _isImportPanelOpen;
    private bool _hasMore = true;
    private bool _isLoading;
    private int _loadVersion;
    private string _searchText = string.Empty;
    private string _selectedPath;

    #endregion

    #region Contructors

    /// <summary>
    /// Initializes a new instance of the <see cref="BuildSelectorViewModel"/> class.
    /// </summary>
    /// <param name="buildService">The build service.</param>
    public BuildSelectorViewModel(BuildService buildService, string activeBuildPath, Func<string, CancellationToken, Task> importGuide, Func<Build, Task> deleteBuild)
    {
        _buildService = buildService;
        _importGuide = importGuide;
        _deleteBuild = deleteBuild;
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
    /// Gets or sets the build name search text.
    /// </summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value)
            {
                return;
            }

            _searchText = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(SearchText)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSearching)));
            _ = LoadAsync(reset: true, clearResults: true);
        }
    }

    /// <summary>
    /// Gets a value indicating whether a build name filter is active.
    /// </summary>
    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

    public bool CanShowMobalyticsImport => PoeApplicationContext.Poe2;

    public bool IsImportPanelVisible => CanShowMobalyticsImport && _isImportPanelOpen;

    public void ToggleImportPanel()
    {
        _isImportPanelOpen = !_isImportPanelOpen;
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsImportPanelVisible)));
    }

    public bool IsImporting => _importCancellation != null;

    public bool CanImportMobalytics => CanShowMobalyticsImport && !IsImporting && !string.IsNullOrWhiteSpace(ImportUrl);

    public string ImportUrl
    {
        get => _importUrl;
        set
        {
            if (_importUrl == value)
            {
                return;
            }

            _importUrl = value;
            NotifyImportState();
        }
    }

    public string ImportStatus
    {
        get => _importStatus;
        private set
        {
            _importStatus = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(ImportStatus)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(HasImportStatus)));
        }
    }

    public bool HasImportStatus => !string.IsNullOrEmpty(ImportStatus);

    public async Task ImportMobalytics()
    {
        if (!CanImportMobalytics) return;
        using var cancellation = new CancellationTokenSource();
        _importCancellation = cancellation;
        NotifyImportState();
        ImportStatus = "Importing guide…";
        try
        {
            await _importGuide(ImportUrl, cancellation.Token);
            ImportUrl = string.Empty;
            ImportStatus = string.Empty;
            if (_isImportPanelOpen)
            {
                ToggleImportPanel();
            }
        }
        catch (OperationCanceledException)
        {
            ImportStatus = "Import canceled.";
        }
        catch (Exception ex)
        {
            ImportStatus = ex.Message;
        }
        finally
        {
            _importCancellation = null;
            NotifyImportState();
        }
    }

    public void CancelImport() => _importCancellation?.Cancel();

    private void NotifyImportState()
    {
        foreach (var name in new[] { nameof(ImportUrl), nameof(IsImporting), nameof(CanImportMobalytics) })
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
        }
    }

    public bool IsNoBuildSelected => string.IsNullOrEmpty(_selectedPath);

    /// <summary>
    /// Gets a value indicating whether the search returned no builds.
    /// </summary>
    public bool ShowNoSearchResults => IsSearching && !_isLoading && Builds.Count == 0;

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
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CanShowMobalyticsImport)));
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsImportPanelVisible)));
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CanImportMobalytics)));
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
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(ShowNoSearchResults)));
    }

    private async Task LoadAsync(bool reset, bool clearResults = false)
    {
        var version = reset ? ++_loadVersion : _loadVersion;
        if (clearResults)
        {
            Builds.Clear();
        }

        SetLoading(true);
        var skip = reset ? 0 : Builds.Count;

        List<Build> builds;
        try
        {
            builds = await _buildService.GetAsync(skip, BuildService.DefaultRecentCount, SearchText);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            builds = [];
        }

        if (version != _loadVersion)
        {
            return;
        }

        if (reset && !clearResults)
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

        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsNoBuildSelected)));
    }

    /// <summary>
    /// Selects the specified build.
    /// </summary>
    /// <param name="viewModel">The build configuration.</param>
    public void Select(BuildConfigurationViewModel viewModel)
    {
        SelectBuild(viewModel.Build);
    }

    public Task Remove(BuildConfigurationViewModel viewModel) => _deleteBuild(viewModel.Build);

    public void SelectNoBuild() => SelectBuild(null);

    private void SelectBuild(Build build)
    {
        SetSelected(build?.FilePath);
        if (SearchText == string.Empty)
        {
            // The search box may still have text waiting for its binding delay.
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(SearchText)));
        }
        else
        {
            SearchText = string.Empty;
        }

        BuildSelected?.Invoke(this, build);
    }

    #endregion
}
