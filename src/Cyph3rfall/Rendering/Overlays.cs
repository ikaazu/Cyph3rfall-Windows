using System.Windows.Media.Imaging;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Cyph3rfall.Rendering;

public sealed partial class RainCanvas
{
    public bool IsPrimary { get; set; } = true;
    public bool QuickPreview { get; set; }
    private double _time;
    private static readonly ColorPreset[] Cycle = [ColorPreset.Red, ColorPreset.Orange,
        ColorPreset.Amber, ColorPreset.MatrixGreen, ColorPreset.Cyan, ColorPreset.Blue,
        ColorPreset.Purple, ColorPreset.Pink];

    private (Color Trail, Color Head) Palette()
    {
        var preset = Settings.ColorPreset;
        if (!Settings.Spectrafall)
            return (ColorPresetPalette.Foreground(preset), ColorPresetPalette.Head(preset));

        int start = Array.IndexOf(Cycle, preset);
        double phase = _time * (QuickPreview ? 8 : 1) / (Settings.SpectrafallSpeed switch
            { 0 => 90, 2 => 20, _ => 45 });
        int i = (int)phase;
        var from = i == 0 ? preset : Cycle[(start + i) % Cycle.Length];
        var to = Cycle[(start + i + 1) % Cycle.Length];
        byte Mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * (phase - i));
        Color Blend(Color a, Color b) => Color.FromRgb(Mix(a.R,b.R),Mix(a.G,b.G),Mix(a.B,b.B));
        return (Blend(ColorPresetPalette.Foreground(from),ColorPresetPalette.Foreground(to)),
            Blend(ColorPresetPalette.Head(from),ColorPresetPalette.Head(to)));
    }

    // The whole block moves together. Different periods keep the path from
    // repeating every few minutes. Limit travel on ultrawide displays.
    internal static Point ClockCenter(double width, double height, double seconds) => new(
        width * .5 + Math.Min(18, width * .0045) * Math.Sin(Math.Tau * seconds / 660),
        height * .22 + Math.Min(12, height * .0055) * Math.Sin(Math.Tau * seconds / 780));

    // Match the Mac clock's two shades, including interpolated Spectrafall colors.
    internal static (Color Time, Color Date) ClockColors(
        (Color Trail, Color Head) palette, bool match, bool translucent)
    {
        Color time = match ? palette.Head : Colors.White;
        Color date = match ? palette.Trail : Colors.White;
        if (translucent)
        {
            time.A = match ? (byte)209 : (byte)166;
            date.A = 166;
        }
        return (time,date);
    }

    private DrawingGroup? _clockDrawing;
    private (string Time, string Date, string Font, double Size, double Dpi,
        double Width, double Height, Color TimeColor, Color DateColor) _clockKey;

    private void DrawOverlay(DrawingContext dc)
    {
        var s = Settings;
        if (s.PrimaryDisplayOnly && !IsPrimary || !(s.MessageEnabled || s.ShowClock || s.ShowDate)) return;
        var palette = Palette();
        var now = DateTime.Now;
        var center = ClockCenter(ActualWidth, ActualHeight, _time);
        var colors = ClockColors(palette, s.ClockColorTiedToPreset, s.TranslucentClock);

        FormattedText Line(string text, string font, double em, Color color) =>
            new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(font),
                Math.Max(1,em), new SolidColorBrush(color), _dpi.PixelsPerDip);

        if (s.ShowClock || s.ShowDate)
        {
            // Reuse shaped text and its layout while only the position changes.
            string timeText = s.ShowClock ? now.ToString("t") : "";
            string dateText = s.ShowDate ? now.ToString("D") : "";
            var key = (timeText,dateText,s.ClockFont,s.ClockSize,_dpi.PixelsPerDip,
                ActualWidth,ActualHeight,colors.Time,colors.Date);
            if (_clockDrawing == null || _clockKey != key)
            {
                string font = ClockFonts.Installed.Resolve(s.ClockFont);
                var time = s.ShowClock ? Line(timeText,font,s.ClockSize,colors.Time) : null;
                var date = s.ShowDate ? Line(dateText,font,s.ClockSize * .39,colors.Date) : null;
                double gap = time != null && date != null ? s.ClockSize * .035 : 0;
                double height = (time?.Height ?? 0) + gap + (date?.Height ?? 0);
                double width = Math.Max(time?.Width ?? 0, date?.Width ?? 0);
                double scale = Math.Min(1, Math.Min(ActualHeight * .2 / height, ActualWidth * .83 / Math.Max(1,width)));
                var drawing = new DrawingGroup { Transform = new ScaleTransform(scale,scale) };
                using (var context = drawing.Open())
                {
                    if (time != null) context.DrawText(time,new Point(-time.Width / 2,-height / 2));
                    if (date != null) context.DrawText(date,new Point(-date.Width / 2,height / 2 - date.Height));
                }
                drawing.Freeze();
                _clockDrawing = drawing;
                _clockKey = key;
            }
            dc.PushTransform(new TranslateTransform(center.X,center.Y));
            dc.DrawDrawing(_clockDrawing);
            dc.Pop();
        }
        if (MessageRow is { Lit: > 0 } row)
            DrawMessage(dc, row, palette);
    }

    private Geometry[] _letters = [];
    private (GlyphRaster Mask, Int32Rect Bounds)[] _letterHalos = [];

    private (GlyphRaster, Int32Rect) LetterHalo(Geometry shape)
    {
        var bounds = shape.Bounds;
        if (bounds.IsEmpty) return (GlyphRaster.FromPbgra32(new byte[4], 1), Int32Rect.Empty);
        int x = (int)Math.Floor(bounds.Left), y = (int)Math.Floor(bounds.Top);
        int side = (int)Math.Ceiling(Math.Max(bounds.Right - x, bounds.Bottom - y));
        int radius = (int)Math.Ceiling(12 * _dpi.DpiScaleY);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(-x, -y));
            dc.DrawGeometry(Brushes.White, null, shape);
            dc.Pop();
        }
        var image = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        var pixels = new byte[side * side * 4];
        image.CopyPixels(pixels, side * 4, 0);
        int width = side + 2 * radius;
        return (GlyphAtlas.Blur(GlyphRaster.FromPbgra32(pixels, side), side, radius),
            new Int32Rect(x - radius, y - radius, width, width));
    }

    private double PrepareMessage(RainMessage row, double offset, double step, double cell)
    {
        FormattedText Shape(string value) => new(value, CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, MonoTypeface, cell * .85, Brushes.White, 1);
        // The atlas draws from the left origin. Center that origin on each track.
        double shift = (step - Shape("M").Width) / 2;
        _letters = new Geometry[row.Letters.Length];
        for (int i = 0; i < row.Letters.Length; i++)
        {
            var text = Shape(row.Letters[i]);
            double center = offset + (row.First + i + .5) * step;
            var glyph = text.BuildGeometry(new Point(Math.Round(center - text.Width / 2), row.Y - text.Height / 2));
            glyph.Freeze();
            _letters[i] = glyph;
        }
        _letterHalos = _letters.Select(LetterHalo).ToArray();
        return shift;
    }

    private void DrawMessage(DrawingContext dc, RainMessage row, (Color Trail, Color Head) palette)
    {
        double a = row.Alpha;
        var ink = new SolidColorBrush(a > .5 ? palette.Head : palette.Trail)
            { Opacity = a > .5 ? a : Math.Min(1, a * 1.4) };
        dc.PushTransform(new ScaleTransform(1 / _dpi.DpiScaleX, 1 / _dpi.DpiScaleY));
        for (int i = 0; i < _letters.Length; i++)
        {
            if ((row.Lit & (1u << i)) == 0) continue;
            dc.DrawGeometry(ink, null, _letters[i]);
        }
        dc.Pop();
    }
}
