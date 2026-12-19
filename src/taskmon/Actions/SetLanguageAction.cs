using System.Diagnostics;
using System.Globalization;
using Task.Monitor.Resources;

namespace Task.Monitor.Actions;

public sealed class SetLanguageAction(string code) : IAction
{
    public string Code => code;

    public int Run()
    {
        UiLanguage.ApplyCommandLine(code);
        Trace.WriteLine($"--lang = {code}, UI culture = {CultureInfo.CurrentUICulture.Name}");

        return Program.ExitSuccess;
    }
}
