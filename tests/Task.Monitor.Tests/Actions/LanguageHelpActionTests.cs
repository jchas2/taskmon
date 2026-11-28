using Task.Monitor.Actions;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Resources;

namespace Task.Monitor.Tests.Actions;

public sealed class LanguageHelpActionTests : IDisposable
{
    private readonly IOutputWriter previousOutputWriter = OutputWriter.Out;
    private readonly StringWriter  stringOutputWriter   = new();

    public LanguageHelpActionTests() =>
        OutputWriter.SetOutputWriter(new OutputWriter(stringOutputWriter));

    public void Dispose() =>
        OutputWriter.SetOutputWriter(previousOutputWriter);

    // One line per translation, the code a --lang value would take and then the name, lined up.
    [Fact]
    public void Run_Lists_Each_Language_Code_With_Its_Own_Name()
    {
        int exitCode = new LanguageHelpAction().Run();

        List<string> lines = stringOutputWriter.ToString()
            .ReplaceLineEndings("\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .ToList();

        Assert.Equal(Program.ExitSuccess, exitCode);
        Assert.Equal(UiLanguage.Choices.Count, lines.Count);

        Assert.All(UiLanguage.Choices.Zip(lines), pair => {
            Assert.StartsWith($"{pair.First.Code} ", pair.Second);
            Assert.EndsWith($"  {pair.First.NativeName}", pair.Second);
        });

        Assert.Single(UiLanguage.Choices.Zip(lines).Select(pair => pair.Second.Length - pair.First.NativeName.Length).Distinct());
    }
}
