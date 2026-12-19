using System.Reflection;
using Task.Monitor.Actions;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Configuration;
using Task.Monitor.Gui.Controls.Summary2.Layout;

namespace Task.Monitor.Tests;

public class TaskMonAppTests
{
    private readonly StringWriter stringOutputWriter = new();    // stdout
    private readonly StringWriter stringErrorWriter  = new();     // stderr

    [Fact]
    public void TaskMon_Actions_Canary_Test()
    {
        AssemblyName assemblyName = Assembly
            .GetExecutingAssembly()
            .GetReferencedAssemblies()
            .First(asm => asm.Name == "taskmon");

        Assembly taskmonLib = Assembly.Load(assemblyName);

        int count = taskmonLib.GetExportedTypes()
            .Where(t => t.IsClass && t.Assembly == taskmonLib)
            .Count(t => typeof(IAction).IsAssignableFrom(t));

        Assert.Equal(5, count);
    }

    public static TheoryData<string, Type> ActionArgData()
        => new() {
            { "-h", typeof(ShowUsageAction) },
            { "--help", typeof(ShowUsageAction) },
            { "--theme-help", typeof(ThemeHelpAction) },
            { "--lang-help", typeof(LanguageHelpAction) }
        };

    public static TheoryData<string, string, string> InvalidArgData()
        => new() {
            { "--pid", "abc!@#", $"{Constants.AppName}: bad pid arg: abc!@#" },
            { "--delay", "!#@$%^#$@", $"{Constants.AppName}: bad delay arg: !#@$%^#$@" },
            { "--delay", "200", $"{Constants.AppName}: bad delay arg: 200" },
            { "--delay", "-1500", $"{Constants.AppName}: bad delay arg: -1500" },
            { "--theme", "bad_theme_976GJG", $"{Constants.AppName}: bad theme arg: bad_theme_976GJG" },
            { "--lang", "not a culture", $"{Constants.AppName}: bad lang arg: not a culture" },
            { "--lang", "en", $"{Constants.AppName}: bad lang arg: en" },
            { "--lang", "sv-SE", $"{Constants.AppName}: bad lang arg: sv-SE" }
        };

    public static TheoryData<string, string> LanguageArgData()
        => new() {
            { "de", "de" },
            { "de-AT", "de" },
            { "EN-us", "en-US" },
            { "en-GB", "en-GB" },
            { "pt-br", "pt-BR" }
        };

    public static TheoryData<string[]> RunAppArgData()
        => new() {
            Array.Empty<string>(),
            new[] { "--lang", "de" }
        };

    [Theory]
    [MemberData(nameof(InvalidArgData))]
    public void Should_Fail_Invalid_Arg_Values(string arg, string argValue, string expectedError)
    {
        OutputWriter.SetOutputWriter(new OutputWriter(stringOutputWriter));
        OutputWriter.SetErrorWriter(new OutputWriter(stringErrorWriter));
        
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);

        bool result = app.ProcessArgs(new[] { arg, argValue }, out List<IAction> _);
    
        Assert.False(result);
        Assert.Equal(expectedError, stringErrorWriter.ToString().Trim());        
    }

    [Theory]
    [MemberData(nameof(ActionArgData))]
    public void Should_Load_Actions_For_Args(string arg, Type actionType)
    {
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new[] { arg }, out List<IAction> actions);

        Assert.True(result);
        Assert.Equal(actionType, actions[0].GetType());
    }

    // Printing a list or the help text needs no terminal, so these still work when piped.
    [Theory]
    [MemberData(nameof(ActionArgData))]
    public void Should_Load_Actions_Without_A_Terminal(string arg, Type actionType)
    {
        RunContextHelper helper = new();
        helper.terminal.Setup(t => t.IsRedirected).Returns(true);

        TaskMonApp app = new(helper.GetRunContext());
        bool result    = app.ProcessArgs(new[] { arg }, out List<IAction> actions);

        Assert.True(result);
        Assert.Equal(actionType, actions[0].GetType());
    }

    [Fact]
    public void Should_Load_RunApp_Action_For_No_Args()
    {
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new string[] { }, out List<IAction> actions);

        Assert.True(result);
        Assert.Equal(typeof(RunAppAction), actions[0].GetType());
    }

    [Fact]
    public void Should_Not_Run_The_App_For_Lang_Help_With_A_Language()
    {
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new[] { "--lang", "de", "--lang-help" }, out List<IAction> actions);

        Assert.True(result);
        Assert.Collection(actions,
            action => Assert.IsType<SetLanguageAction>(action),
            action => Assert.IsType<LanguageHelpAction>(action));
    }

    [Theory]
    [MemberData(nameof(RunAppArgData))]
    public void Should_Refuse_To_Run_The_App_Without_A_Terminal(string[] args)
    {
        OutputWriter.SetErrorWriter(new OutputWriter(stringErrorWriter));

        RunContextHelper helper = new();
        helper.terminal.Setup(t => t.IsRedirected).Returns(true);

        TaskMonApp app = new(helper.GetRunContext());
        bool result    = app.ProcessArgs(args, out List<IAction> actions);

        Assert.False(result);
        Assert.DoesNotContain(actions, action => action is RunAppAction);
        Assert.Equal(
            $"{Constants.AppName}: interactive view needs a terminal; run it without redirecting stdin/stdout",
            stringErrorWriter.ToString().Trim());
    }

    [Theory]
    [MemberData(nameof(TargetedArgData))]
    public void Should_Setup_Config_For_Targeted_Monitoring(string arg, string layoutName, Statistics sortColumn)
    {
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new[] { arg }, out List<IAction> actions);

        Assert.True(result);
        Assert.Equal(layoutName, runContext.AppConfig.DefaultLayout?.Name);
        Assert.Equal(typeof(RunAppAction), actions[0].GetType());

        // The layout sorts its own process list. The PROCESSES view's sort is left as it was.
        SummaryPane processPane = runContext.AppConfig.DefaultLayout!.ToTree()
            .Panes().Single(p => p.Pane.ControlType == PaneControlType.Process).Pane;

        Assert.Equal(sortColumn, processPane.SortColumn);
        Assert.Equal(Statistics.Cpu, runContext.AppConfig.SortColumn);
    }

    [Fact]
    public void Should_Set_Language_Before_Other_Actions()
    {
        // The language is set before the help text is printed, so --help comes out in it too.
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new[] { "--help", "--lang", "fr" }, out List<IAction> actions);

        Assert.True(result);
        Assert.Collection(actions,
            action => Assert.Equal("fr", Assert.IsType<SetLanguageAction>(action).Code),
            action => Assert.IsType<ShowUsageAction>(action));
    }

    [Theory]
    [MemberData(nameof(LanguageArgData))]
    public void Should_Set_Language_Then_Run_The_App(string argValue, string expectedCode)
    {
        // --lang is for this session only, so ui-language is left for Setup to save.
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new[] { "--lang", argValue }, out List<IAction> actions);

        Assert.True(result);
        Assert.Collection(actions,
            action => Assert.Equal(expectedCode, Assert.IsType<SetLanguageAction>(action).Code),
            action => Assert.IsType<RunAppAction>(action));
        Assert.Equal(string.Empty, runContext.AppConfig.UiLanguage);
    }

    [Fact]
    public void Should_Set_Pid_Filter()
    {
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new[] { "--pid", "1234" }, out List<IAction> actions);
        
        Assert.True(result);
        Assert.Equal(1234, runContext.AppConfig.FilterPid);
        Assert.Equal(typeof(RunAppAction), actions[0].GetType());
    }

    [Theory]
    [MemberData(nameof(ValidStringFilterData))]
    public void Should_Set_String_Filters(string arg, string argValue, string appConfigPropertyName)
    {
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new[] { arg, argValue }, out List<IAction> actions);

        string actualValue = runContext.AppConfig
            .GetType()
            .GetProperty(appConfigPropertyName)!
            .GetValue(runContext.AppConfig)!
            .ToString()!;
        
        Assert.True(result);
        Assert.Equal(argValue, actualValue);
        Assert.Equal(typeof(RunAppAction), actions[0].GetType());
    }

    [Fact]
    public void Should_Set_Valid_Theme()
    {
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new[] { "--theme", Constants.Sections.ThemeTaskmonDefault }, out List<IAction> actions);
        
        Assert.True(result);
        Assert.Equal(Constants.Sections.ThemeTaskmonDefault, runContext.AppConfig.Theme.Name);
        Assert.Equal(typeof(RunAppAction), actions[0].GetType());
    }

    [Theory]
    [InlineData("-s")]
    [InlineData("--sort")]
    [InlineData("--sort-help")]
    public void Sort_Options_Are_No_Longer_Recognised(string arg)
    {
        RunContext runContext = new RunContextHelper().GetRunContext();
        TaskMonApp app        = new(runContext);
        bool result           = app.ProcessArgs(new[] { arg, "Mem" }, out List<IAction> actions);

        Assert.True(result);
        Assert.Equal(typeof(RunAppAction), Assert.Single(actions).GetType());
        Assert.Equal(Statistics.Cpu, runContext.AppConfig.SortColumn);
    }

    public static TheoryData<string, string, Statistics> TargetedArgData()
        => new() {
            { "--cpu-only", Constants.Sections.LayoutCpuOnly, Statistics.Cpu },
            { "--gpu-only", Constants.Sections.LayoutGpuOnly, Statistics.Gpu }
        };

    public static TheoryData<string, string, string> ValidStringFilterData()
        => new() {
            { "-u", "root", "FilterUserName" },
            { "--username", "root", "FilterUserName" },
            { "-u", "any_random_string_29380643206cslkjhcskdhc*&^&*%&%", "FilterUserName" },
            { "--username", "any_random_string_29380643206cslkjhcskdhc*&^&*%&%", "FilterUserName" },
            { "-p", "kernel_task", "FilterProcess" },
            { "--process", "kernel_task", "FilterProcess" },
            { "-p", "any_random_string_GJgj758578mmm*Y&%g", "FilterProcess" },
            { "--process", "any_random_string_GJgj758578mmm*Y&%g", "FilterProcess" },
        };
}
