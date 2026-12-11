namespace PoeLurker.UI.ViewModels;

using System.Collections.ObjectModel;
using Caliburn.Micro;
using PoeLurker.Core.Models;
using PoeLurker.UI.Models;

public sealed class WaystoneIconsViewModel : PropertyChangedBase
{
    private readonly Player _player;
    private readonly System.Action _save;
    private WaystoneModifier _selectedModifier;
    private WaystoneIcon _selectedIcon = WaystoneIcon.Available[0];
    private string _searchText = string.Empty;

    public WaystoneIconsViewModel(Player player, System.Action save)
    {
        _player = player;
        _save = save;
        if (_player.WaystoneIcons == null)
        {
            return;
        }

        foreach (var modifier in WaystoneModifiers.Available)
        {
            if (_player.WaystoneIcons.TryGetValue(modifier.Id, out var id) && WaystoneIcon.Find(id) is { } icon)
            {
                Assignments.Add(new WaystoneIconAssignmentViewModel(modifier, icon, SaveIcon, Remove));
            }
        }
    }

    public ObservableCollection<WaystoneIconAssignmentViewModel> Assignments { get; } = [];

    public IEnumerable<WaystoneModifier> AvailableModifiers
    {
        get
        {
            var search = SearchText.Trim();
            return WaystoneModifiers.Available.Where(modifier =>
                Assignments.All(assignment => assignment.Modifier != modifier)
                && (search.Length == 0
                    || modifier.Label.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || modifier.Description.Contains(search, StringComparison.OrdinalIgnoreCase)));
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value ?? string.Empty))
            {
                NotifyOfPropertyChange(nameof(AvailableModifiers));
            }
        }
    }

    public IReadOnlyList<WaystoneIcon> Icons => WaystoneIcon.Available;

    public WaystoneModifier SelectedModifier
    {
        get => _selectedModifier;
        set
        {
            if (Set(ref _selectedModifier, value))
            {
                NotifyOfPropertyChange(nameof(CanAdd));
            }
        }
    }

    public WaystoneIcon SelectedIcon
    {
        get => _selectedIcon;
        set
        {
            if (Set(ref _selectedIcon, value))
            {
                NotifyOfPropertyChange(nameof(CanAdd));
            }
        }
    }

    public bool CanAdd => SelectedModifier != null && SelectedIcon?.CanAssign == true;

    public void Add()
    {
        if (!CanAdd)
        {
            return;
        }

        var modifier = SelectedModifier;
        SaveIcon(modifier.Id, SelectedIcon);
        Assignments.Add(new WaystoneIconAssignmentViewModel(modifier, SelectedIcon, SaveIcon, Remove));
        SelectedModifier = null;
        SearchText = string.Empty;
        NotifyOfPropertyChange(nameof(AvailableModifiers));
    }

    private void Remove(WaystoneIconAssignmentViewModel assignment)
    {
        if (Assignments.Contains(assignment))
        {
            SaveIcon(assignment.Modifier.Id, null);
            Assignments.Remove(assignment);
            NotifyOfPropertyChange(nameof(AvailableModifiers));
        }
    }

    private void SaveIcon(string modifierId, WaystoneIcon icon)
    {
        var icons = new Dictionary<string, string>(_player.WaystoneIcons ?? []);
        if (icon == null)
        {
            icons.Remove(modifierId);
        }
        else
        {
            icons[modifierId] = icon.Id;
        }

        _player.WaystoneIcons = icons;
        _save();
    }
}

public sealed class WaystoneIconAssignmentViewModel(
    WaystoneModifier modifier,
    WaystoneIcon icon,
    Action<string, WaystoneIcon> save,
    Action<WaystoneIconAssignmentViewModel> remove) : PropertyChangedBase
{
    private WaystoneIcon _selectedIcon = icon;

    public WaystoneModifier Modifier { get; } = modifier;

    // Retain a saved icon for display even when the picker no longer offers it.
    public IReadOnlyList<WaystoneIcon> Icons { get; } = icon.CanAssign ? WaystoneIcon.Available : [.. WaystoneIcon.Available, icon];

    public void Remove() => remove(this);

    public WaystoneIcon SelectedIcon
    {
        get => _selectedIcon;
        set
        {
            if (value?.CanAssign == true && value != _selectedIcon)
            {
                save(Modifier.Id, value);
                Set(ref _selectedIcon, value);
            }
        }
    }
}
