#if __LINUX__
namespace Task.Monitor.System.Services.Startup;

internal readonly record struct SystemdUnitTarget(string Unit, bool ForEveryUser);

#endif
