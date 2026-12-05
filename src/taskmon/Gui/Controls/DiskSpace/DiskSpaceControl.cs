using System.Drawing;
using System.Globalization;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Configuration;
using Task.Monitor.Resources;
using Task.Monitor.System;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.DriveInputBox;
using Task.Monitor.System.Controls.InputBox;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Controls.Metre;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.DiskSpace;

namespace Task.Monitor.Gui.Controls.DiskSpace;

public sealed partial class DiskSpaceControl : Control
{
    private const int FileColumnMinWidth        = 16;
    private const int PreferredVisibleDriveRows = 5;
    private const int SizeColumnWidth           = 12;
    private const int StatusRowHeight           = 1;

    private readonly ServiceController       serviceController;
    private readonly AppConfig               appConfig;
    private readonly DiskSpaceHeatMapControl heatMap;
    private readonly MetreControl            progressMetre;
    private readonly ListView                filesView;
    private readonly DriveInputBox           driveInputBox;
    private readonly InputBox                scanPathInputBox;

    private MetreControlSeries? rootFoldersSeries;
    private DiskSpaceInfo?      diskSpace;
    
    private string lastFileListSignature = string.Empty;
    
    private int statusRowX;
    private int statusRowY;
    private int statusRowWidth;

    public DiskSpaceControl(
        ServiceController serviceController,
        ISystemTerminal   terminal,
        AppConfig         appConfig) : base(terminal)
    {
        this.serviceController = serviceController;
        this.appConfig         = appConfig;

        heatMap = new DiskSpaceHeatMapControl(terminal, appConfig) {
            Visible = true
        };

        progressMetre = new MetreControl(terminal) {
            Visible    = true,
            TabStop    = false,
            Border     = false,
            ShowLegend = true,
            Rows       = 1
        };

        filesView = new ListView(terminal) {
            EnableScroll      = true,
            EnableRowSelect   = true,
            ShowColumnHeaders = true,
            ShowBorder        = true,
            TabStop           = true,
            TabIndex          = 2,
            Visible           = true,
            EmptyListViewText = Strings.DiskSpaceNoFiles,
            HeaderText        = FilesViewTitle
        };

        filesView.ColumnHeaders
            .Add(new ListViewColumnHeader(Strings.DiskSpaceColumnFile))
            .Add(new ListViewColumnHeader(Strings.ListColumnSize))
            .Add(new ListViewColumnHeader(Strings.ListColumnPath));

        driveInputBox = new DriveInputBox(terminal) {
            Visible = false
        };

        scanPathInputBox = new InputBox(terminal) {
            Width   = 48,
            Height  = 1,
            Visible = false
        };

        Controls.Add(heatMap);
        Controls.Add(progressMetre);
        Controls.Add(filesView);
    }

    private static string BuildStatusText(DiskSpaceSpecs? specs) => specs?.State switch {
        DiskSpaceScanState.Scanning   => string.Format(CultureInfo.CurrentCulture, Strings.DiskSpaceScanningStatus, DescribeScanned(specs)),
        DiskSpaceScanState.Cancelling => string.Format(CultureInfo.CurrentCulture, Strings.DiskSpaceCancellingStatus, DescribeScanned(specs)),
        DiskSpaceScanState.Completed  => string.Format(
            CultureInfo.CurrentCulture,
            Strings.DiskSpaceCompletedStatus,
            DescribeScanned(specs),
            specs.ElapsedMilliseconds / 1000.0),
        DiskSpaceScanState.Cancelled  => string.Format(CultureInfo.CurrentCulture, Strings.DiskSpaceCancelledStatus, DescribeScanned(specs)),
        DiskSpaceScanState.Faulted    => string.Format(CultureInfo.CurrentCulture, Strings.DiskSpaceFailedStatus, specs.ErrorMessage ?? Strings.DiskSpaceScanFailed),
                                    _ => string.Empty
    };

    private static (string Key, string Label) CancelScanHotKey => ("c", Strings.DiskSpaceCancelScanHotKey);

    private static string DescribeScanned(DiskSpaceSpecs specs) =>
        string.Format(
            CultureInfo.CurrentCulture,
            Strings.DiskSpaceScanned,
            specs.FilesScanned,
            specs.TotalBytesScanned.ToFormattedByteSize());

    private void DrawStatusRow(DiskSpaceSpecs? specs)
    {
        string text = BuildStatusText(specs);

        int charsToTake = text.TruncateToTerminalWidth(statusRowWidth, out int actualWidth);
        
        string padded   = text[..charsToTake] + new string(' ', statusRowWidth - actualWidth);
        
        Terminal.SetCursorPosition(statusRowX, statusRowY);
        Terminal.BackgroundColor = BackgroundColour;
        Terminal.ForegroundColor = StatusColour(specs?.State);
        Terminal.Write(padded);
    }

    private void EnsureFileRows(DiskSpaceSpecs specs)
    {
        string signature = $"{specs.State}|{specs.FilesScanned}|{specs.TotalBytesScanned}";

        if (signature == lastFileListSignature) {
            return;
        }

        lastFileListSignature = signature;
        RebuildFileRows(specs.TopFiles);
    }

    private static string FilesViewTitle => Strings.DiskSpaceFilesTitle;

    public override bool HasFocus => GetFocusedControl?.HasFocus ?? false;

    protected override void OnDraw()
    {
        if (diskSpace is { } current) {
            heatMap.Sample(current.Specs);
            EnsureFileRows(current.Specs);
        }

        heatMap.Draw();
        UpdateProgressMetre(diskSpace?.Specs);
        DrawStatusRow(diskSpace?.Specs);
        filesView.Draw();

        if (driveInputBox.Visible) {
            driveInputBox.Draw();
        }
        else if (scanPathInputBox.Visible) {
            scanPathInputBox.Draw();
        }
    }

    private void OnDriveInputBoxKeyPressed(ConsoleKeyInfo keyInfo, ref bool handled)
    {
        driveInputBox.KeyPressed(keyInfo, ref handled);

        if (driveInputBox.Result == DriveInputBoxResult.None) {
            return;
        }

        DriveInputBoxResult result = driveInputBox.Result;
        bool customPathRequested   = driveInputBox.CustomPathRequested;
        string? selectedPath       = driveInputBox.SelectedPath;

        driveInputBox.Visible = false;

        if (result == DriveInputBoxResult.Cancel) {
            Control.RedrawEnabled = true;
            Draw();
            return;
        }

        if (customPathRequested) {
            ShowScanPathPrompt();
            return;
        }

        Control.RedrawEnabled = true;

        if (!string.IsNullOrWhiteSpace(selectedPath)) {
            TryStartScan(selectedPath);
        }

        Draw();
    }

    protected override void OnGotFocus() => filesView.SetFocus();

    protected override void OnKeyPressed(ConsoleKeyInfo keyInfo, ref bool handled)
    {
        if (driveInputBox.Visible) {
            OnDriveInputBoxKeyPressed(keyInfo, ref handled);
            return;
        }

        if (scanPathInputBox.Visible) {
            OnScanPathInputBoxKeyPressed(keyInfo, ref handled);
            return;
        }

        switch (keyInfo.Key) {
            case ConsoleKey.S:
                ShowDriveSelectionPrompt();
                handled = true;
                return;

            case ConsoleKey.C:
                TryCancelScan();
                handled = true;
                return;
        }

        filesView.KeyPressed(keyInfo, ref handled);
    }

    protected override void OnLoad()
    {
        CommonControl.ThemeDefaults(this, appConfig.Theme);
        CommonControl.Theme(scanPathInputBox, appConfig.Theme);
        CommonControl.ThemeDefaults(heatMap, appConfig.Theme);
        CommonControl.Theme(progressMetre, appConfig.Theme);
        CommonControl.Theme(filesView, appConfig.Theme);
        CommonControl.Theme(driveInputBox, appConfig.Theme);
        CommonControl.Text(driveInputBox);

        filesView.FooterText = CommonControl.FooterText(
            appConfig.Theme,
            StartScanHotKey,
            CancelScanHotKey,
            CommonControl.ScrollHotKey);

        progressMetre.MetreStyle = appConfig.MetreStyle;
        rootFoldersSeries        = progressMetre.AddSeries(Strings.DiskSpaceRootFolders, appConfig.Theme.RangeLowBackground);
        
        driveInputBox.Load();
        scanPathInputBox.Load();

        serviceController.SystemSnapshotUpdated += OnSystemSnapshotUpdated;

        base.OnLoad();
    }

    protected override void OnResize()
    {
        int progressMetreHeight = progressMetre.RequiredHeight;
        int remainingHeight     = Math.Max(0, Height - progressMetreHeight - StatusRowHeight);
        int heatMapHeight       = Math.Max(3, remainingHeight / 2);
        int filesViewHeight     = Math.Max(1, remainingHeight - heatMapHeight);

        heatMap.X      = X;
        heatMap.Y      = Y;
        heatMap.Width  = Width;
        heatMap.Height = heatMapHeight;
        heatMap.Resize();

        progressMetre.X      = X;
        progressMetre.Y      = Y + heatMapHeight;
        progressMetre.Width  = Width - 1;
        progressMetre.Height = progressMetreHeight;
        progressMetre.Resize();
        
        statusRowX     = X;
        statusRowY     = Y + heatMapHeight + progressMetreHeight;
        statusRowWidth = Width;

        filesView.X      = X;
        filesView.Y      = statusRowY + StatusRowHeight;
        filesView.Width  = Width;
        filesView.Height = filesViewHeight;

        int fileColumnWidth = Math.Max(FileColumnMinWidth, Width / 4);
        int fixedWidth      = fileColumnWidth + SizeColumnWidth;

        filesView.ColumnHeaders[0].Width = fileColumnWidth;
        filesView.ColumnHeaders[1].Width = SizeColumnWidth;
        filesView.ColumnHeaders[2].Width = Math.Max(1, Width - fixedWidth - 3);

        base.OnResize();
    }

    private void OnScanPathInputBoxKeyPressed(ConsoleKeyInfo keyInfo, ref bool handled)
    {
        scanPathInputBox.KeyPressed(keyInfo, ref handled);

        if (scanPathInputBox.Result == InputBoxResult.None) {
            return;
        }

        InputBoxResult result = scanPathInputBox.Result;
        string         path   = scanPathInputBox.Text;

        Control.RedrawEnabled    = true;
        scanPathInputBox.Visible = false;

        if (result == InputBoxResult.Enter && !string.IsNullOrWhiteSpace(path)) {
            TryStartScan(path.Trim());
        }

        Draw();
    }

    private void OnSystemSnapshotUpdated(object? sender, SystemSnapshotEventArgs e) =>
        Sample(e.Snapshot);

    protected override void OnUnload()
    {
        progressMetre.ClearSeries();
        rootFoldersSeries = null;
        filesView.Items.Clear();
        lastFileListSignature = string.Empty;
        driveInputBox.Unload();
        scanPathInputBox.Unload();

        serviceController.SystemSnapshotUpdated -= OnSystemSnapshotUpdated;

        base.OnUnload();
    }

    public void Sample(SystemSnapshot snapshot)
    {
        if (snapshot.DiskSpace is not { } latest) {
            return;
        }

        bool changed = !ReferenceEquals(latest.Specs, diskSpace?.Specs);
        
        diskSpace = latest;

        if (changed || heatMap.IsFading) {
            Draw();
        }
    }

    private void ShowDriveSelectionPrompt()
    {
        Control.RedrawEnabled = false;

        IReadOnlyList<string> candidates = ScanRootProvider.GetCandidates();

        driveInputBox.Width  = Math.Clamp(Width - 4, 30, 60);
        driveInputBox.Height = Math.Clamp(DriveInputBox.GetPreferredHeight(PreferredVisibleDriveRows), 8, Math.Max(8, Height - 2));
        driveInputBox.X      = X + Math.Max(0, (Width - driveInputBox.Width) / 2);
        driveInputBox.Y      = Y + Math.Max(0, (Height - driveInputBox.Height) / 2);
        driveInputBox.Title  = Strings.DiskSpaceSelectDrive;
        
        driveInputBox.SetCandidates(candidates);
        driveInputBox.Visible = true;
        driveInputBox.ShowDriveInputBox();
    }

    private void ShowScanPathPrompt()
    {
        string defaultRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? string.Empty;
        
        Control.RedrawEnabled = false;

        scanPathInputBox.X       = driveInputBox.ListX;
        scanPathInputBox.Y       = driveInputBox.SelectedRowY;
        scanPathInputBox.Width   = driveInputBox.ListWidth;
        scanPathInputBox.Title   = Strings.DiskSpaceScanPath;
        scanPathInputBox.Visible = true;
        
        scanPathInputBox.SetText(defaultRoot);
        scanPathInputBox.ShowInputBox();
    }

    private static (string Key, string Label) StartScanHotKey => ("s", Strings.DiskSpaceStartScanHotKey);

    private Color StatusColour(DiskSpaceScanState? state) => state switch {
        DiskSpaceScanState.Scanning or 
            DiskSpaceScanState.Cancelling => appConfig.Theme.HeatmapStateScanning,
        DiskSpaceScanState.Completed      => appConfig.Theme.HeatmapStateCompleted,
        DiskSpaceScanState.Faulted        => appConfig.Theme.HeatmapStateFaulted,
                                        _ => ForegroundColour
    };

    private void TryCancelScan()
    {
        try {
            serviceController.GetService<DiskSpaceService>().CancelScan();
        }
        catch (InvalidOperationException) {
            // No DiskSpaceService registered (e.g. under test) - nothing to cancel.
        }
    }

    private void TryStartScan(string path)
    {
        try {
            serviceController.GetService<DiskSpaceService>().StartScan(path);
        }
        catch (InvalidOperationException) {
            // No DiskSpaceService registered (e.g. under test) - nothing to start.
        }
    }

    private void UpdateProgressMetre(DiskSpaceSpecs? specs)
    {
        double ratio = specs switch {
            null                                    => 0.0,
            { RootLevelFoldersTotal: > 0 }          => (double)specs.RootLevelFoldersCompleted / specs.RootLevelFoldersTotal,
            { State: DiskSpaceScanState.Completed } => 1.0,
                                                  _ => 0.0
        };

        if (rootFoldersSeries is not null) {
            rootFoldersSeries.Label = string.IsNullOrEmpty(specs?.RootPath) 
                ? Strings.DiskSpaceRootFolders
                : specs.RootPath;
        }

        progressMetre.SetValue(0, ratio);
    }
}
