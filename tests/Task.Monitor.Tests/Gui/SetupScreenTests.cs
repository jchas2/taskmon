using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using Moq;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Configuration;
using Task.Monitor.Gui;
using Task.Monitor.Gui.Controls.Cpu;
using Task.Monitor.Gui.Controls.Summary2.Layout;
using Task.Monitor.Resources;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.Chart;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Screens;
using Task.Monitor.Tests.Common;
using Task.Monitor.Tests.Gui.Controls.Summary2;

namespace Task.Monitor.Tests.Gui;

public sealed class SetupScreenTests
{
    private const string RestartHint = "Restart taskmon to use the new language";

    private static readonly string[] TabNames =
        ["generalView", "columnsView", "themeView", "layoutView", "metreView", "delayView", "languageView"];

    private readonly RunContextHelper  runContextHelper;
    private readonly RunContext        runContext;
    private readonly ScreenApplication screenApp;

    public SetupScreenTests()
    {
        runContextHelper = new RunContextHelper();
        runContext       = runContextHelper.GetRunContext();
        screenApp        = new ScreenApplication(runContext.Terminal);
    }

    [Fact]
    public void SetupScreen_Canary_Test() =>
        Assert.Equal(15, CanaryTestHelper.GetPropertyCount<SetupScreen>());

    private static ListView ActivateLayoutsTab(SetupScreen setupScreen)
    {
        foreach (ListView tab in setupScreen.Controls.OfType<ListView>().Where(c => TabNames.Contains(c.Name))) {
            tab.Visible = tab.Name == "layoutView";
        }

        ListView layoutView = TabView(setupScreen, "layoutView");
        layoutView.SetFocus();
        return layoutView;
    }

    [Fact]
    public void A_US_English_UI_Spells_The_Meters_Menu_And_Header_The_US_Way()
    {
        using IDisposable _ = UiCulture.Use(UiCulture.American);

        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        ListView menuView  = setupScreen.Controls.OfType<ListView>().Single(c => c.Name == "menuView");
        ListView metreView = setupScreen.Controls.OfType<ListView>().Single(c => c.Name == "metreView");

        Assert.Contains("METERS", menuView.Items.Select(item => item.Text));
        Assert.Equal("Meter Styles", metreView.ColumnHeaders[0].Text);

        setupScreen.Unload();
    }

    private string CapturedOutput() =>
        string.Concat(runContextHelper.terminal.Invocations
            .Where(invocation => invocation.Method.Name == "Write"
                && invocation.Arguments.Count == 1
                && invocation.Arguments[0] is string)
            .Select(invocation => (string)invocation.Arguments[0]!));

    [Fact]
    public void Categories_Menu_Ends_At_Language_With_No_Process_Limit()
    {
        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        ListView menuView = setupScreen.Controls.OfType<ListView>().Single(c => c.Name == "menuView");

        Assert.Equal(
            ["GENERAL", "COLUMNS", "THEMES", "LAYOUTS", "METRES", "DELAY", "LANGUAGE"],
            menuView.Items.Select(item => item.Text));

        setupScreen.Unload();
    }

    [Fact]
    public void Constructor_With_Null_RunContext_Throws_NullReferenceException() =>
        Assert.Throws<NullReferenceException>(() => new SetupScreen(null!, screenApp));

    [Fact]
    public void Constructor_With_Valid_Run_Context_Initialises_Successfully()
    {
        SetupScreen setupScreen = new(runContext, screenApp);

        Assert.NotNull(setupScreen);
    }

    public static TheoryData<string, string> ControlSettingData()
        => new() {
            { "GENERAL",                                           "menuView" },
            { "COLUMNS",                                           "menuView" },
            { "THEMES",                                            "menuView" },
            { "METRES",                                            "menuView" },
            { "DELAY",                                             "menuView" },
            { "LAYOUTS",                                           "menuView" },
            { "LANGUAGE",                                          "menuView" },

            { "CPU %",                                             "columnsView" },
            { "Average CPU %",                                     "columnsView" },
            { "Max CPU %",                                         "columnsView" },
            { "Average GPU %",                                     "columnsView" },
            { "Max GPU %",                                         "columnsView" },
            { "Average Memory",                                    "columnsView" },
            { "Max Memory",                                        "columnsView" },
            { "Average Disk",                                      "columnsView" },
            { "Max Disk",                                          "columnsView" },
            { "Path",                                              "columnsView" },

            { "Confirm Task delete",                               "generalView" },
#if __WIN32__
            { "Highlight Windows Services",                        "generalView" },
#endif
#if __APPLE__
            { "Highlight daemons",                                 "generalView" },
#endif
#if __LINUX__
            { "Highlight daemons",                                 "generalView" },
#endif
            { "Highlight changed values",                          "generalView" },
            { "Enable multiple process selection",                 "generalView" },
            { "Show CPU chart label numerically",                  "generalView" },
            { "Show GPU chart label numerically",                  "generalView" },
#if __APPLE__
            { "Show NPU chart label numerically",                  "generalView" },
#endif
            { "Show Memory chart label numerically",               "generalView" },
            { "Show GPU Memory chart label numerically",           "generalView" },
#if __WIN32__
            { "Show Virtual memory chart label numerically",       "generalView" },
#endif
#if __APPLE__
            { "Show Swap memory chart label numerically",          "generalView" },
#endif
#if __LINUX__
            { "Show Swap memory chart label numerically",          "generalView" },
#endif
            { "Show Disk chart label numerically",                 "generalView" },
            { "Show Network chart label numerically",              "generalView" },
            { "Show chart Y axis scale",                           "generalView" },
            { "Show grid on large charts",                         "generalView" },
            { "Show grid on small charts (CPU cores, Performance panels)", "generalView" },
            { "Show tips in the footer",                           "generalView" },
#if __WIN32__
            { "Use Irix mode for per-process CPU% (individual core saturation)",     "generalView" },
#endif
#if __APPLE__
            { "Use Irix mode for per-process CPU% (Activity Monitor)",               "generalView" },
#endif
#if __LINUX__
            { "Use Irix mode for per-process CPU% (as in top)",                      "generalView" },
#endif
            { Constants.Sections.ThemeTaskmonDefault,              "themeView" },
            { Constants.Sections.ThemeMsDos,                       "themeView" },
            
            { "Blocks",                                            "metreView" },
            { "Bars",                                              "metreView" },
            { "Dots",                                              "metreView" },
            
            { "Fast (500 ms)",                                     "delayView" },
            { "High (1000 ms)",                                    "delayView" },
            { "Normal (1500 ms)",                                  "delayView" },
            { "Slow (3000 ms)",                                    "delayView" },

            { "Deutsch",                                           "languageView" },
            { "English (United States)",                           "languageView" },
            { "Português (Brasil)",                                "languageView" },
        };

    [Fact]
    public void Default_Properties_After_Construction_Have_Default_Values()
    {
        SetupScreen setupScreen = new(runContext, screenApp);

        Assert.Equal(ConsolePalette.Black, setupScreen.BackgroundColour);
        Assert.NotEmpty(setupScreen.Controls);
        Assert.Equal(ConsolePalette.White, setupScreen.ForegroundColour);
        Assert.Equal(0, setupScreen.Height);
        Assert.NotNull(setupScreen.Name);
        Assert.Empty(setupScreen.Name);
        Assert.True(0 == setupScreen.TabIndex);
        Assert.False(setupScreen.TabStop);
        Assert.True(setupScreen.Visible);
        Assert.Equal(0, setupScreen.Width);
        Assert.Equal(0, setupScreen.X);
        Assert.Equal(0, setupScreen.Y);
    }

    [Fact]
    public void Delay_Tab_Keeps_An_Unlisted_Delay_As_A_Selected_Custom_Row()
    {
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());
        runContext.AppConfig.DelayInMilliseconds = 2000;

        SetupScreen setupScreen = new(runContext, screenApp) { Width = 100, Height = 30 };
        setupScreen.Load();

        ListView delayView = TabView(setupScreen, "delayView");

        Assert.Equal(
            ["Fast (500 ms)", "High (1000 ms)", "Normal (1500 ms)", "Custom (2000 ms)", "Slow (3000 ms)"],
            delayView.Items.Select(item => item.Text));
        Assert.Equal("Custom (2000 ms)", delayView.SelectedItem?.Text);

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.F10,
            false,
            false,
            false), ref handled);

        Assert.Equal(2000, runContext.AppConfig.DelayInMilliseconds);

        setupScreen.Unload();
    }

    [Fact]
    public void Delay_Tab_Selects_The_Option_Matching_The_Configured_Delay()
    {
        runContext.AppConfig.DelayInMilliseconds = 1500;

        SetupScreen setupScreen = new(runContext, screenApp) { Width = 100, Height = 30 };
        setupScreen.Load();

        ListView delayView = TabView(setupScreen, "delayView");

        Assert.Equal(4, delayView.Items.Count);
        Assert.Equal("Normal (1500 ms)", delayView.SelectedItem?.Text);

        setupScreen.Unload();
    }

    [Fact]
    public void Draw_After_Resize_Shows_Menu_And_Tab_Row_Text()
    {
        SetupScreen setupScreen = new(runContext, screenApp) {
            Width  = 100,
            Height = 30
        };

        setupScreen.Load();
        setupScreen.Resize();
        setupScreen.Draw();

        string output = CapturedOutput();

        Assert.Contains("GENERAL", output);
        Assert.Contains("COLUMNS", output);
        Assert.Contains("LAYOUTS", output);
        Assert.Contains("Confirm Task delete", output);

        setupScreen.Unload();
    }

    [Fact]
    public void Draw_Uses_Theme_Colours()
    {
        runContext.AppConfig.Theme.Background = ConsolePalette.Magenta;
        runContext.AppConfig.Theme.Foreground = ConsolePalette.DarkCyan;
        
        SetupScreen setupScreen = new(runContext, screenApp)
        {
            Visible = true,
            Width   = 80,
            Height  = 25
        };

        List<Color> capturedBgColors = [];
        List<Color> capturedFgColors = [];

        runContextHelper.terminal.SetupSet(t => t.BackgroundColor = It.IsAny<Color>())
            .Callback<Color>(color => capturedBgColors.Add(color));
        runContextHelper.terminal.SetupSet(t => t.ForegroundColor = It.IsAny<Color>())
            .Callback<Color>(color => capturedFgColors.Add(color));

        setupScreen.Load();
        setupScreen.Draw();

        Assert.NotEmpty(capturedBgColors);
        Assert.NotEmpty(capturedFgColors);
        Assert.Contains(ConsolePalette.Magenta, capturedBgColors);
        Assert.Contains(ConsolePalette.DarkCyan, capturedFgColors);
    }

    [Fact]
    public void Enter_On_A_Layout_Opens_It_In_The_Designer()
    {
        ScreenApplication localScreenApp = new(runContext.Terminal);
        LayoutDesignerScreen designer    = new(runContext);
        localScreenApp.RegisterScreen(designer);

        SetupScreen setupScreen = new(runContext, localScreenApp) { Width = 100, Height = 30 };
        localScreenApp.RegisterScreen(setupScreen);
        setupScreen.Load();

        ListView layoutView = ActivateLayoutsTab(setupScreen);
        SelectRow(layoutView, "Classic Monitoring 1");

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\r',
            ConsoleKey.Enter,
            false,
            false,
            false), ref handled);

        Assert.True(handled);
        Assert.Equal("Classic Monitoring 1", designer.LayoutName);
        Assert.Equal(
            [PaneControlType.CpuCores, PaneControlType.MemoryMetre, PaneControlType.VirtualMemoryMetre, PaneControlType.Process],
            designer.Tree.Panes().Select(p => p.Pane.ControlType));
    }

    [Fact]
    public void Enter_On_New_Layout_Opens_An_Unnamed_Empty_Pane_In_The_Designer()
    {
        ScreenApplication localScreenApp = new(runContext.Terminal);
        LayoutDesignerScreen designer    = new(runContext);
        designer.Open(TestLayouts.Example(), "Leftover From Before");
        localScreenApp.RegisterScreen(designer);

        SetupScreen setupScreen = new(runContext, localScreenApp) { Width = 100, Height = 30 };
        setupScreen.Load();

        ListView layoutView = ActivateLayoutsTab(setupScreen);
        SelectRow(layoutView, "+ New Layout");

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\r',
            ConsoleKey.Enter,
            false,
            false,
            false), ref handled);

        Assert.True(handled);
        Assert.Null(designer.LayoutName);
        // Replaces the leftover multi-pane tree from the previous visit, not just its name.
        Assert.Equal(PaneControlType.Empty, Assert.Single(designer.Tree.Panes()).Pane.ControlType);
    }

    [Fact]
    public void Enter_While_The_Category_Menu_Has_Focus_Does_Not_Open_The_Designer()
    {
        ScreenApplication localScreenApp = new(runContext.Terminal);
        LayoutDesignerScreen designer    = new(runContext);
        localScreenApp.RegisterScreen(designer);

        SetupScreen setupScreen = new(runContext, localScreenApp) { Width = 100, Height = 30 };
        setupScreen.Load();

        ActivateLayoutsTab(setupScreen);
        TabView(setupScreen, "menuView").SetFocus();

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\r',
            ConsoleKey.Enter,
            false,
            false,
            false), ref handled);

        Assert.False(handled);

        setupScreen.Unload();
    }

    [Fact]
    public void F10_Keeps_The_Screens_In_Their_Language_Until_The_Next_Start()
    {
        // F10 also pushes the sampling settings onto the running ProcessService.
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());
        string running = CultureInfo.CurrentUICulture.Name;

        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        SelectRow(TabView(setupScreen, "languageView"), "Deutsch");
        PressF10(setupScreen);

        Assert.Equal("de", runContext.AppConfig.UiLanguage);
        Assert.Equal(running, CultureInfo.CurrentUICulture.Name);

        setupScreen.Unload();
    }

    [Fact]
    public void F10_Leaves_A_Language_Written_Another_Way_As_It_Is()
    {
        // F10 also pushes the sampling settings onto the running ProcessService.
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());
        runContext.AppConfig.UiLanguage = "it-IT";

        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        PressF10(setupScreen);

        Assert.Equal("it-IT", runContext.AppConfig.UiLanguage);

        setupScreen.Unload();
    }

    [Fact]
    public void F10_Makes_The_Highlighted_Layout_The_Summary_Default()
    {
        // F10 also pushes the sampling settings onto the running ProcessService.
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());

        SetupScreen setupScreen = new(runContext, screenApp) { Width = 100, Height = 30 };
        setupScreen.Load();

        SelectRow(TabView(setupScreen, "layoutView"), "Disk Essentials");

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.F10,
            false,
            false,
            false), ref handled);

        Assert.Equal("Disk Essentials", runContext.AppConfig.DefaultLayout?.Name);

        setupScreen.Unload();
    }

    [Fact]
    public void F10_Saves_And_Applies_The_Highlighted_Delay()
    {
        // F10 also pushes the sampling settings onto the running ProcessService.
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());

        SetupScreen setupScreen = new(runContext, screenApp) { Width = 100, Height = 30 };
        setupScreen.Load();

        SelectRow(TabView(setupScreen, "delayView"), "Fast (500 ms)");

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.F10,
            false,
            false,
            false), ref handled);

        Assert.Equal(500, runContext.AppConfig.DelayInMilliseconds);
        Assert.Equal(500, runContext.ServiceController.Delay);

        setupScreen.Unload();
    }

    [Theory]
    [InlineData("Deutsch",                  "de")]
    [InlineData("English (United Kingdom)", "en-GB")]
    [InlineData("Português (Brasil)",       "pt-BR")]
    public void F10_Saves_The_Highlighted_Language(string row, string expected)
    {
        // F10 also pushes the sampling settings onto the running ProcessService.
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());

        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        SelectRow(TabView(setupScreen, "languageView"), row);
        PressF10(setupScreen);

        Assert.Equal(expected, runContext.AppConfig.UiLanguage);

        setupScreen.Unload();
    }

    [Fact]
    public void F10_That_Fails_To_Save_Shows_A_Message_Until_It_Is_Dismissed()
    {
        // F10 also pushes the sampling settings onto the running ProcessService.
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());
        runContextHelper.fileSystem.Setup(fs => fs.FileExists(It.IsAny<string>())).Returns(true);
        runContextHelper.fileSystem.Setup(fs => fs.ReadAllText(It.IsAny<string>())).Throws(new IOException("Disk unavailable"));

        SetupScreen setupScreen = new(runContext, screenApp) { Width = 100, Height = 30 };
        setupScreen.Load();
        setupScreen.Resize();

        try {
            runContextHelper.terminal.Invocations.Clear();

            bool handled = false;

            setupScreen.KeyPressed(new ConsoleKeyInfo(
                '\0',
                ConsoleKey.F10,
                false,
                false,
                false), ref handled);

            Assert.True(handled);
            Assert.False(Control.RedrawEnabled);
            Assert.Contains("Save Failed", CapturedOutput());
            Assert.Contains("An error occurred saving config.", CapturedOutput());

            handled = false;

            setupScreen.KeyPressed(new ConsoleKeyInfo(
                '\r',
                ConsoleKey.Enter,
                false,
                false,
                false), ref handled);

            Assert.True(handled);
            Assert.True(Control.RedrawEnabled);
        }
        finally {
            // The message box turns off the process-wide Control.RedrawEnabled until it is dismissed -
            // always restore, so a failed assertion doesn't break every subsequent test.
            Control.RedrawEnabled = true;
        }

        setupScreen.Unload();
    }

    [Fact]
    public void F10_With_New_Layout_Highlighted_Keeps_The_Current_Default()
    {
        // F10 also pushes the sampling settings onto the running ProcessService (ApplySamplingSettings).
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());

        SetupScreen setupScreen = new(runContext, screenApp) { Width = 100, Height = 30 };
        setupScreen.Load();

        SelectRow(TabView(setupScreen, "layoutView"), "+ New Layout");

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.F10,
            false,
            false,
            false), ref handled);

        Assert.Equal("Taskmon Essentials 1", runContext.AppConfig.DefaultLayout?.Name);

        setupScreen.Unload();
    }

    [Fact]
    public void F10_With_The_System_Default_Highlighted_Clears_The_Language()
    {
        // F10 also pushes the sampling settings onto the running ProcessService (ApplySamplingSettings).
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());
        runContext.AppConfig.UiLanguage = "de";

        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        TabView(setupScreen, "languageView").SelectedIndex = 0;
        PressF10(setupScreen);

        Assert.Equal(string.Empty, runContext.AppConfig.UiLanguage);

        setupScreen.Unload();
    }

    [Fact]
    public void Highlighting_A_Layout_Outlines_Its_Panes()
    {
        SetupScreen setupScreen = ShowTab("layoutView", width: 130);
        ListView layoutView     = TabView(setupScreen, "layoutView");

        SelectRow(layoutView, "Classic Monitoring 1");
        layoutView.SetFocus();

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.DownArrow,
            false,
            false,
            false), ref handled);

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.UpArrow,
            false,
            false,
            false), ref handled);

        Assert.Equal(
            new[] { "CPU Cores", "Memory Metre", "Process", "Virtual Memory Metre" },
            setupScreen.Preview!.PaneControls.Values.Cast<EmptyPaneControl>().Select(outline => outline.Label).Order());

        setupScreen.Unload();
    }

    [Fact]
    public void Highlighting_A_Metre_Style_Restyles_The_Preview_But_Not_The_Saved_Style()
    {
        MetreControlStyle saved = runContext.AppConfig.MetreStyle;
        SetupScreen setupScreen = ShowTab("metreView", width: 130);
        ListView metreView      = TabView(setupScreen, "metreView");
        string otherName        = metreView.Items.Take(2).Select(item => item.Text).First(name => name != saved.ToString());
        MetreControlStyle other = Enum.Parse<MetreControlStyle>(otherName);

        SelectRow(metreView, otherName);
        metreView.SetFocus();

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.DownArrow,
            false,
            false,
            false), ref handled);

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.UpArrow,
            false,
            false,
            false), ref handled);

        Chart chart = setupScreen.Preview!.PaneControls.Values.OfType<Chart>().First();

        Assert.Equal(other, chart.MetreStyle);
        Assert.Equal(saved, runContext.AppConfig.MetreStyle);

        setupScreen.Unload();
    }

    [Fact]
    public void Highlighting_A_Theme_Recolours_The_Preview_But_Not_The_Saved_Theme()
    {
        Theme saved        = runContext.AppConfig.Theme;
        bool preferIndexed = ConsolePalette.PreferIndexedColours;

        SetupScreen setupScreen = ShowThemesTab(width: 130);
        ListView themeView      = TabView(setupScreen, "themeView");
        string otherName        = themeView.Items.Take(2).Select(item => item.Text).First(name => name != saved.Name);
        Theme other             = runContext.AppConfig.Themes.First(t => t.Name == otherName);

        try {
            SelectRow(themeView, other.Name);
            themeView.SetFocus();

            bool handled = false;

            setupScreen.KeyPressed(new ConsoleKeyInfo(
                '\0',
                ConsoleKey.DownArrow,
                false,
                false,
                false), ref handled);

            setupScreen.KeyPressed(new ConsoleKeyInfo(
                '\0',
                ConsoleKey.UpArrow,
                false,
                false,
                false), ref handled);

            Chart chart = setupScreen.Preview!.PaneControls.Values.OfType<Chart>().First();

            Assert.Equal(other.ChartBorderForeground, chart.BorderForegroundColour);
            Assert.Same(saved, runContext.AppConfig.Theme);
        }
        finally {
            ConsolePalette.PreferIndexedColours = preferIndexed;
            setupScreen.Unload();
        }
    }

    [Fact]
    public void Language_Tab_Footer_Says_A_New_Language_Needs_A_Restart()
    {
        SetupScreen setupScreen = ShowTab("languageView", width: 100);
        setupScreen.Draw();

        Assert.EndsWith(RestartHint, TabView(setupScreen, "languageView").FooterText);

        setupScreen.Unload();
    }

    [Theory]
    [InlineData("de",    "Deutsch")]
    [InlineData("it-IT", "Italiano")]
    [InlineData("de-AT", "Deutsch")]
    [InlineData("en-US", "English (United States)")]
    public void Language_Tab_Highlights_The_Configured_Language(string configured, string expected)
    {
        runContext.AppConfig.UiLanguage = configured;

        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        ListView languageView = TabView(setupScreen, "languageView");

        Assert.Equal(expected, languageView.SelectedItem?.Text);
        Assert.Equal(UiLanguage.Choices.Count + 1, languageView.Items.Count);

        setupScreen.Unload();
    }

    [Fact]
    public void Language_Tab_Highlights_The_System_Default_When_No_Language_Is_Configured()
    {
        runContext.AppConfig.UiLanguage = string.Empty;

        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        Assert.Equal(0, TabView(setupScreen, "languageView").SelectedIndex);

        setupScreen.Unload();
    }

    [Fact]
    public void Language_Tab_Keeps_An_Unlisted_Language_As_A_Highlighted_Row()
    {
        runContext.ServiceController.AddService(new Task.Monitor.System.Services.Process.ProcessService());
        runContext.AppConfig.UiLanguage = "en-AU";

        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        ListView languageView = TabView(setupScreen, "languageView");

        Assert.Equal("en-AU (from taskmon.ini)", languageView.SelectedItem?.Text);
        Assert.Equal(UiLanguage.Choices.Count + 2, languageView.Items.Count);

        PressF10(setupScreen);

        Assert.Equal("en-AU", runContext.AppConfig.UiLanguage);

        setupScreen.Unload();
    }

    [Fact]
    public void Language_Tab_Lists_The_System_Default_Then_Each_Language_In_Its_Own_Name()
    {
        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        ListView languageView = TabView(setupScreen, "languageView");

        Assert.Equal($"System default: {UiLanguage.SystemChoice().NativeName}", languageView.Items[0].Text);
        Assert.Equal(
            ["Dansk", "Deutsch", "English (United Kingdom)", "English (United States)", "Español",
             "Français", "Italiano", "Nederlands", "Polski", "Português (Brasil)"],
            languageView.Items.Skip(1).Select(item => item.Text));

        setupScreen.Unload();
    }

    [Theory]
    [InlineData(UiCulture.British)]
    [InlineData(UiCulture.American)]
    [InlineData(UiCulture.BrazilianPortuguese)]
    [InlineData(UiCulture.Danish)]
    [InlineData(UiCulture.Dutch)]
    [InlineData(UiCulture.French)]
    [InlineData(UiCulture.German)]
    [InlineData(UiCulture.Italian)]
    [InlineData(UiCulture.Polish)]
    [InlineData(UiCulture.Spanish)]
    public void Language_Tab_Shows_Its_Whole_Restart_Hint_At_80_Columns(string cultureName)
    {
        using IDisposable _ = UiCulture.Use(cultureName);
        SetupScreen setupScreen = ShowTab("languageView", width: 80);

        runContextHelper.terminal.Invocations.Clear();
        setupScreen.Draw();

        string visible = Regex.Replace(CapturedOutput(), @"\x1b\[[0-9;]*[A-Za-z]", string.Empty);

        Assert.Contains($"─ {Strings.SetupLanguageRestartHint} ─", visible);

        setupScreen.Unload();
    }

    [Fact]
    public void Layouts_Tab_Lists_New_Layout_Then_The_Summary_Layouts_With_The_Default_Highlighted()
    {
        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        ListView layoutView = TabView(setupScreen, "layoutView");
        List<string> rows   = Enumerable.Range(0, layoutView.Items.Count).Select(i => layoutView.Items[i].Text).ToList();

        Assert.Equal("+ New Layout", rows[0]);
        Assert.Equal(
            runContext.AppConfig.Layouts.Select(l => l.Name).OrderBy(n => n),
            rows.Skip(1));
        Assert.Equal("Taskmon Essentials 1", layoutView.SelectedItem?.Text);

        setupScreen.Unload();
    }

    [Fact]
    public void Layouts_Tab_Shares_Its_Width_With_An_Outline_Preview()
    {
        SetupScreen setupScreen = ShowTab("layoutView", width: 130);

        Assert.NotNull(setupScreen.Preview);
        Assert.All(setupScreen.Preview!.PaneControls.Values, pane => Assert.IsType<EmptyPaneControl>(pane));
        Assert.Equal((130 - 23) / 2, TabView(setupScreen, "layoutView").Width);

        setupScreen.Unload();
    }

    [Fact]
    public void Leaving_The_Themes_Tab_Unloads_The_Preview()
    {
        SetupScreen setupScreen = ShowThemesTab(width: 130);

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.UpArrow,
            false,
            false,
            false), ref handled);

        Assert.Null(setupScreen.Preview);
        Assert.True(TabView(setupScreen, "columnsView").Visible);

        setupScreen.Unload();
    }

    [Fact]
    public void Load_Calls_OnLoad_Sets_CursorVisible_False()
    {
        SetupScreen setupScreen = new(runContext, screenApp);
        runContextHelper.terminal.SetupSet(t => t.CursorVisible = false).Verifiable();

        setupScreen.Load();

        runContextHelper.terminal.VerifySet(t => t.CursorVisible = false, Times.AtLeastOnce);
        
        setupScreen.Unload();
    }

    [Theory]
    [MemberData(nameof(ControlSettingData))]
    public void Load_Initialises_Control_With_Settings(string setting, string controlName)
    {
        SetupScreen setupScreen = new(runContext, screenApp);
        setupScreen.Load();

        Assert.NotNull(setupScreen.Controls);
        Assert.NotEmpty(setupScreen.Controls);

        ListView listView = setupScreen.Controls
            .OfType<ListView>()
            .Single(c => c.Name == controlName);

        bool result = listView.Items.Any(item => item.Text == setting);

        Assert.True(result);
        
        setupScreen.Unload();
    }

    [Fact]
    public void Load_Initialises_Header_Table()
    {
        runContextHelper.fileSystem.Setup(fs => fs.DirectoryExists(It.IsAny<string>())).Returns(true);

        string configFile       = runContext.AppConfig.DefaultConfigFilePath!;
        string header           = $"Config file: {configFile}";
        SetupScreen setupScreen = new(runContext, screenApp);

        Assert.True(Path.IsPathRooted(configFile));
        setupScreen.Load();

        Assert.NotNull(setupScreen.Controls);
        Assert.NotEmpty(setupScreen.Controls);

        ListView headerView = setupScreen.Controls
            .OfType<ListView>()
            .Single(c => c.Name == nameof(headerView));
        
        Assert.Equal(header, Assert.Single(headerView.Items).Text);
        
        setupScreen.Unload();
    }

    [Fact]
    public void Load_Sets_General_View_Visible_By_Default()
    {
        SetupScreen setupScreen = new(runContext, screenApp);

        setupScreen.Load();
        
        ListView generalView = setupScreen.Controls
            .OfType<ListView>()
            .Single(c => c.Name == nameof(generalView));

        Assert.True(generalView.Visible);
    }

    [Fact]
    public void Metres_Tab_Shares_Its_Width_With_A_Charts_And_Cores_Preview()
    {
        SetupScreen setupScreen = ShowTab("metreView", width: 130);

        Assert.NotNull(setupScreen.Preview);
        Assert.Single(setupScreen.Preview!.PaneControls.Values.OfType<CpuCoresControl>());
        Assert.Equal((130 - 23) / 2, TabView(setupScreen, "metreView").Width);

        setupScreen.Unload();
    }

    [Fact]
    public void N_Key_On_A_Different_Tab_Does_Nothing()
    {
        // N key is used to add new layouts when LAYOUTS is focused.
        // GENERAL is the active tab by default, not LAYOUTS.
        ScreenApplication localScreenApp = new(runContext.Terminal);
        LayoutDesignerScreen designer    = new(runContext);
        localScreenApp.RegisterScreen(designer);

        SetupScreen setupScreen = new(runContext, localScreenApp);
        setupScreen.Load(); 

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            'n',
            ConsoleKey.N,
            false,
            false,
            false), ref handled);

        Assert.False(handled);

        setupScreen.Unload();
    }

    [Fact]
    public void N_Key_On_The_Layouts_Tab_Opens_The_Layout_Designer_On_A_Fresh_Tree()
    {
        ScreenApplication localScreenApp = new(runContext.Terminal);
        LayoutDesignerScreen designer    = new(runContext);
        localScreenApp.RegisterScreen(designer);

        SetupScreen setupScreen = new(runContext, localScreenApp);
        setupScreen.Load();

        foreach (ListView tab in setupScreen.Controls.OfType<ListView>().Where(c => TabNames.Contains(c.Name))) {
            tab.Visible = tab.Name == "layoutView";
        }

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            'n',
            ConsoleKey.N,
            false,
            false,
            false), ref handled);

        Assert.True(handled);
        Assert.Null(designer.LayoutName);
        Assert.Equal(PaneControlType.Empty, Assert.Single(designer.Tree.Panes()).Pane.ControlType);

        setupScreen.Unload();
    }

    private static void PressF10(SetupScreen setupScreen)
    {
        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.F10,
            false,
            false,
            false), ref handled);
    }

    [Theory]
    [InlineData(45, Statistics.Process | Statistics.Pid | Statistics.Cpu)]
    [InlineData(56, Statistics.Process | Statistics.Pid | Statistics.Cpu | Statistics.Mem)]
    [InlineData(72, Statistics.Process | Statistics.Pid | Statistics.Cpu | Statistics.Mem | Statistics.User)]
    public void Preview_Process_Columns_Grow_With_The_Width(int innerWidth, Statistics expected) =>
        Assert.Equal(expected, SetupScreen.PreviewProcessColumns(innerWidth));

    [Fact]
    public void Returning_From_The_Designer_Reopens_The_Layouts_Tab()
    {
        ScreenApplication localScreenApp = new(runContext.Terminal);
        LayoutDesignerScreen designer    = new(runContext);
        localScreenApp.RegisterScreen(designer);

        SetupScreen setupScreen = new(runContext, localScreenApp) { Width = 100, Height = 30 };
        setupScreen.Load();

        ActivateLayoutsTab(setupScreen);

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            'n',
            ConsoleKey.N,
            false,
            false,
            false), ref handled);

        setupScreen.Unload();
        setupScreen.Show();

        Assert.True(TabView(setupScreen, "layoutView").Visible);
        Assert.False(TabView(setupScreen, "generalView").Visible);
        Assert.True(TabView(setupScreen, "layoutView").Focused);
        Assert.Equal("LAYOUTS", TabView(setupScreen, "menuView").SelectedItem?.Text);

        // A later, ordinary visit resets to GENERAL again.
        setupScreen.Unload();
        setupScreen.Show();

        Assert.True(TabView(setupScreen, "generalView").Visible);

        setupScreen.Unload();
    }

    private static void SelectRow(ListView listView, string text)
    {
        for (int i = 0; i < listView.Items.Count; i++) {
            if (listView.Items[i].Text == text) {
                listView.SelectedIndex = i;
                return;
            }
        }

        throw new InvalidOperationException($"No row '{text}'.");
    }

    private SetupScreen ShowTab(string tabName, int width)
    {
        SetupScreen setupScreen = new(runContext, screenApp) { Width = width, Height = 34 };
        setupScreen.Load();
        setupScreen.Resize();

        bool handled = false;

        while (!TabView(setupScreen, tabName).Visible) {
            setupScreen.KeyPressed(new ConsoleKeyInfo(
                '\0',
                ConsoleKey.DownArrow,
                false,
                false,
                false), ref handled);
        }

        return setupScreen;
    }

    private SetupScreen ShowThemesTab(int width) => ShowTab("themeView", width);

    private static ListView TabView(SetupScreen setupScreen, string name) =>
        setupScreen.Controls.OfType<ListView>().Single(c => c.Name == name);

    [Fact]
    public void Themes_Tab_Shares_Its_Width_With_A_Live_Preview()
    {
        SetupScreen setupScreen = ShowThemesTab(width: 130);
        ListView themeView      = TabView(setupScreen, "themeView");
        int tabWidth            = 130 - 23;

        Assert.NotNull(setupScreen.Preview);
        Assert.Equal(tabWidth / 2, themeView.Width);
        Assert.Equal(themeView.X + themeView.Width + 1, setupScreen.Preview!.X);
        Assert.Equal(tabWidth - tabWidth / 2 - 1, setupScreen.Preview.Width);

        setupScreen.Unload();
    }

    [Fact]
    public void Themes_Tab_Takes_The_Full_Width_When_The_Preview_Does_Not_Fit()
    {
        SetupScreen setupScreen = ShowThemesTab(width: 100);

        Assert.Null(setupScreen.Preview);
        Assert.Equal(100 - 23, TabView(setupScreen, "themeView").Width);

        setupScreen.Unload();
    }

    [Fact]
    public void The_New_Layout_Row_Previews_One_Empty_Pane()
    {
        SetupScreen setupScreen = ShowTab("layoutView", width: 130);
        ListView layoutView     = TabView(setupScreen, "layoutView");

        SelectRow(layoutView, "Classic Monitoring 1");
        layoutView.SetFocus();

        bool handled = false;

        setupScreen.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.UpArrow,
            false,
            false,
            false), ref handled);

        Assert.Equal("+ New Layout", layoutView.SelectedItem?.Text);
        Assert.Equal("empty", Assert.IsType<EmptyPaneControl>(Assert.Single(setupScreen.Preview!.PaneControls.Values)).Label);

        setupScreen.Unload();
    }

    [Fact]
    public void Unload_Calls_OnUnload_Sets_CursorVisible_True()
    {
        SetupScreen setupScreen = new(runContext, screenApp);
        runContextHelper.terminal.SetupSet(t => t.CursorVisible = true).Verifiable();

        setupScreen.Unload();

        runContextHelper.terminal.VerifySet(t => t.CursorVisible = true, Times.Once);
    }
}
