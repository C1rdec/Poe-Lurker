using Caliburn.Micro;
using PoeLurker.Core.Models;
using PoeLurker.Patreon.Models;
using PoeLurker.Patreon.Services;
using PoeLurker.UI.Models;

namespace PoeLurker.UI.ViewModels;

public class WaystoneViewModel : PropertyChangedBase
{
    private readonly string[] _damageAffixes;
    private readonly string[] _dangerousAffixes;
    private readonly string[] _curseAffixes;
    private readonly IReadOnlyList<WaystoneModifier> _customModifiers = [];
    private IReadOnlyList<WaystoneOverlayIcon> _customIcons = [];
    private double _contentScale = 1;

    public WaystoneViewModel(Map map, string clipboardText = null)
        : this(map.DamageAffixes.Select(affix => affix.Text).ToArray(),
               map.DangerousAffixes.Select(affix => affix.Text).ToArray(),
               map.CurseAffixes.Select(affix => affix.Text).ToArray())
    {
        if (map.IsWaystone && map.Affixes != null)
        {
            _customModifiers = WaystoneModifiers.Detect(map.Affixes.Select(affix => affix.ActualValue), clipboardText);
        }
    }

    internal WaystoneViewModel(string[] damageAffixes, string[] dangerousAffixes, string[] curseAffixes)
    {
        _damageAffixes = damageAffixes;
        _dangerousAffixes = dangerousAffixes;
        _curseAffixes = curseAffixes;
    }

    public double ContentScale
    {
        get => _contentScale;
        internal set => Set(ref _contentScale, value);
    }

    public bool TemporalChain => _curseAffixes.Any(text => text.Contains("Temporal Chains"));

    public IReadOnlyList<WaystoneOverlayIcon> CustomIcons
    {
        get => _customIcons;
        internal set => Set(ref _customIcons, value);
    }

    internal void ApplyCustomIcons(Player player)
    {
        var icons = player?.WaystoneIcons;
        CustomIcons = icons == null || icons.Count == 0 ? [] : _customModifiers
            .Where(modifier => icons.ContainsKey(modifier.Id))
            .GroupBy(modifier => WaystoneIcon.Find(icons[modifier.Id]))
            .Where(group => group.Key != null)
            .Select(group => new WaystoneOverlayIcon(group.Key.Data, string.Join(Environment.NewLine, group.Select(modifier => modifier.Label))))
            .ToArray();
    }

    public bool ElementalWeakness => _curseAffixes.Any(text => text.Contains("Elemental Weakness"));

    public bool Vulnerability => _curseAffixes.Any(text => text.Contains("Vulnerability"));

    public bool Enfeeble => _curseAffixes.Any(text => text.Contains("Enfeeble"));

    public bool ReflectElemental => _dangerousAffixes.Any(text => text.Contains("Elemental Damage"));

    public bool ReflectPhysical => _dangerousAffixes.Any(text => text.Contains("Physical Damage"));

    public bool BothReflect => ReflectElemental && ReflectPhysical;

    public bool FireDamage => _damageAffixes.Any(text => text.Contains("Fire"));

    public bool ColdDamage => _damageAffixes.Any(text => text.Contains("Cold"));

    public bool LightningDamage => _damageAffixes.Any(text => text.Contains("Lightning"));

    public bool ChaosDamage => _damageAffixes.Any(text => text.Contains("Chaos"));

    public bool Damage => _damageAffixes.Contains(AffixService.DamageText);

    public bool Critical => _damageAffixes.Any(text => text.Contains("Critical"));

    public bool Safe => _damageAffixes.Length == 0;

    public bool CritOrDamage => Damage || Critical;

    public bool NoElemental => !(Safe || FireDamage || ColdDamage || LightningDamage || ChaosDamage);

    public bool HasCurse => _curseAffixes.Length > 0;
}

public sealed record WaystoneOverlayIcon(string Data, string Tooltip);
