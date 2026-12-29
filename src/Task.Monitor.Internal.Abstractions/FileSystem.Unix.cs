#if __UNIX__
namespace Task.Monitor.Internal.Abstractions;

#pragma warning disable CA1416

public sealed partial class FileSystem
{
    private bool CreateDirectoryInternal(string path)
    {
        UnixFileMode sharedMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(path, sharedMode);
        return true;
    }
}

#pragma warning restore CA1416
#endif
