using System.Drawing;
using System.Windows;
using System.Windows.Forms;

namespace MemoDesk.App.Services;

public static class ScreenBoundsHelper
{
    public static (double Left, double Top, double Width, double Height) EnsureVisibleOnScreen(
        double? desiredLeft,
        double? desiredTop,
        double desiredWidth,
        double desiredHeight)
    {
        var width = Math.Clamp(desiredWidth, 260, 900);
        var height = Math.Clamp(desiredHeight, 180, 900);

        if (desiredLeft.HasValue && desiredTop.HasValue)
        {
            var rect = new Rectangle(
                (int)Math.Round(desiredLeft.Value),
                (int)Math.Round(desiredTop.Value),
                (int)Math.Round(width),
                (int)Math.Round(height));

            foreach (var screen in Screen.AllScreens)
            {
                var inter = Rectangle.Intersect(screen.WorkingArea, rect);
                if (inter.Width >= 80 && inter.Height >= 50)
                {
                    return (desiredLeft.Value, desiredTop.Value, width, height);
                }
            }
        }

        // Fallback to primary screen working area (centered-right cascade)
        var primary = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        var safeLeft = Math.Max(primary.Left + 24, primary.Right - width - 48);
        var safeTop = primary.Top + 48;
        return (safeLeft, safeTop, width, height);
    }
}
