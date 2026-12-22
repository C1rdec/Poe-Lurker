namespace PoeLurker.UI.ViewModels;

using Caliburn.Micro;
using PoeLurker.Patreon.Services;

public class WaystoneTutorialViewModel : PropertyChangedBase
{
    private const string CriticalModifier = "Monsters have increased Critical Hit Chance";

    private static readonly string[][] DamageExamples =
    [
        ["Monsters deal extra Fire Damage", CriticalModifier],
        ["Monsters deal extra Cold Damage", AffixService.DamageText],
        ["Monsters deal extra Lightning Damage", "Monsters deal extra Chaos Damage"],
        [AffixService.DamageText, CriticalModifier],
    ];

    private static readonly string[][] CurseExamples =
    [
        ["Players are cursed with Temporal Chains"],
        ["Players are cursed with Elemental Weakness"],
        ["Players are cursed with Vulnerability", "Players are cursed with Enfeeble"],
        ["Players are cursed with Temporal Chains", "Players are cursed with Elemental Weakness"],
    ];

    private int _damageIndex;
    private int _curseIndex;

    public WaystoneTutorialViewModel(double contentScale, bool isCompact = false)
    {
        IsCompact = isCompact;
        Preview = CreatePreview(contentScale);
    }

    public bool IsCompact { get; }

    public WaystoneViewModel Preview { get; private set; }

    public IEnumerable<string> AffectedModifiers => DamageExamples[_damageIndex]
        .Select(modifier => modifier == AffixService.DamageText ? "Monsters deal increased Damage" : modifier)
        .Concat(CurseExamples[_curseIndex])
        .Select(modifier => IsCompact ? modifier
            .Replace("Monsters deal extra ", "Extra ")
            .Replace("Monsters deal increased ", "Increased ")
            .Replace("Monsters have increased ", "Increased ")
            .Replace("Players are cursed with ", "") : modifier);

    public void GenerateNewScenario()
    {
        _damageIndex = NextIndex(_damageIndex, DamageExamples.Length);
        _curseIndex = NextIndex(_curseIndex, CurseExamples.Length);
        Preview = CreatePreview(Preview.ContentScale);
        NotifyOfPropertyChange(nameof(Preview));
        NotifyOfPropertyChange(nameof(AffectedModifiers));
    }

    private WaystoneViewModel CreatePreview(double contentScale)
        => new(DamageExamples[_damageIndex], [], CurseExamples[_curseIndex]) { ContentScale = contentScale };

    private static int NextIndex(int current, int count)
        => (current + Random.Shared.Next(1, count)) % count;
}
