using System.Drawing;
using System.Globalization;
using Task.Monitor.Configuration;
using Task.Monitor.System.Controls.ListView;

namespace Task.Monitor.Extensions;

public static class TextMetreExtensions
{
    public const int TextMetreCells = 10;

    private const double MidLoadThreshold  = 0.5;
    private const double HighLoadThreshold = 0.85;
    private const double MinPercentage     = 0.1;

    public static void StyleAsTextMetre(this ListViewSubItem cell, Color colour, Theme theme)
    {
        cell.ForegroundColor = colour;
        cell.BackgroundColor = theme.MetreBackground;
    }

    public static string ToMetrePercentage(this double ratio)
    {
        double percentage = double.IsNaN(ratio) ? 0.0 : Math.Clamp(ratio, 0.0, 1.0) * 100.0;

        // A load too small for one decimal place still has to show as a load.
        if (percentage > 0.0) {
            percentage = Math.Max(percentage, MinPercentage);
        }

        return percentage.ToString("0.#", CultureInfo.InvariantCulture);
    }

    public static Color ToTextMetreColour(this double ratio, Theme theme) => ratio switch {
        >= HighLoadThreshold => theme.StatusError,
        >= MidLoadThreshold  => theme.StatusWarning,
                           _ => theme.StatusOk
    };
}
