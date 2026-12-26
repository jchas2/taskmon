#if __LINUX__
using System.Drawing;
using System.Globalization;
using Task.Monitor.Configuration;
using Task.Monitor.Resources;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Services.SystemdServices;

namespace Task.Monitor.Gui.Controls.SystemdServices;

public sealed partial class SystemdServicesControl
{
    private static string Cell(string? value) =>
        string.IsNullOrWhiteSpace(value) ? NotAvailable : value;

    private static string DescribeDetailStartType(SystemdServiceInfo service) =>
        service.StartType != SystemdStartType.Unknown && !string.IsNullOrEmpty(service.UnitFileState)
            ? $"{DescribeStartType(service)} ({service.UnitFileState})"
            : DescribeStartType(service);

    // The detail pane adds systemd's own word for the state, as "Start Pending (auto-restart)".
    private static string DescribeDetailStatus(SystemdServiceInfo service) => service.Status switch {
        SystemdServiceStatus.StartPending or
        SystemdServiceStatus.StopPending  => $"{DescribeStatus(service)} ({service.SubState})",
        SystemdServiceStatus.Unknown      => $"{service.ActiveState} ({service.SubState})",
                                        _ => DescribeStatus(service)
    };

    private static string DescribeLastExit(SystemdServiceInfo service) => service switch {
        { LastSignal: { } signal }   => string.Format(CultureInfo.CurrentCulture, Strings.LaunchdSignal, signal),
        { LastExitStatus: { } code } => string.Format(CultureInfo.CurrentCulture, Strings.LaunchdExit, code),
                                   _ => NotAvailable
    };

    private static string DescribeScope(SystemdScope scope) =>
        scope == SystemdScope.System ? Strings.ScopeMachine : Strings.ScopeUser;

    private static string DescribeStartType(SystemdServiceInfo service) => service.StartType switch {
        SystemdStartType.Automatic => Strings.StartTypeAutomatic,
        SystemdStartType.Manual    => Strings.StartTypeManual,
        SystemdStartType.OnDemand  => Strings.StartTypeOnDemand,
        SystemdStartType.Disabled  => Strings.StartTypeDisabled,
                                 _ => Cell(service.UnitFileState)
    };

    private static string DescribeStatus(SystemdServiceInfo service) => service.Status switch {
        SystemdServiceStatus.Running when service.ProcessId > 0
                                          => string.Format(CultureInfo.CurrentCulture, Strings.LaunchdStatusRunning, service.ProcessId),
        SystemdServiceStatus.Running      => Strings.ServiceStatusRunning,
        SystemdServiceStatus.Exited       => Strings.SystemdStatusExited,
        SystemdServiceStatus.StartPending => Strings.ServiceStatusStartPending,
        SystemdServiceStatus.StopPending  => Strings.ServiceStatusStopPending,
        SystemdServiceStatus.Stopped      => Strings.ServiceStatusStopped,
        SystemdServiceStatus.Failed       => Strings.SystemdStatusFailed,
                                        _ => Strings.CommonUnknown
    };

    // A filter matches systemd's own state words too, so "masked" or "auto-restart" finds them.
    private bool MatchesFilter(SystemdServiceInfo service) =>
        (int.TryParse(filter.Text, out int pid) && service.ProcessId == pid) ||
        filter.Matches(
            service.Name,
            service.Description,
            service.ActiveState,
            service.SubState,
            service.UnitFileState,
            service.Command,
            service.User,
            service.UnitPath);

    private static string NotAvailable => Strings.CommonNotAvailable;

    private void RebuildDetailRows(SystemdServiceInfo? service)
    {
        detailView.Items.Clear();

        if (service is null) {
            return;
        }

        Theme theme = appConfig.Theme;

        Color lastExitForeground = service.Status == SystemdServiceStatus.Failed ? theme.StatusError : theme.PropertyValue;

        detailView.Items.Add(CommonControl.PropertyRow(Strings.DetailName,        service.Name,                     theme));
        detailView.Items.Add(CommonControl.PropertyRow(Strings.DetailDescription, Cell(service.Description),        theme));
        detailView.Items.Add(CommonControl.PropertyRow(Strings.DetailScope,       DescribeScope(service.Scope),     theme));

        detailView.Items.Add(CommonControl.PropertyRow(
            Strings.DetailStatus,
            DescribeDetailStatus(service),
            theme,
            StatusForeground(service, theme.PropertyValue)));

        detailView.Items.Add(CommonControl.PropertyRow(Strings.DetailStartupType, DescribeDetailStartType(service), theme));

        detailView.Items.Add(CommonControl.PropertyRow(
            Strings.DetailLastExit,
            DescribeLastExit(service),
            theme,
            lastExitForeground));

        detailView.Items.Add(CommonControl.PropertyRow(Strings.DetailType,        Cell(service.Type),               theme));
        detailView.Items.Add(CommonControl.PropertyRow(Strings.DetailCommand,     Cell(service.Command),            theme));
        detailView.Items.Add(CommonControl.PropertyRow(Strings.DetailLogOnAs,     Cell(service.User),               theme));
        detailView.Items.Add(CommonControl.PropertyRow(Strings.DetailPath,        Cell(service.UnitPath),           theme));
    }

    private void RebuildRows(IReadOnlyList<SystemdServiceInfo> entries)
    {
        servicesView.Items.Clear();

        visibleServices = sorter.Sort(entries.Where(MatchesFilter));

        Color background = appConfig.Theme.ListViewBackground;
        Color foreground = appConfig.Theme.ListViewForeground;

        int running = entries.Count(service => service.Status == SystemdServiceStatus.Running);

        foreach (SystemdServiceInfo service in visibleServices) {
            ListViewItem row = new(new[] {
                new ListViewSubItem(
                    null!,
                    service.DisplayName,
                    background,
                    foreground),
                new ListViewSubItem(
                    null!,
                    DescribeScope(service.Scope),
                    background,
                    foreground),
                new ListViewSubItem(
                    null!,
                    DescribeStatus(service),
                    background,
                    StatusForeground(service, foreground)),
                new ListViewSubItem(
                    null!,
                    DescribeStartType(service),
                    background,
                    foreground),
                new ListViewSubItem(
                    null!,
                    Cell(service.Description),
                    background,
                    foreground)
            });

            servicesView.Items.Add(row);
        }

        // An empty list once the service has scanned means systemd isn't there to ask.
        servicesView.EmptyListViewText   = filter.IsActive ? ListFilter.NoMatchesText : entries.Count == 0 ? NotAvailable : GatheringText;
        servicesView.HeaderHighlightText = filter.BuildHeaderText(visibleServices.Count, entries.Count);

        servicesView.HeaderText          = string.Format(
            CultureInfo.CurrentCulture,
            Strings.ListHeaderRunningTotal,
            running,
            entries.Count);

        servicesView.FooterText          = CommonControl.FooterText(
            appConfig.Theme,
            [CommonControl.RefreshHotKey, CommonControl.SortHotKey, .. filter.FooterHotKeys, CommonControl.ScrollHotKey]);
    }

    private static ListSortColumn<SystemdServiceInfo>[] SortColumns => [
        ListSortColumn<SystemdServiceInfo>.ByText(Strings.ListColumnName, 0, service => service.DisplayName),
        ListSortColumn<SystemdServiceInfo>.ByText(Strings.ListColumnScope, 1, service => DescribeScope(service.Scope)),
        ListSortColumn<SystemdServiceInfo>.ByText(Strings.ListColumnStatus, 2, DescribeStatus),
        ListSortColumn<SystemdServiceInfo>.ByText(Strings.ServicesColumnStartupType, 3, DescribeStartType),
        ListSortColumn<SystemdServiceInfo>.ByText(Strings.ListColumnDescription, 4, service => service.Description)
    ];

    // Most services sit stopped until something needs them, so only a failure or a state change in
    // progress stands out; a running one shows in the OK colour, as on Windows.
    private Color StatusForeground(SystemdServiceInfo service, Color normalForeground) => service.Status switch {
        SystemdServiceStatus.Running      => appConfig.Theme.StatusOk,
        SystemdServiceStatus.Failed       => appConfig.Theme.StatusError,
        SystemdServiceStatus.StartPending or
        SystemdServiceStatus.StopPending  or
        SystemdServiceStatus.Unknown      => appConfig.Theme.StatusWarning,
                                        _ => normalForeground
    };
}
#endif
