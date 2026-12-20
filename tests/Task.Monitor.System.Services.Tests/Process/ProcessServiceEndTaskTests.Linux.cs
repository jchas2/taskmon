namespace Task.Monitor.System.Services.Tests.Process;

public partial class ProcessServiceEndTaskTests
{
#if __LINUX__
    private void CreateScriptFile(string fileName)
    {
        File.WriteAllText(fileName, "#!/bin/sh\nwhile true; do\n    sleep 1\ndone\n");

        // Executable, so Process.Start runs it directly rather than handing it to xdg-open.
#pragma warning disable CA1416
        File.SetUnixFileMode(fileName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
#pragma warning restore CA1416
    }
#endif
}
