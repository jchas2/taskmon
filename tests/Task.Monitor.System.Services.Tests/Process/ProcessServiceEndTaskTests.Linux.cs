#if __LINUX__
namespace Task.Monitor.System.Services.Tests.Process;

#pragma warning disable CA1416

public partial class ProcessServiceEndTaskTests
{
    private void CreateScriptFile(string fileName)
    {
        File.WriteAllText(fileName, "#!/bin/sh\nwhile true; do\n    sleep 1\ndone\n");
        File.SetUnixFileMode(fileName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}

#pragma warning restore CA1416
#endif
