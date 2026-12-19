using Task.Monitor.Cli.Utils;
using Task.Monitor.Resources;

namespace Task.Monitor.Actions;

public sealed class LanguageHelpAction : IAction
{
    public int Run()
    {
        int width = UiLanguage.Choices.Max(choice => choice.Code.Length);

        foreach (UiLanguageChoice choice in UiLanguage.Choices) {
            OutputWriter.Out.WriteLine($"{choice.Code.PadRight(width)}  {choice.NativeName}");
        }

        return Program.ExitSuccess;
    }
}
