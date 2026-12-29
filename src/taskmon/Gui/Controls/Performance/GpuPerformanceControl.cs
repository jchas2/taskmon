using System.Globalization;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Configuration;
using Task.Monitor.Extensions;
using Task.Monitor.Resources;
using Task.Monitor.System;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.Chart;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Controls.Metre;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Memory;
using Task.Monitor.System.Services.Soc;
using Task.Monitor.System.Services.Thermal;
using Constants = Task.Monitor.System.Services.Constants;

namespace Task.Monitor.Gui.Controls.Performance;

public sealed class GpuPerformanceControl : Control, IPerformanceDetail
{
#if __APPLE__
    private const int SpecsRowCount = 6;
#elif __WIN32__
    private const int SpecsRowCount = 5;
#elif __LINUX__
    private const int SpecsRowCount = 5;
#endif

    private readonly AppConfig appConfig;
    
    private Chart    gpuChart;
    private Chart    gpuDedicatedMemChart;
    private Chart    gpuMemChart;
    private ListView gpuMetricsListView;
    private ListView gpuSpecsListView;
    private GpuInfo? gpuInfo;

    private double? temperature;
    private double? powerWatts;

#if __APPLE__
    private SocMetrics? socMetrics;
#endif

    public GpuPerformanceControl(ISystemTerminal terminal, AppConfig appConfig, long? adapterLuid = null) : base(terminal)
    {
        this.appConfig = appConfig;

        AdapterLuid = adapterLuid;
        Spark       = new Chart(terminal) { AutoScale = false, CustomYAxisScaleFormatter = Chart.FormatYScalePercentage };
        Title       = Strings.PerformanceGpu;

        gpuChart             = new Chart(terminal);
        gpuDedicatedMemChart = new Chart(terminal);
        gpuMemChart          = new Chart(terminal);
        
        gpuMetricsListView = new ListView(terminal) {
            EnableScroll      = false,
            EnableRowSelect   = false,
            ShowBorder        = true,
            ShowColumnHeaders = true,
            ShowCheckboxes    = false,
            Visible           = true,
            TabStop           = false
        };
        
        gpuMetricsListView.ColumnHeaders
            .Add(new ListViewColumnHeader(Strings.PerformanceUtilisationColumn))
            .Add(new ListViewColumnHeader(Strings.PerformanceDedicatedGpuMemoryColumn))
            .Add(new ListViewColumnHeader(Strings.PerformanceGpuMemoryColumn))
            .Add(new ListViewColumnHeader(Strings.PerformanceSharedGpuMemoryColumn))
            .Add(new ListViewColumnHeader(Strings.PerformancePowerDrawColumn));

#if __APPLE__
        gpuMetricsListView.ColumnHeaders
            .Add(new ListViewColumnHeader(Strings.PerformanceFrequencyColumn))
            .Add(new ListViewColumnHeader(Strings.PerformanceThrottlingColumn));
#endif

        gpuSpecsListView = new ListView(terminal) {
            EnableScroll      = false,
            EnableRowSelect   = false,
            ShowBorder        = true,
            ShowColumnHeaders = false,
            ShowCheckboxes    = false,
            Visible           = true,
            TabStop           = false
        };
        
        gpuSpecsListView.ColumnHeaders
            .Add(new ListViewColumnHeader(""))
            .Add(new ListViewColumnHeader(""));
    }

    public long? AdapterLuid { get; }

    protected override void OnDraw()
    {
        if (gpuInfo == null) {
            return;
        }

        (GpuDeviceMetrics? device, GpuDevice? deviceSpec, bool render) = ResolveScope();

        if (!render) {
            return;
        }

        string utilLabel = deviceSpec?.ToDisplayName() ?? Strings.PerformanceGpu;
        string utilText  = device?.ToGpuPercentage() ?? gpuInfo.Metrics.ToGpuPercentage();

        string dedicatedText = device != null
            ? device.ToGpuMemoryPercentage()
            : gpuInfo.Metrics.ToGpuMemoryPercentage();

        string combinedText = device != null
            ? device.ToCombinedGpuMemoryPercentage()
            : gpuInfo.Metrics.ToCombinedGpuMemoryPercentage();

        gpuChart.Text = temperature is { } gpuTemp
            ? $"{utilLabel} {utilText}   ·   {gpuTemp.ToTemperatureText()}"
            : $"{utilLabel} {utilText}";
        
        gpuChart.Draw();

        gpuDedicatedMemChart.Text = string.Format(CultureInfo.CurrentCulture, Strings.PerformanceDedicatedGpuMemoryChart, dedicatedText);
        gpuDedicatedMemChart.Draw();

        gpuMemChart.Text = string.Format(CultureInfo.CurrentCulture, Strings.PerformanceGpuMemoryChart, combinedText);
        gpuMemChart.Draw();

        gpuMetricsListView.Items[0].SubItems[0].Text = utilText;
        gpuMetricsListView.Items[0].SubItems[1].Text = device?.ToGpuMemoryRatioFormattedBytes() ?? gpuInfo.Metrics.ToGpuMemoryRatioFormattedBytes();
        gpuMetricsListView.Items[0].SubItems[2].Text = device?.ToCombinedGpuMemoryRatioFormattedBytes() ?? gpuInfo.Metrics.ToCombinedGpuMemoryRatioFormattedBytes();
        gpuMetricsListView.Items[0].SubItems[3].Text = device?.ToSharedGpuMemoryRatioFormattedBytes() ?? gpuInfo.Metrics.ToSharedGpuMemoryRatioFormattedBytes();
        gpuMetricsListView.Items[0].SubItems[4].Text = powerWatts.ToWattText();
#if __APPLE__
        gpuMetricsListView.Items[0].SubItems[5].Text = socMetrics?.ToGpuFrequencyText() ?? Strings.CommonNotAvailable;
        gpuMetricsListView.Items[0].SubItems[6].Text = socMetrics?.ToGpuLimitText() ?? Strings.CommonNotAvailable;
#endif
        gpuMetricsListView.Draw();

        GpuDevice? specRows = AdapterLuid is null
            ? gpuInfo.Specs.Devices.FirstOrDefault()
            : deviceSpec;

        gpuSpecsListView.Items[0].SubItems[1].Text = specRows?.Vendor        ?? Constants.NotAvailable;
        gpuSpecsListView.Items[1].SubItems[1].Text = specRows?.Description   ?? Constants.NotAvailable;
        gpuSpecsListView.Items[2].SubItems[1].Text = specRows?.AdapterType   ?? Constants.NotAvailable;
#if __APPLE__
        gpuSpecsListView.Items[3].SubItems[1].Text = gpuInfo.Specs.GpuCores > 0 ? gpuInfo.Specs.GpuCores.ToString() : Constants.NotAvailable;
        gpuSpecsListView.Items[4].SubItems[1].Text = specRows?.DriverVersion ?? Constants.NotAvailable;
        gpuSpecsListView.Items[5].SubItems[1].Text = specRows?.DriverDate    ?? Constants.NotAvailable;
#elif __WIN32__
        gpuSpecsListView.Items[3].SubItems[1].Text = specRows?.DriverVersion ?? Constants.NotAvailable;
        gpuSpecsListView.Items[4].SubItems[1].Text = specRows?.DriverDate    ?? Constants.NotAvailable;
#elif __LINUX__
        gpuSpecsListView.Items[3].SubItems[1].Text = specRows?.DriverVersion ?? Constants.NotAvailable;
        gpuSpecsListView.Items[4].SubItems[1].Text = specRows?.DriverDate    ?? Constants.NotAvailable;
#endif
        gpuSpecsListView.Draw();
    }

    protected override void OnLoad()
    {
        CommonControl.ThemeDefaults(this, appConfig.Theme);
        CommonControl.Theme(gpuMetricsListView, appConfig.Theme);
        CommonControl.Theme(gpuSpecsListView, appConfig.Theme);
        
        OnLoadChart(gpuChart);
        OnLoadChart(gpuDedicatedMemChart);
        OnLoadChart(gpuMemChart);
        
#if __APPLE__
        ListViewItem memoryMetricsItem = new(new[] { "0.0%", "0.0/0.0 GB", "0.0/0.0 GB", "0.0/0.0 GB", Strings.CommonNotAvailable, Strings.CommonNotAvailable, Strings.CommonNotAvailable });
#elif __WIN32__
        ListViewItem memoryMetricsItem = new(new[] { "0.0%", "0.0/0.0 GB", "0.0/0.0 GB", "0.0/0.0 GB", Strings.CommonNotAvailable });
#elif __LINUX__
        ListViewItem memoryMetricsItem = new(new[] { "0.0%", "0.0/0.0 GB", "0.0/0.0 GB", "0.0/0.0 GB", Strings.CommonNotAvailable });
#endif
        gpuMetricsListView.Items.Add(memoryMetricsItem);
        
        gpuSpecsListView.Items.Add(CommonControl.PropertyRow(Strings.LabelVendor,         Constants.NotAvailable, appConfig.Theme));
        gpuSpecsListView.Items.Add(CommonControl.PropertyRow(Strings.LabelDescription,    Constants.NotAvailable, appConfig.Theme));
        gpuSpecsListView.Items.Add(CommonControl.PropertyRow(Strings.LabelAdapterType,   Constants.NotAvailable, appConfig.Theme));
#if __APPLE__
        gpuSpecsListView.Items.Add(CommonControl.PropertyRow(Strings.LabelCores,          Constants.NotAvailable, appConfig.Theme));
#endif
        gpuSpecsListView.Items.Add(CommonControl.PropertyRow(Strings.LabelDriverVersion, Constants.NotAvailable, appConfig.Theme));
        gpuSpecsListView.Items.Add(CommonControl.PropertyRow(Strings.LabelDriverDate,    Constants.NotAvailable, appConfig.Theme));
    }

    private void OnLoadChart(Chart chart)
    {
        CommonControl.Theme(chart, appConfig.Theme);
        
        chart.AutoScale                 = false;
        chart.CustomYAxisScaleFormatter = Chart.FormatYScalePercentage;
        chart.LabelSeries               = string.Empty;
        chart.ShowYAxisScale            = appConfig.ShowYAxisScale;
        chart.MetreStyle                = appConfig.MetreStyle;
        chart.ShowGrid                  = appConfig.ShowLargeMetreGrid;
    }
    
    protected override void OnResize()
    {
        const int MetricsHeight = 4;
        
        int yTop        = Y;
        int specsHeight = SpecsRowCount + 3;
        int bottomY     = Y + Height - (MetricsHeight + specsHeight);
        int chartsArea  = Math.Max(0, bottomY - yTop);
        int height      = chartsArea / 3;

        gpuChart.X      = X + 1;
        gpuChart.Y      = yTop;
        gpuChart.Width  = Width - 1;
        gpuChart.Height = height;
        
        gpuChart.Resize();

        yTop += height;

        gpuDedicatedMemChart.X      = X + 1;
        gpuDedicatedMemChart.Y      = yTop;
        gpuDedicatedMemChart.Width  = Width - 1;
        gpuDedicatedMemChart.Height = height;
        
        gpuDedicatedMemChart.Resize();

        yTop += height;

        gpuMemChart.X      = X + 1;
        gpuMemChart.Y      = yTop;
        gpuMemChart.Width  = Width - 1;
        gpuMemChart.Height = chartsArea - 2 * height;
        
        gpuMemChart.Resize();

        gpuMetricsListView.ColumnHeaders[0].Width = 15;
        gpuMetricsListView.ColumnHeaders[1].Width = 24;
        gpuMetricsListView.ColumnHeaders[2].Width = 22;
        gpuMetricsListView.ColumnHeaders[3].Width = 22;
        gpuMetricsListView.ColumnHeaders[4].Width = 12;
#if __APPLE__
        gpuMetricsListView.ColumnHeaders[1].Width = 0;
        gpuMetricsListView.ColumnHeaders[3].Width = 0;
        gpuMetricsListView.ColumnHeaders[5].Width = 12;
        gpuMetricsListView.ColumnHeaders[6].Width = 24;
#endif

        for (int i = 0; i < gpuSpecsListView.ColumnHeaders.Count(); i++) {
            gpuSpecsListView.ColumnHeaders[i].Width = i % 2 == 0
                ? 18
                : 50;
        }

        gpuMetricsListView.X      = X + 1;
        gpuMetricsListView.Y      = bottomY;
        gpuMetricsListView.Width  = Width - 1;
        gpuMetricsListView.Height = MetricsHeight;

        gpuSpecsListView.X     = X + 1;
        gpuSpecsListView.Y     = bottomY + MetricsHeight;
        gpuSpecsListView.Width = Width - 1;

        gpuSpecsListView.Height = specsHeight;
    }

    protected override void OnUnload()
    {
        gpuMetricsListView.Items.Clear();
        gpuSpecsListView.Items.Clear();
    }

    private double? ResolvePower(SystemSnapshot snapshot)
    {
        if (snapshot.Power is not { } power) {
            return null;
        }

        if (AdapterLuid is { } luid) {
            return power.Metrics.GpuPower(luid);
        }

        double? total = null;

        foreach (GpuDevice spec in snapshot.Gpu?.Specs.Devices ?? []) {
            if (power.Metrics.GpuPower(spec.AdapterLuid) is { } watts) {
                total = (total ?? 0) + watts;
            }
        }

        return total;
    }

    private (GpuDeviceMetrics? device, GpuDevice? spec, bool render) ResolveScope()
    {
        if (AdapterLuid is not { } luid) {
            return (null, null, true);
        }

        GpuDeviceMetrics? device = gpuInfo!.Metrics.Devices.FirstOrDefault(candidate => candidate.AdapterLuid == luid);
        GpuDevice?        spec   = gpuInfo.Specs.Devices.FirstOrDefault(candidate => candidate.AdapterLuid == luid);

        return (device, spec, device != null);
    }

    public void Sample(SystemSnapshot snapshot)
    {
        if (snapshot.Gpu == null) {
            return;
        }

        gpuInfo = snapshot.Gpu;
        
        temperature = snapshot.Thermal?.Metrics.PrimaryTemperature(
            ThermalComponent.Gpu, AdapterLuid?.ToString());
        
        powerWatts = ResolvePower(snapshot);
#if __APPLE__
        socMetrics = snapshot.Soc?.Metrics;
#endif

        (GpuDeviceMetrics? device, GpuDevice? spec, bool render) = ResolveScope();

        if (!render) {
            return;
        }

        if (device is null) {
            Summary = (gpuInfo.Metrics.ToGpuPercentage(),
                       string.Format(CultureInfo.CurrentCulture, Strings.PerformanceGpuCores, gpuInfo.Specs.GpuCores));
        }
        else {
            Title   = spec?.ToDisplayName() ?? string.Format(CultureInfo.CurrentCulture, Strings.PerformanceGpuPanel, device.Index);
            Summary = (temperature is { } celsius ? $"{device.ToGpuPercentage()} ({celsius.ToTemperatureText()})" : device.ToGpuPercentage(),
                       device.ToGpuMemoryRatioFormattedBytes());
        }

        gpuChart.AddData(device?.GpuPercentTime ?? gpuInfo.Metrics.GpuPercentTime);
        gpuDedicatedMemChart.AddData(device?.ToGpuMemoryRatio() ?? gpuInfo.Metrics.ToGpuMemoryRatio());
        gpuMemChart.AddData(device?.ToCombinedGpuMemoryRatio() ?? gpuInfo.Metrics.ToCombinedGpuMemoryRatio());
        Spark.AddData(device?.GpuPercentTime ?? gpuInfo.Metrics.GpuPercentTime);
    }

    public Chart Spark { get; }

    public (string Top, string Bottom) Summary { get; private set; } = (string.Empty, string.Empty);

    public string Title { get; private set; }
}
