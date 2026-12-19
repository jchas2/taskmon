#if __APPLE__
namespace Task.Monitor.System.Services.Power.Providers.MacOS;

internal sealed record ClpcReport(
    PowerComponent Component,
    string         Rail,
    string         Name,
    ulong          Id);
#endif
