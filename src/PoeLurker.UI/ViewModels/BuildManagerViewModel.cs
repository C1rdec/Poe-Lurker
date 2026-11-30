//-----------------------------------------------------------------------
// <copyright file="BuildManagerViewModel.cs" company="Wohs Inc.">
//     Copyright © Wohs Inc.
// </copyright>
//-----------------------------------------------------------------------

namespace PoeLurker.UI.ViewModels;

using System.Collections.ObjectModel;

/// <summary>
/// Class BuildManagerViewModel.
/// Implements the <see cref="Caliburn.Micro.PropertyChangedBase" />.
/// </summary>
/// <seealso cref="Caliburn.Micro.PropertyChangedBase" />
public class BuildManagerViewModel : Caliburn.Micro.PropertyChangedBase
{
    #region Fields

    private ObservableCollection<BuildConfigurationViewModel> _configurations;
    private bool _skipOpen;
    private bool _isFlyoutOpen;
    private BuildConfigurationViewModel _selectedConfiguration;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="BuildManagerViewModel" /> class.
    /// </summary>
    public BuildManagerViewModel()
    {
        _configurations = new ObservableCollection<BuildConfigurationViewModel>();
    }

    #endregion

    #region Properties

    /// <summary>
    /// Gets or sets a value indicating whether this instance is flyout open.
    /// </summary>
    public bool IsFlyoutOpen
    {
        get
        {
            return _isFlyoutOpen;
        }

        set
        {
            _isFlyoutOpen = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets the selected configuration.
    /// </summary>
    public BuildConfigurationViewModel SelectedConfiguration
    {
        get
        {
            return _selectedConfiguration;
        }

        set
        {
            _selectedConfiguration = value;
            NotifyOfPropertyChange();
        }
    }

    /// <summary>
    /// Gets or sets the path of building code.
    /// </summary>
    /// <value>The path of building code.</value>
    public string PathOfBuildingCode { get; set; }

    /// <summary>
    /// Gets the c onfigurations.
    /// </summary>
    /// <value>The configurations.</value>
    public ObservableCollection<BuildConfigurationViewModel> Configurations
    {
        get
        {
            return _configurations;
        }

        private set
        {
            _configurations = value;
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Opens the specified configuration.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    public void Open(BuildConfigurationViewModel configuration)
    {
        if (_skipOpen)
        {
            _skipOpen = false;
            return;
        }

        IsFlyoutOpen = true;
        SelectedConfiguration = configuration;
    }

    #endregion
}
