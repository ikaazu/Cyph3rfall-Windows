using System.Globalization;

namespace Cyph3rfall.Rendering;

internal sealed class RainMessage
{
    public const int Limit = 30;
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        string text = value.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').ToUpperInvariant();
        if (text.Length <= Limit) return text;
        int[] offsets = StringInfo.ParseCombiningCharacters(text);
        return offsets.Length <= Limit ? text : text[..offsets[Limit]];
    }

    public string[] Letters { get; }
    public int First { get; }
    public double Y { get; }
    public uint Lit { get; private set; }
    public double Alpha { get; private set; } = 1;
    private readonly double _radius;
    private readonly uint _full;
    private double _cooldown;

    public RainMessage(string text, int columns, double height, double cell)
    {
        string phrase = Normalize(text).Trim();
        int[] offsets = StringInfo.ParseCombiningCharacters(phrase);
        Letters = new string[offsets.Length];
        for (int i = 0; i < offsets.Length; i++)
            Letters[i] = StringInfo.GetNextTextElement(phrase, offsets[i]);
        First = (columns - Letters.Length + 1) / 2;
        Y = height * 2 / 3;
        _radius = cell * 1.2;
        _full = (1u << Letters.Length) - 1;
    }

    public bool Contains(int column) => (uint)(column - First) < Letters.Length;

    public void Cross(int column, double before, double after)
    {
        // Test the whole downward step before a stream wraps off screen.
        if (_cooldown == 0 && Contains(column) && before < Y + _radius && after > Y - _radius)
            Lit |= 1u << (column - First);
    }

    public void Advance(double seconds)
    {
        if (_cooldown > 0)
        {
            _cooldown = Math.Max(0, _cooldown - seconds);
            if (_cooldown == 0) Alpha = 1;
        }
        else if (Lit != 0 && Lit == _full)
        {
            Alpha = Math.Max(0, Alpha - seconds * .35);
            if (Alpha == 0)
            {
                Lit = 0;
                _cooldown = 8;
            }
        }
    }
}
