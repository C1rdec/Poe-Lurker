namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;

public sealed class ItemInspectionStreamViewModel : Screen
{
    public ItemInspectionContent Inspection { get; } = new();

    protected override Task OnDeactivateAsync(bool close, CancellationToken cancellationToken)
    {
        if (close)
        {
            Inspection.Clear();
        }

        return base.OnDeactivateAsync(close, cancellationToken);
    }
}
