#if __LINUX__
namespace Task.Monitor.System.Services.Startup;

internal readonly record struct AutostartTarget(string UserPath, string? SystemPath);
#endif
