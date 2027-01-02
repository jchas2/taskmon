using System.Reflection;
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Win32;

namespace Task.Monitor.System.Tests.Native;

public sealed class Win32ImportTests
{
    [Fact]
    public void Imports_That_Take_Strings_Use_Unicode()
    {
        string[] ansiImports = typeof(WinService).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(method => method.GetCustomAttribute<DllImportAttribute>() is { } import &&
                import.CharSet != CharSet.Unicode &&
                method.GetParameters().Any(UsesCharSet))
            .Select(method => $"{method.DeclaringType!.Name}.{method.Name}")
            .ToArray();

        Assert.Empty(ansiImports);
    }

    private static bool UsesCharSet(ParameterInfo parameter) =>
        parameter.ParameterType == typeof(string) && parameter.GetCustomAttribute<MarshalAsAttribute>() is null;
}
