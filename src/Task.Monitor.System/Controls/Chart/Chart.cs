using System.Buffers.Text;
using System.Drawing;
using Task.Monitor.Cli.Utils;

namespace Task.Monitor.System.Controls.Chart;

public sealed class Chart : Control
{
    // Unicode offset from U+2800 is a bitmask: dot N occupies bit (N-1), except dots 7/8 = bits 6/7.
    //
    //   0/4     U+0020        plain space     (empty)
    //   1/4  ⣀  U+28C0  0xC0  dots 7,8        (bottom row)
    //   2/4  ⣤  U+28E4  0xE4  dots 3,6,7,8
    //   3/4  ⣶  U+28F6  0xF6  dots 2,3,5,6,7,8
    //   4/4  ⣿  U+28FF  0xFF  all dots        (full)
    private static readonly char[] brailleChars = [' ', '\u28C0', '\u28E4', '\u28F6', '\u28FF'];
    private static readonly char   barChar      = '|';
    private static readonly char   blockChar    = ' ';
    private static readonly char   gridChar     = '.';

    internal const int DefaultScaleWidth = 5;
    
    private double[] data           = [];
    private int      dataHead       = 0;
    private int      dataCount      = 0;
    private double   dataMax        = 0.0;
    private bool     showYAxisScale = true;
    
    private readonly object           dataLock        = new();
    private readonly AnsiScreenBuffer frame           = new();

    private Color? borderBackgroundColour;
    private Color? titleColour;

    public Chart(ISystemTerminal terminal) : base(terminal) { }

    public void Add(double value)
    {
        AddData(value);
        Draw();
    }

    public void AddData(double value)
    {
        lock (dataLock) {
            AddInternal(value);
        }
    }

    private void AddInternal(double value)
    {
        if (data.Length == 0) {
            return;
        }

        if (dataCount < data.Length) {
            data[(dataHead + dataCount) % data.Length] = value;
            dataCount++;
            dataMax = Math.Max(dataMax, value);
        }
        else {
            double evicted = data[dataHead];
            
            data[dataHead] = value;
            dataHead       = (dataHead + 1) % data.Length;

            if (value >= dataMax) {
                dataMax = value;
            }
            else if (evicted >= dataMax) {
                // The peak scrolled off — rescan the buffer for the new maximum.
                dataMax = 0.0;
                for (int i = 0; i < dataCount; i++) {
                    dataMax = Math.Max(dataMax, data[(dataHead + i) % data.Length]);
                }
            }
        }
    }

    public bool AutoScale { get; set; } = true;

    public Color BorderBackgroundColour
    {
        get => borderBackgroundColour ?? BackgroundColour;
        set => borderBackgroundColour = value;
    }

    public override Color BorderColour
    {
        get => BorderForegroundColour;
        set => BorderForegroundColour = value;
    }

    public Color BorderForegroundColour { get; set; } = ConsolePalette.White;

    public void ClearData()
    {
        lock (dataLock) {
            dataHead  = 0;
            dataCount = 0;
            dataMax   = 0.0;

            if (data.Length > 0) {
                Array.Clear(data);
            }
        }
    }

    public Color ColourHigh { get; set; } = ConsolePalette.Red;

    public Color ColourLow { get; set; } = ConsolePalette.DarkGreen;

    public Color ColourMid { get; set; } = ConsolePalette.Yellow;

    public Func<double, string>? CustomYAxisScaleFormatter { get; set; }

    private double DataAt(int i) => data[(dataHead + i) % data.Length];

    private int DataCapacity => Math.Max(0, Width - 2 - ScaleWidth);

    public int DataCount
    {
        get {
            lock (dataLock) {
                return dataCount;
            }
        }
    }

    private string FormatScaleValue(double value, double maxVal)
    {
        if (CustomYAxisScaleFormatter == null) {
            return FormatYScaleCompact(value);
        }
        
        return CustomYAxisScaleFormatter(value);
    }

    public static string FormatYScaleByteRate(double bytesPerSecond)
    {
        if (bytesPerSecond < 1.0) {
            return "0";
        }

        return FormatYScaleScaled(bytesPerSecond, 1024.0, ["", "K", "M", "G", "T"]);
    }

    public static string FormatYScaleCompact(double value)
    {
        if (Math.Abs(value) < 1e-9) {
            return "0";
        }

        if (value >= 1000) {
            return FormatYScaleScaled(value, 1000.0, ["", "k", "M", "G", "T"]);
        }

        if (value >= 100) {
            return $"{value:0}";
        }

        if (value >= 10) {
            return $"{value:0.#}";
        }

        return $"{value:0.##}";
    }

    public static string FormatYScalePercentage(double value)
    {
        int pct = (int)Math.Round(value * 100.0);
        return $"{pct}%";
    }

    private static string FormatYScaleScaled(double value, double step, string[] units)
    {
        int index = 0;

        while (value >= step && index < units.Length - 1) {
            index++;
            value /= step;
        }

        return index == 0 || value >= 100.0
            ? $"{value:0}{units[index]}"
            : $"{value:0.#}{units[index]}";
    }

    public Color GridColour { get; set; } = Color.DarkGray;

    private bool IsYAxisScaleVisible =>ShowYAxisScale && (Height - 2) > 6;

    public string LabelSeries { get; set; } = string.Empty;

    public MetreControlStyle MetreStyle { get; set; } = MetreControlStyle.Dots;

    protected override void OnDraw()
    {
        double[] samples;
        double   snapshotMax;

        lock (dataLock) {
            samples = new double[dataCount];

            for (int i = 0; i < dataCount; i++) {
                samples[i] = DataAt(i);
            }

            snapshotMax = dataMax;
        }

        int chartHeight     = Math.Max(0, Height - 2);
        bool showScale      = ShowYAxisScale && chartHeight > 6;
        int scaleWidth      = showScale ? DefaultScaleWidth : 0;
        int totalInnerWidth = Math.Max(0, Width - 2);
        int chartWidth      = Math.Max(0, totalInnerWidth - scaleWidth);
        int totalSubRows    = chartHeight * 4;
        int sampleCount     = samples.Length;

        double displayScale = AutoScale
            ? (snapshotMax > 0.0 ? 1.0 / snapshotMax : 1.0)
            : 1.0;

        frame.Clear();
        frame.MoveTo(X, Y);
        SetBorderColour();
        frame.Append('\u256D');
        frame.Append('\u2500', totalInnerWidth);
        frame.Append('\u256E');

        for (int row = 0; row < chartHeight; row++) {
            frame.MoveTo(X, Y + 1 + row);
            SetBorderColour();
            frame.Append('\u2502');

            int rowFromBottom = chartHeight - 1 - row;

            for (int col = 0; col < chartWidth; col++) {
                // Samples are right-aligned: the newest sample appears at the rightmost column.
                int sampleIndex = sampleCount - chartWidth + col;

                if (sampleIndex < 0) {
                    frame.SetColour(ForegroundColour, BackgroundColour);
                    frame.Append(' ');
                    continue;
                }

                double value    = Math.Clamp(samples[sampleIndex] * displayScale, 0.0, 1.0);
                int barSubRows  = (int)(value * totalSubRows);
                int fullRows    = barSubRows / 4;
                int partialDots = barSubRows % 4;

                double ratio    = (double)barSubRows / (double)totalSubRows;

                Color chartColour;

                if (ratio > 0.66) {
                    chartColour = ColourHigh;
                }
                else if (ratio > 0.33) {
                    chartColour = ColourMid;
                }
                else {
                    chartColour = ColourLow;
                }

                char ch = MetreStyle switch {
                    MetreControlStyle.Bars   => barChar,
                    MetreControlStyle.Blocks => blockChar,
                                           _ => brailleChars[4]
                };

                if (rowFromBottom < fullRows) {
                    if (MetreStyle == MetreControlStyle.Dots) {
                        ch = brailleChars[4];
                    }

                    SetCellColour(chartColour);
                }
                else if (rowFromBottom == fullRows && partialDots > 0) {
                    if (MetreStyle == MetreControlStyle.Dots) {
                        ch = brailleChars[partialDots];
                    }

                    SetCellColour(chartColour);
                }
                else {
                    frame.SetColour(GridColour, BackgroundColour);

                    if (col % 2 == 0 && ShowGrid) {
                        ch = gridChar;
                    }
                    else {
                        ch = ' ';
                    }
                }

                frame.Append(ch);
            }

            if (showScale) {
                bool isIndexRow = (row % 2 == 0) || (row == chartHeight - 1);

                if (isIndexRow) {
                    double ratio      = chartHeight > 1 ? (double)rowFromBottom / (chartHeight - 1) : 0.0;
                    double scaleValue = (AutoScale ? snapshotMax : 1.0) * ratio;
                    string formatted  = FormatScaleValue(scaleValue, snapshotMax);
                    
                    if (formatted.Length > scaleWidth) {
                        formatted = formatted[..scaleWidth];
                    }

                    frame.SetColour(YAxisColour, BackgroundColour);
                    frame.Append(formatted.PadLeft(scaleWidth));
                    SetBorderColour();
                    frame.Append('\u2524');
                }
                else {
                    frame.SetColour(ForegroundColour, BackgroundColour);
                    frame.Append(' ', scaleWidth);
                    SetBorderColour();
                    frame.Append('\u2502');
                }
            }
            else {
                SetBorderColour();
                frame.Append('\u2502');
            }
        }

        frame.MoveTo(X, Y + Height - 1);

        string label = string.IsNullOrEmpty(LabelSeries)
            ? Text
            : $"{Text} {LabelSeries}";

        string labelPadded = label.Length > 0 ? $" {label} " : string.Empty;
        int labelLen       = Math.Min(labelPadded.Length, totalInnerWidth);
        int leftDashes     = (totalInnerWidth - labelLen) / 2;
        int rightDashes    = totalInnerWidth - labelLen - leftDashes;

        SetBorderColour();
        frame.Append('\u2570');
        frame.Append('\u2500', leftDashes);
        frame.SetColour(TitleColour, BorderBackgroundColour);
        frame.Append(labelLen < labelPadded.Length ? labelPadded[..labelLen] : labelPadded);
        SetBorderColour();
        frame.Append('\u2500', rightDashes);
        frame.Append('\u256F');

        frame.ResetColour();
        Terminal.Write(frame.AsSpan());
    }

    protected override void OnResize()
    {
        lock (dataLock) {
            if (data.Length != DataCapacity) {
                double[] newData = new double[DataCapacity];
                int toCopy       = Math.Min(dataCount, DataCapacity);

                for (int i = 0; i < toCopy; i++) {
                    newData[i] = DataAt(dataCount - toCopy + i);
                }

                data      = newData;
                dataHead  = 0;
                dataCount = toCopy;

                // Recompute max — older samples may have been dropped during truncation.
                dataMax = 0.0;
                
                for (int i = 0; i < dataCount; i++) {
                    dataMax = Math.Max(dataMax, data[i]);
                }
            }
        }
    }

    private int ScaleWidth => IsYAxisScaleVisible ? DefaultScaleWidth : 0;

    private void SetBorderColour() => frame.SetColour(DisplayBorderColour, BorderBackgroundColour);

    private void SetCellColour(Color chartColour) => frame.SetColour(
        MetreStyle == MetreControlStyle.Blocks ? ForegroundColour : chartColour,
        MetreStyle == MetreControlStyle.Blocks ? chartColour : BackgroundColour);
    
    public bool ShowGrid { get; set; } = true;
    
    public bool ShowYAxisScale
    {
        get => showYAxisScale;
        set
        {
            if (showYAxisScale != value) {
                showYAxisScale = value;
                OnResize();
            }
        }
    }

    public string Text { get; set; } = string.Empty;

    public Color TitleColour
    {
        get => titleColour ?? ForegroundColour;
        set => titleColour = value;
    }

    public Color YAxisColour { get; set; } = ConsolePalette.White;
}
