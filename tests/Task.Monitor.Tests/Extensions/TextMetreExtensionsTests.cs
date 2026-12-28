using System.Drawing;
using System.Globalization;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Configuration;
using Task.Monitor.Extensions;
using Task.Monitor.System.Configuration;

namespace Task.Monitor.Tests.Extensions;

public sealed class TextMetreExtensionsTests
{
    private static Theme StatusTheme()
    {
        Theme theme = new(new ConfigSection("theme-test"));

        theme.StatusOk      = ConsolePalette.Green;
        theme.StatusWarning = ConsolePalette.Yellow;
        theme.StatusError   = ConsolePalette.Red;

        return theme;
    }

    [Theory]
    [InlineData(0.0,        "0")]
    [InlineData(0.00001,    "0.1")]
    [InlineData(0.04,       "4")]
    [InlineData(0.235,      "23.5")]
    [InlineData(0.3,        "30")]
    [InlineData(1.0,        "100")]
    [InlineData(1.2,        "100")]
    [InlineData(-0.5,       "0")]
    [InlineData(double.NaN, "0")]
    public void ToMetrePercentage_Is_From_0_To_100(double ratio, string percentage)
    {
        // Any load is more than 0, so its bar shows a cell. Values outside 0-1 are held to the ends.
        Assert.Equal(percentage, ratio.ToMetrePercentage());
    }

    [Fact]
    public void ToMetrePercentage_Is_Written_The_Same_Way_In_Every_Language()
    {
        CultureInfo original = CultureInfo.CurrentCulture;

        try {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            Assert.Equal("23.5", 0.235.ToMetrePercentage());
        }
        finally {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData(0.0,  "ok")]
    [InlineData(0.49, "ok")]
    [InlineData(0.5,  "warning")]
    [InlineData(0.84, "warning")]
    [InlineData(0.85, "error")]
    [InlineData(1.0,  "error")]
    public void ToTextMetreColour_Follows_The_Load_Thresholds(double ratio, string status)
    {
        Theme theme = StatusTheme();

        Color expected = status switch {
            "ok"      => theme.StatusOk,
            "warning" => theme.StatusWarning,
                    _ => theme.StatusError
        };

        Assert.Equal(expected, ratio.ToTextMetreColour(theme));
    }
}
