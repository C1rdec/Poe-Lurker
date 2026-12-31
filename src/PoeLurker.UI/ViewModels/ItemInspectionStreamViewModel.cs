namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;
using PoeLurker.Core.Services;
using PoeLurker.UI.Views;

public sealed class ItemInspectionStreamViewModel : Screen
{
    private readonly SettingsService _settings;

    public ItemInspectionStreamViewModel(SettingsService settings)
    {
        _settings = settings;
    }

    public ItemInspectionContent Inspection { get; } = new();

    protected override Task OnActivatedAsync(CancellationToken cancellationToken)
    {
        _settings.AffixLensEnabledChanged += OnAffixLensEnabledChanged;
        Inspection.RefreshSessionActions();
        return base.OnActivatedAsync(cancellationToken);
    }

    protected override void OnViewAttached(object view, object context)
    {
        base.OnViewAttached(view, context);
        if (view is ItemInspectionStreamView window)
        {
            window.RestorePlacement(_settings);
        }
    }

    protected override Task OnDeactivateAsync(bool close, CancellationToken cancellationToken)
    {
        _settings.AffixLensEnabledChanged -= OnAffixLensEnabledChanged;
        if (close)
        {
            Inspection.DetachSession();
            Inspection.Clear();
        }

        return base.OnDeactivateAsync(close, cancellationToken);
    }

    private void OnAffixLensEnabledChanged(object sender, EventArgs e) =>
        Execute.OnUIThread(Inspection.RefreshSessionActions);
}
