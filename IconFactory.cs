using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TransformerSizing
{
    /// <summary>Draws the ribbon icon in code so the project needs no image files.</summary>
    internal static class IconFactory
    {
        public static BitmapSource Create(int size)
        {
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                var background = new SolidColorBrush(Color.FromRgb(0x1F, 0x6F, 0xB2));
                dc.DrawRoundedRectangle(background, null, new Rect(0, 0, size, size), size * 0.18, size * 0.18);

                var text = new FormattedText(
                    size >= 24 ? "kVA" : "T",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Semibold"),
                    size >= 24 ? size * 0.36 : size * 0.7,
                    Brushes.White,
                    1.0);

                dc.DrawText(text, new Point((size - text.Width) / 2, (size - text.Height) / 2));
            }

            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
