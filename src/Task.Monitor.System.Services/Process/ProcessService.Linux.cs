#if __LINUX__
using SysDiag = System.Diagnostics;

namespace Task.Monitor.System.Services.Process;

public partial class ProcessService
{
    // Only the owner, or root, can read another process's maps.
    internal static bool GetModulesInternal(SysDiag::Process process, out List<ModuleInfo> moduleInfos)
    {
        try {
            moduleInfos = ParseMappedFiles(File.ReadLines($"/proc/{process.Id}/maps"));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            moduleInfos = [];
            return false;
        }
    }

    // A maps line is "address perms offset dev inode path", with the path padded out after the
    // inode and free to hold spaces. Lists each file mapped executable, the program and its
    // shared libraries, once and in load order.
    internal static List<ModuleInfo> ParseMappedFiles(IEnumerable<string> lines)
    {
        const int PathField = 5;

        List<ModuleInfo> modules = [];
        HashSet<string>  seen    = new(StringComparer.Ordinal);

        foreach (string line in lines) {
            ReadOnlySpan<char> rest  = line;
            ReadOnlySpan<char> perms = [];

            for (int field = 0; field < PathField && rest.Length > 0; field++) {
                rest = rest.TrimStart(' ');

                int end = rest.IndexOf(' ');

                if (field == 1) {
                    perms = end < 0 ? rest : rest[..end];
                }

                rest = end < 0 ? [] : rest[end..];
            }

            string path = rest.Trim().ToString();

            if (perms.Length < 3 || perms[2] != 'x' || !path.StartsWith('/') || !seen.Add(path)) {
                continue;
            }

            modules.Add(new ModuleInfo {
                FileName   = path,
                ModuleName = Path.GetFileName(path)
            });
        }

        return modules;
    }
}
#endif
