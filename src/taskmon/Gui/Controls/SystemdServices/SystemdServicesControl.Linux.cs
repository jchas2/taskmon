#if __LINUX__
using Task.Monitor.Configuration;
using Task.Monitor.Resources;
using Task.Monitor.System;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.SystemdServices;

namespace Task.Monitor.Gui.Controls.SystemdServices;

public sealed partial class SystemdServicesControl : Control
{
    private const int NameColumnWidth   = 40;
    private const int ScopeColumnWidth  = 9;
    private const int StatusColumnWidth = 18;
    private const int StartColumnWidth  = 14;

    private const int DetailFieldColumnWidth = 14;
    private const int DetailViewHeight       = 13;  // border (2) + column headers (1) + 10 field rows

    private readonly ServiceController              serviceController;
    private readonly AppConfig                      appConfig;
    private readonly ListView                       servicesView;
    private readonly ListView                       detailView;
    private readonly ListFilter                     filter;
    private readonly ListSorter<SystemdServiceInfo> sorter;

    private SystemdServicesInfo? services;

    private string lastSignature = string.Empty;

    private IReadOnlyList<SystemdServiceInfo> visibleServices = [];

    public SystemdServicesControl(
        ServiceController serviceController,
        ISystemTerminal   terminal,
        AppConfig         appConfig) : base(terminal)
    {
        this.serviceController = serviceController;
        this.appConfig         = appConfig;

        servicesView = new ListView(terminal) {
            EnableScroll      = true,
            EnableRowSelect   = true,
            ShowColumnHeaders = true,
            ShowBorder        = true,
            TabStop           = true,
            TabIndex          = 2,
            Visible           = true,
            EmptyListViewText = GatheringText
        };

        servicesView.ColumnHeaders
            .Add(new ListViewColumnHeader(Strings.ListColumnName))
            .Add(new ListViewColumnHeader(Strings.ListColumnScope))
            .Add(new ListViewColumnHeader(Strings.ListColumnStatus))
            .Add(new ListViewColumnHeader(Strings.ServicesColumnStartupType))
            .Add(new ListViewColumnHeader(Strings.ListColumnDescription));

        detailView = new ListView(terminal) {
            EnableScroll      = false,
            EnableRowSelect   = false,
            ShowColumnHeaders = true,
            ShowBorder        = true,
            TabStop           = false,
            Visible           = true,
            HeaderText        = Strings.ListDetailHeader
        };

        detailView.ColumnHeaders
            .Add(new ListViewColumnHeader(Strings.ListColumnField))
            .Add(new ListViewColumnHeader(Strings.ListColumnValue));

        filter = new ListFilter(this, terminal, Strings.ServicesFilterTitle);

        sorter = new ListSorter<SystemdServiceInfo>(
            terminal,
            servicesView,
            SortColumns,
            defaultColumn: 0);

        Controls.Add(servicesView);
        Controls.Add(detailView);
        Controls.Add(sorter.SortView);
        Controls.Add(filter.Dialog);
    }

    private static string BuildSignature(IReadOnlyList<SystemdServiceInfo> entries) =>
        entries.Count + "|" +
        string.Join("|", entries.Select(service =>
            $"{service.Scope}:{service.Name}:{(int)service.Status}:{service.SubState}:{service.ProcessId}:" +
            $"{service.UnitFileState}:{service.LastExitStatus}:{service.LastSignal}:{service.Description}"));

    private void EnsureRows(SystemdServicesInfo info)
    {
        string signature = BuildSignature(info.Specs.Services) + "|" + filter.Text + "|" + sorter.Signature;

        if (signature == lastSignature) {
            return;
        }

        lastSignature = signature;
        RebuildRows(info.Specs.Services);
    }

    private static string GatheringText => Strings.SystemdGathering;

    public override bool HasFocus => GetFocusedControl?.HasFocus ?? false;

    protected override void OnDraw()
    {
        if (services is { } current) {
            EnsureRows(current);
        }

        RefreshDetailPane();

        sorter.DecorateHeaders();

        servicesView.Draw();
        detailView.Draw();
        sorter.Draw();
        filter.Draw();
    }

    protected override void OnGotFocus() => sorter.FocusTarget.SetFocus();

    protected override void OnKeyPressed(ConsoleKeyInfo keyInfo, ref bool handled)
    {
        if (!filter.IsDialogVisible && sorter.KeyPressed(keyInfo, ref handled)) {
            Clear();
            Resize();
            Draw();
        }

        if (handled) {
            return;
        }

        if (filter.KeyPressed(keyInfo, ref handled)) {
            Draw();
        }

        if (handled) {
            return;
        }

        switch (keyInfo.Key) {
            case ConsoleKey.R:
            case ConsoleKey.F5:
                TryRequestRefresh();
                handled = true;
                return;
        }

        servicesView.KeyPressed(keyInfo, ref handled);

        if (handled) {
            RefreshDetailPane();
            detailView.Draw();
        }
    }

    protected override void OnLoad()
    {
        CommonControl.ThemeDefaults(this, appConfig.Theme);
        CommonControl.Theme(servicesView, appConfig.Theme);
        CommonControl.Theme(detailView,   appConfig.Theme);
        filter.ApplyTheme(appConfig.Theme);
        sorter.ApplyTheme(appConfig.Theme);

        serviceController.SystemSnapshotUpdated += OnSystemSnapshotUpdated;

        base.OnLoad();
    }

    protected override void OnResize()
    {
        int servicesViewHeight = Math.Max(1, Height - DetailViewHeight);

        servicesView.X      = X + sorter.PickerWidth;
        servicesView.Y      = Y;
        servicesView.Width  = Width - sorter.PickerWidth;
        servicesView.Height = servicesViewHeight;

        sorter.Layout(X, Y, servicesViewHeight);

        int fixedWidth = NameColumnWidth + ScopeColumnWidth + StatusColumnWidth + StartColumnWidth;

        servicesView.ColumnHeaders[0].Width = NameColumnWidth;
        servicesView.ColumnHeaders[1].Width = ScopeColumnWidth;
        servicesView.ColumnHeaders[2].Width = StatusColumnWidth;
        servicesView.ColumnHeaders[3].Width = StartColumnWidth;
        servicesView.ColumnHeaders[4].Width = Math.Max(1, servicesView.Width - fixedWidth - 3);

        detailView.X      = X;
        detailView.Y      = Y + servicesViewHeight;
        detailView.Width  = Width;
        detailView.Height = DetailViewHeight;

        detailView.ColumnHeaders[0].Width = DetailFieldColumnWidth;
        detailView.ColumnHeaders[1].Width = Math.Max(1, Width - DetailFieldColumnWidth - 3);

        base.OnResize();
    }

    private void OnSystemSnapshotUpdated(object? sender, SystemSnapshotEventArgs e) =>
        Sample(e.Snapshot);

    protected override void OnUnload()
    {
        serviceController.SystemSnapshotUpdated -= OnSystemSnapshotUpdated;
        servicesView.Items.Clear();
        detailView.Items.Clear();
        lastSignature = string.Empty;
        filter.Close();

        base.OnUnload();
    }

    private void RefreshDetailPane()
    {
        int index = servicesView.SelectedIndex;

        IReadOnlyList<SystemdServiceInfo> entries = visibleServices;
        SystemdServiceInfo? selected              = index >= 0 && index < entries.Count ? entries[index] : null;

        RebuildDetailRows(selected);
    }

    public void Sample(SystemSnapshot snapshot)
    {
        if (snapshot.SystemdServices is null) {
            return;
        }

        services = snapshot.SystemdServices;
        Draw();
    }

    private void TryRequestRefresh()
    {
        try {
            serviceController.GetService<SystemdServicesService>().RequestImmediateRefresh();
        }
        catch (InvalidOperationException) {
            // No systemd services service registered (e.g. under test) - nothing to refresh.
        }
    }
}
#endif
