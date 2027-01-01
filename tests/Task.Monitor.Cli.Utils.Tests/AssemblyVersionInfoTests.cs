namespace Task.Monitor.Cli.Utils.Tests;

public sealed class AssemblyVersionInfoTests
{
    [Fact]
    public void Should_Get_The_Version_Set_For_Taskmon()
    {
        Version expected = typeof(AssemblyVersionInfo).Assembly.GetName().Version!;

        Assert.Equal(expected.ToString(), AssemblyVersionInfo.GetVersion());

        // What .NET uses when the build sets no version.
        Assert.NotEqual("1.0.0.0", AssemblyVersionInfo.GetVersion());
    }

    [Fact]
    public void The_Short_Version_Is_The_Major_And_Minor_Parts_Of_The_Full_Version()
    {
        string[] parts = AssemblyVersionInfo.GetVersion().Split('.');

        Assert.Equal(4, parts.Length);
        Assert.Equal($"{parts[0]}.{parts[1]}", AssemblyVersionInfo.GetShortVersion());
    }
}
