#if __APPLE__
namespace Task.Monitor.System.Services.Power.Providers.MacOS;

internal enum EnergyModelState
{
    Live,
    Batched,
    Frozen
}
#endif
