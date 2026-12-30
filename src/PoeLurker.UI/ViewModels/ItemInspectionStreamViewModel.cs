namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;
using PoeLurker.Core.Services;
using PoeLurker.UI.Views;

public sealed class ItemInspectionStreamViewModel : Screen
{
    private readonly SettingsService _settings;
    private readonly bool _resetPosition;

    public ItemInspectionStreamViewModel(SettingsService settings, bool resetPosition)
    {
        _settings = settings;
        _resetPosition = resetPosition;
    }

    public ItemInspectionContent Inspection { get; } = new();

    protected override Task OnActivatedAsync(CancellationToken cancellationToken)
    {
        _settings.AffixLensEnabledChanged += OnModeChanged;
        _settings.AffixLensStreamerModeChanged += OnModeChanged;
        OnModeChanged(this, EventArgs.Empty);
        return base.OnActivatedAsync(cancellationToken);
    }

    protected override void OnViewAttached(object view, object context)
    {
        base.OnViewAttached(view, context);
        if (view is ItemInspectionStreamView window)
        {
            window.RestorePlacement(_settings, _resetPosition);
        }
    }

    protected override Task OnDeactivateAsync(bool close, CancellationToken cancellationToken)
    {
        _settings.AffixLensEnabledChanged -= OnModeChanged;
        _settings.AffixLensStreamerModeChanged -= OnModeChanged;
        if (close)
        {
            Inspection.DetachSession();
            Inspection.Clear();
        }

        return base.OnDeactivateAsync(close, cancellationToken);
    }

    private void OnModeChanged(object sender, EventArgs e) => Execute.OnUIThread(() =>
        Inspection.IsStreamerMode = _settings.AffixLensEnabled && _settings.AffixLensStreamerMode);
}
