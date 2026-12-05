using System.Diagnostics;
using System.Globalization;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Configuration;
using Task.Monitor.Resources;
using Task.Monitor.System;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.Process;
using WorkerTask = System.Threading.Tasks.Task;
    
namespace Task.Monitor.Gui.Controls.Processes;

public partial class ProcessInfoControl : Control
{
    private const int MenuViewWidth = 10;
    private const int NoProcessId   = -1;

    private readonly ServiceController serviceController;
    private readonly AppConfig         appConfig;
    private readonly ListView          processInfoView;
    private readonly ListView          menuView;
    private readonly ListView          modulesView;
    private readonly ListView          threadsView;
    private readonly ListView          handlesView;

    private readonly List<ListView>    tabControls = [];

    private WorkerTask?              workerTask;
    private CancellationTokenSource? cancellationTokenSource;

    private bool modulesLoaded;

    public ProcessInfoControl(
        ServiceController serviceController,
        ISystemTerminal   terminal,
        AppConfig         appConfig)
        : base(terminal)
    {
        this.serviceController = serviceController;
        this.appConfig         = appConfig;
        
        menuView = new ListView(terminal) {
            TabStop  = true,
            TabIndex = 1,
            Visible  = true
        };

        menuView.ColumnHeaders.Add(new ListViewColumnHeader(Strings.ProcessInfoMenuHeader));
        
        processInfoView = new ListView(terminal) {
            EnableScroll      = false,
            EnableRowSelect   = false,
            ShowColumnHeaders = true,
            TabStop           = true,
            TabIndex          = 2,
            Visible           = true,
        };

        processInfoView.ColumnHeaders
            .Add(new ListViewColumnHeader(Strings.ProcessInfoPidLabel))
            .Add(new ListViewColumnHeader(""));

        threadsView = new ListView(terminal) {
            EmptyListViewText = MsgThreadsNotLoaded,
            TabStop           = true,
            TabIndex          = 3,
            Visible           = true
        };

        threadsView.ColumnHeaders
            .Add(new ListViewColumnHeader(Strings.ProcessInfoThreadId))
            .Add(new ListViewColumnHeader(Strings.ProcessInfoState))
            .Add(new ListViewColumnHeader(Strings.ProcessInfoReason))
            .Add(new ListViewColumnHeader(Strings.ProcessInfoPriority))
            .Add(new ListViewColumnHeader(Strings.ProcessInfoStartAddress))
            .Add(new ListViewColumnHeader(Strings.ProcessInfoKernelTime))
            .Add(new ListViewColumnHeader(Strings.ProcessInfoUserTime))
            .Add(new ListViewColumnHeader(Strings.ProcessInfoTotalTime));
        
        modulesView = new ListView(terminal) {
            EmptyListViewText = MsgModulesNotLoaded,
            TabStop           = true,
            TabIndex          = 4,
            Visible           = false
        };

        modulesView.ColumnHeaders
            .Add(new ListViewColumnHeader(Strings.ProcessInfoModule))
            .Add(new ListViewColumnHeader(Strings.ProcessInfoPath));

        handlesView = new ListView(terminal) {
            EmptyListViewText = MsgNotYetImplemented,
            TabStop           = true,
            TabIndex          = 5,
            Visible           = false
        };

        handlesView.ColumnHeaders
            .Add(new ListViewColumnHeader(Strings.ProcessInfoId))
            .Add(new ListViewColumnHeader(Strings.ProcessInfoName));

        Controls
            .Add(processInfoView)
            .Add(menuView)
            .Add(modulesView)
            .Add(threadsView)
            .Add(handlesView);
        
        tabControls.AddRange(new [] {
            processInfoView,
            threadsView,
            modulesView,
            handlesView
        });
    }

    public bool AutoRefresh { get; set; } = true;

    internal static Lock DrawingLockForTests => DrawingLock;

    public override bool HasFocus => GetFocusedControl?.HasFocus ?? false;

    private bool HasProcess => SelectedProcessId >= 0;

    internal bool IsDetailActiveForTests => processInfoView.Visible;

    public void LoadProcess(int pid)
    {
        if (pid == SelectedProcessId) {
            return;
        }

        processInfoView.Items.Clear();
        modulesView.Items.Clear();
        
        SelectedProcessId = pid;
        modulesLoaded     = false;

        TryLoadProcessInfo();
        TryUpdateListViewThreadItems();

        if (modulesView.Visible) {
            TryUpdateListViewModuleItems();
        }

        Draw();
    }

    private void MenuViewOnItemClicked(object? sender, ListViewItemEventArgs e)
    {
        var menuListViewItem = e.Item as MenuListViewItem;
        SetActiveControl(menuListViewItem!.AssociatedControl);
        menuListViewItem.LoadItems?.Invoke();

        Clear();
        Resize();
        Draw();
    }

    private static string MsgLoading           => Strings.ProcessInfoLoading;

    private static string MsgModulesNotLoaded  => Strings.ProcessInfoModulesNotLoaded;

    private static string MsgNotYetImplemented => Strings.ProcessInfoNotImplemented;
    private static string MsgThreadsNotLoaded  => Strings.ProcessInfoThreadsNotLoaded;

    protected override void OnDraw()
    {
        ListView activeControl = tabControls.Single(ctrl => ctrl.Visible);
        menuView.Draw();
        activeControl.Draw();
    }

    protected override void OnGotFocus() => menuView.SetFocus();

    protected override void OnKeyPressed(ConsoleKeyInfo keyInfo, ref bool handled)
    {
        ListView activeControl = tabControls.Single(ctrl => ctrl.Visible);

        switch (keyInfo.Key) {
            case ConsoleKey.LeftArrow when GetFocusedControl == activeControl:
                menuView.SetFocus();
                handled = true;
                Draw();
                break;

            case ConsoleKey.RightArrow when GetFocusedControl == menuView:
                if (activeControl.Items.Count > 0) {
                    activeControl.SelectedIndex = 0;
                }

                activeControl.SetFocus();
                handled = true;
                Draw();
                break;

            default:
                GetFocusedControl?.KeyPressed(keyInfo, ref handled);
                break;
        }
    }

    protected override void OnLoad()
    {
        CommonControl.ThemeDefaults(this, appConfig.Theme);
        
        ListView[] listViews = [
            menuView, 
            processInfoView, 
            modulesView, 
            threadsView, 
            handlesView];

        foreach (var listView in listViews) {
            CommonControl.Theme(listView, appConfig.Theme);
        }

        menuView.Items.Add(
            new MenuListViewItem(
                processInfoView,
                Strings.ProcessInfoMenuDetail,
                appConfig.Theme.ListViewBackground,
                appConfig.Theme.ListViewForeground));

        menuView.Items.Add(
            new MenuListViewItem(
                threadsView,
                Strings.ProcessInfoMenuThreads,
                appConfig.Theme.ListViewBackground,
                appConfig.Theme.ListViewForeground));

        menuView.Items.Add(
            new MenuListViewItem(
                modulesView,
                Strings.ProcessInfoMenuModules,
                appConfig.Theme.ListViewBackground,
                appConfig.Theme.ListViewForeground) {
                LoadItems = TryUpdateListViewModuleItems
            });

        menuView.Items.Add(
            new MenuListViewItem(
                handlesView,
                Strings.ProcessInfoMenuHandles,
                appConfig.Theme.ListViewBackground,
                appConfig.Theme.ListViewForeground));

        TryLoadProcessInfo();
        TryUpdateListViewThreadItems();
        SetActiveControl(processInfoView);

        menuView.SetFocus();
        menuView.ItemClicked  += MenuViewOnItemClicked;
        menuView.SelectedIndex = 0;

        cancellationTokenSource = null;
        workerTask              = null;

        if (AutoRefresh) {
            CancellationTokenSource workerTokenSource = new();
            cancellationTokenSource = workerTokenSource;
            workerTask              = WorkerTask.Run(() => UpdateListViewThreadItemsLoop(workerTokenSource));

            Trace.WriteLine($"ProcessInfoControl worker task {nameof(workerTask)} spawned with id {workerTask.Id}.");
        }
        
        base.OnLoad();
    }

    protected override void OnResize()
    {
        menuView.X      = X;
        menuView.Y      = Y;
        menuView.Height = Height;
        menuView.Width  = MenuViewWidth;

        menuView.ColumnHeaders[0].Width = MenuViewWidth - 2;

        tabControls.ForEach(ctrl => {
            ctrl.X      = menuView.X + menuView.Width;
            ctrl.Y      = menuView.Y;
            ctrl.Height = menuView.Height;
            ctrl.Width  = Width - menuView.Width;
        });

        processInfoView.ColumnHeaders[(int)InfoColumns.Key].Width   = ColumnInfoKeyWidth;
        processInfoView.ColumnHeaders[(int)InfoColumns.Value].Width = processInfoView.Width - ColumnInfoKeyWidth - 2;

        modulesView.ColumnHeaders[(int)ModuleColumns.ModuleName].Width = ColumnModuleNameWidth;
        modulesView.ColumnHeaders[(int)ModuleColumns.FileName].Width   = modulesView.Width - ColumnModuleNameWidth - 2;
        
        threadsView.ColumnHeaders[(int)ThreadColumns.Id].Width                   = ColumnThreadIdWidth;
        threadsView.ColumnHeaders[(int)ThreadColumns.State].Width                = ColumnThreadStateWidth;
        threadsView.ColumnHeaders[(int)ThreadColumns.Reason].Width               = ColumnThreadReasonWidth;
        threadsView.ColumnHeaders[(int)ThreadColumns.Priority].Width             = ColumnThreadPriorityWidth;
        threadsView.ColumnHeaders[(int)ThreadColumns.Priority].RightAligned      = true;
        threadsView.ColumnHeaders[(int)ThreadColumns.StartAddress].Width         = ColumnThreadStartAddressWidth;
        threadsView.ColumnHeaders[(int)ThreadColumns.CpuKernelTime].Width        = ColumnThreadCpuKernelTimeWidth;
        threadsView.ColumnHeaders[(int)ThreadColumns.CpuKernelTime].RightAligned = true;
        threadsView.ColumnHeaders[(int)ThreadColumns.CpuUserTime].Width          = ColumnThreadCpuUserTimeWidth;
        threadsView.ColumnHeaders[(int)ThreadColumns.CpuUserTime].RightAligned   = true;
        threadsView.ColumnHeaders[(int)ThreadColumns.CpuTotalTime].Width         = ColumnThreadCpuTotalTimeWidth;
        threadsView.ColumnHeaders[(int)ThreadColumns.CpuTotalTime].RightAligned  = true;
        
        base.OnResize();
    }

    protected override void OnUnload()
    {
        lock (DrawingLock) {
            // Just cancel the token and don't wait, this used to
            // deadlock under KeyPressed (which can call Unload).
            cancellationTokenSource?.Cancel();
            cancellationTokenSource = null;

            processInfoView.Items.Clear();
            menuView.Items.Clear();
            modulesView.Items.Clear();
            threadsView.Items.Clear();
            handlesView.Items.Clear();

            modulesLoaded = false;
        }

        menuView.ItemClicked -= MenuViewOnItemClicked;

        base.OnUnload();
    }

    private ProcessService ProcessService => serviceController.GetService<ProcessService>();

    internal string ProcessTitle => processInfoView.HeaderText;

    public void ResetToDetailPane()
    {
        SetActiveControl(processInfoView);
        menuView.SelectedIndex = 0;
    }

    private static string ResolveProcessTitle(ProcessSample sample)
    {
        string name = !string.IsNullOrWhiteSpace(sample.ProcessName) ? sample.ProcessName
            : !string.IsNullOrWhiteSpace(sample.ModuleName) ? sample.ModuleName
            : Path.GetFileName(sample.FileName);

        return string.IsNullOrWhiteSpace(name)
            ? $"({sample.Pid})"
            : $"{name} ({sample.Pid})";
    }

    internal int SelectedMenuIndexForTests => menuView.SelectedIndex;

    public int SelectedProcessId { get; set; } = NoProcessId;

    internal void SelectMenuItemForTests(int index) =>
        MenuViewOnItemClicked(this, new ListViewItemEventArgs(menuView.Items[index]));

    private void SetActiveControl(Control activeControl)
    {
        tabControls.ForEach(ctrl => ctrl.Visible = false);
        activeControl.Visible = true;
    }

    private void SetProcessTitle(string title) =>
        tabControls.ForEach(ctrl => ctrl.HeaderText = title);

    internal TimeSpan ThreadRefreshInterval { get; set; } = TimeSpan.FromSeconds(1);

    private void TryLoadProcessInfo()
    {
        if (!HasProcess) {
            processInfoView.Items.Clear();
            SetProcessTitle(string.Empty);
            return;
        }

        try {
            ProcessSample? sample = ProcessService.Operations.GetProcessSample(SelectedProcessId);
            if (sample == null) {
                processInfoView.Items.Clear();
                SetProcessTitle(string.Empty);
                return;
            }

            SetProcessTitle(ResolveProcessTitle(sample));

            FileInfo finfo      = new(sample.FileName);
            FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(finfo.FullName);

            processInfoView.ColumnHeaders[0].Text = Strings.ProcessInfoPidLabel;
            processInfoView.ColumnHeaders[1].Text = SelectedProcessId.ToString();
            
            processInfoView.Items.Add(CommonControl.PropertyRow(Strings.ProcessInfoFile,        sample.ModuleName,                   appConfig.Theme));
            processInfoView.Items.Add(CommonControl.PropertyRow(Strings.ProcessInfoDescription, sample.FileDescription,              appConfig.Theme));
            processInfoView.Items.Add(CommonControl.PropertyRow(Strings.ProcessInfoPathLabel,   sample.CmdLine,                      appConfig.Theme));
            processInfoView.Items.Add(CommonControl.PropertyRow(Strings.ProcessInfoUser,        sample.UserName,                     appConfig.Theme));
            processInfoView.Items.Add(CommonControl.PropertyRow(Strings.ProcessInfoVersion,     fvi.FileVersion ?? string.Empty,     appConfig.Theme));
            processInfoView.Items.Add(CommonControl.PropertyRow(Strings.ProcessInfoSize,        finfo.Length.ToFormattedByteSize(),  appConfig.Theme));
            processInfoView.Items.Add(CommonControl.PropertyRow(Strings.ProcessInfoSizeOnDisk,  string.Format(CultureInfo.CurrentCulture, Strings.ProcessInfoBytes, finfo.Length), appConfig.Theme));
        }
        catch (Exception ex) {
            ExceptionHelper.LogException(ex, $"Error loading ProcessInfo for pid {SelectedProcessId}.");

            processInfoView.Items.Add(CommonControl.PropertyRow(
                Strings.ProcessInfoError,
                ex.Message,
                appConfig.Theme,
                appConfig.Theme.Error));
        }
    }
    
    private void TryUpdateListViewModuleItems()
    {
        if (!HasProcess) {
            modulesView.Items.Clear();
            modulesView.EmptyListViewText = string.Empty;
            return;
        }

        if (modulesLoaded) {
            return;
        }

        lock (DrawingLock) {
            try {
                modulesView.EmptyListViewText = MsgLoading;
                modulesView.Items.Clear();
                modulesView.Draw();

                List<ModuleInfo> modules = ProcessService.Operations.GetModules(SelectedProcessId)
                    .OrderBy(m => m.ModuleName)
                    .ToList();

                if (modules.Count > 0) {
                    foreach (var moduleInfo in modules) {
                        modulesView.Items.Add(new ModuleListViewItem(moduleInfo, appConfig));
                    }
                }
                else {
                    Trace.WriteLine($"GetModules returned 0 for pid {SelectedProcessId}.");
                }

                modulesLoaded = true;
            }
            catch (Exception ex) {
                ExceptionHelper.LogException(ex, $"Error loading ModuleInfos for pid {SelectedProcessId}.");
            }
            finally {
                modulesView.EmptyListViewText = MsgModulesNotLoaded;
            }
        }
    }
    
    private void TryUpdateListViewThreadItems()
    {
        lock (DrawingLock) {
            if (!HasProcess) {
                threadsView.Items.Clear();
                threadsView.EmptyListViewText = string.Empty;
                return;
            }

            threadsView.EmptyListViewText = MsgThreadsNotLoaded;

            try {
                List<ThreadInfo> threads = ProcessService.Operations.GetThreads(SelectedProcessId)
                    .OrderByDescending(t => t.CpuTotalTime.Ticks)
                    .ToList();

                if (threads.Count == 0) {
                    threadsView.Items.Clear();
                    Trace.WriteLine($"GetThreads returned 0 for pid {SelectedProcessId}.");
                    return;
                }

                int selectedIndex = threadsView.SelectedIndex;

                HashSet<int> sortedThreadIds = new(threads.Count);
                
                for (int i = 0; i < threads.Count; i++) {
                    sortedThreadIds.Add(threads[i].ThreadId);
                }
                
                for (int i = threadsView.Items.Count - 1; i >= 0; i--) {
                    var item = (ThreadListViewItem)threadsView.Items[i];

                    if (!sortedThreadIds.Contains(item.ThreadId)) {
                        threadsView.Items.RemoveAt(i);
                    }
                }

                var threadLookup = threadsView.Items.Cast<ThreadListViewItem>().ToDictionary(t => t.ThreadId);

                for (int i = 0; i < threads.Count; i++) {
                    if (threadLookup.TryGetValue(threads[i].ThreadId, out var foundItem)) {
                        foundItem.UpdateItem(threads[i]);
                        int insertAt = Math.Min(i, threadsView.Items.Count - 1);
                        threadsView.Items.Remove(foundItem);
                        threadsView.Items.InsertAt(insertAt, foundItem);
                    }
                    else {
                        ThreadListViewItem item = new(threads[i], appConfig);
                        threadsView.Items.InsertAt(i, item);
                    }
                }

                if (threadsView.Items.Count > 0) {
                    threadsView.SelectedIndex = selectedIndex >= 0 && selectedIndex < threadsView.Items.Count
                        ? selectedIndex
                        : 0;
                }
            }
            catch (Exception ex) {
                ExceptionHelper.LogException(ex, $"Error loading ThreadInfos for pid {SelectedProcessId}.");
            }
        }
    }

    private void UpdateListViewThreadItemsLoop(CancellationTokenSource tokenSource)
    {
        CancellationToken token = tokenSource.Token;

        try {
            while (!token.WaitHandle.WaitOne(ThreadRefreshInterval)) {
                lock (DrawingLock) {
                    if (token.IsCancellationRequested) {
                        break;
                    }

                    if (threadsView.Visible) {
                        TryUpdateListViewThreadItems();
                        Draw();
                    }
                }
            }
        }
        catch (Exception ex) {
            ExceptionHelper.LogException(ex, "ProcessInfoControl worker task failed.");
        }
        finally {
            tokenSource.Dispose();
        }

        Trace.WriteLine("ProcessInfoControl CancellationToken signalled.");
    }

    internal WorkerTask? WorkerTaskForTests => workerTask;
}
