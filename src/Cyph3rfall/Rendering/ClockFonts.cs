using System.Windows.Media;

namespace Cyph3rfall.Rendering;

/// <summary>Resolve the saved preference without replacing it when a font is missing.</summary>
internal sealed class ClockFonts
{
    public const string Default = "Gill Sans MT";
    private static readonly string[] Fallbacks = [Default, "Gill Sans Nova", "Segoe UI", "Arial"];
    private static readonly Lazy<ClockFonts> Catalog = new(() =>
        new ClockFonts(Fonts.SystemFontFamilies.Select(f => f.Source)));
    public static ClockFonts Installed => Catalog.Value;

    private readonly HashSet<string> _names;
    private readonly string _fallback;
    public IReadOnlyList<string> Names { get; }

    internal ClockFonts(IEnumerable<string> names)
    {
        _names = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        Names = _names.OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        _fallback = Fallbacks.Select(Find).FirstOrDefault(name => name != null)
            ?? Names.FirstOrDefault() ?? "Arial";
    }

    public string? Find(string? preference) =>
        preference != null && _names.TryGetValue(preference, out var name) ? name : null;

    public string Resolve(string? preference) => Find(preference) ?? _fallback;
}
