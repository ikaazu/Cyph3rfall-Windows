namespace Cyph3rfall.Rendering;

/// <summary>Converts WPF device-independent dimensions into framebuffer pixels.</summary>
public readonly record struct RenderPixelSize(int Width, int Height)
{
    public static RenderPixelSize FromDips(
        double width,
        double height,
        double dpiScaleX,
        double dpiScaleY)
    {
        if (!double.IsFinite(width) || width < 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (!double.IsFinite(height) || height < 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (!double.IsFinite(dpiScaleX) || dpiScaleX <= 0) throw new ArgumentOutOfRangeException(nameof(dpiScaleX));
        if (!double.IsFinite(dpiScaleY) || dpiScaleY <= 0) throw new ArgumentOutOfRangeException(nameof(dpiScaleY));

        return new RenderPixelSize(
            Math.Max(1, (int)Math.Ceiling(width * dpiScaleX)),
            Math.Max(1, (int)Math.Ceiling(height * dpiScaleY)));
    }
}
