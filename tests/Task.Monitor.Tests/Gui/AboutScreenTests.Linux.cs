#if __LINUX__
using Task.Monitor.Gui;
using Task.Monitor.Resources;

namespace Task.Monitor.Tests.Gui;

public sealed partial class AboutScreenTests
{
    [Fact]
    public void Copying_Is_Not_Offered()
    {
        AboutScreen screen = Shown();
        string      drawn  = CapturedOutput();

        Press(screen, ConsoleKey.Spacebar);
        ClearOutput();

        bool handled = false;
        screen.KeyPressed(Key(ConsoleKey.C), ref handled);
        string output = CapturedOutput();

        screen.Close();

        Assert.Contains(Strings.KeyBindExit, drawn);
        Assert.DoesNotContain(Strings.AboutKeyCopy, drawn);
        Assert.False(handled);
        Assert.Empty(output);
    }
}
#endif
