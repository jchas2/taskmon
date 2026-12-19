#if __APPLE__
using System.Diagnostics;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Services.Common;

internal sealed record IOReportChannelSample(
    string                                       Group,
    string                                       SubGroup,
    string                                       Name,
    long                                         Value,
    IReadOnlyList<(string Name, long Residency)> States,
    string?                                      Unit = null);

internal sealed class IOReportSampler : IDisposable
{
    private const string ChannelsKey = "IOReportChannels";

    private readonly Lock                                @lock = new();
    private readonly string                              owner;
    private readonly (string Group, string? SubGroup)[]  groups;
    private readonly Func<string, string, string, bool>? channelFilter;
    private readonly Func<nint>?                         extraChannels;

    private nint channels;
    private nint subscription;
    private nint previousSample;
    private long previousTimestamp;
    private bool subscribeFailed;

    public IOReportSampler(string owner, params (string Group, string? SubGroup)[] groups)
        : this(
            owner,
            groups,
            channelFilter: null,
            extraChannels: null)
    {
    }

    public IOReportSampler(
        string                              owner,
        (string Group, string? SubGroup)[]  groups,
        Func<string, string, string, bool>? channelFilter,
        Func<nint>?                         extraChannels)
    {
        this.owner         = owner;
        this.groups        = groups;
        this.channelFilter = channelFilter;
        this.extraChannels = extraChannels;
    }

    private nint CopyGroup(string group, string? subGroup)
    {
        using CFScope groupName    = new(CFConvert.CreateString(group));
        using CFScope subGroupName = new(subGroup is null ? nint.Zero : CFConvert.CreateString(subGroup));

        nint available = IOReport.IOReportCopyChannelsInGroup(
            groupName,
            subGroupName,
            0,
            0,
            0);

        if (available == nint.Zero || channelFilter is null) {
            return available;
        }

        using CFScope unfiltered = new(available);

        return Filter(unfiltered, channelFilter);
    }

    private static long CountChannels(nint dictionary)
    {
        using CFScope key = new(CFConvert.CreateString(ChannelsKey));

        nint items = CoreFoundation.CFDictionaryGetValue(dictionary, key);

        return items == nint.Zero 
            ? 0 
            : CoreFoundation.CFArrayGetCount(items);
    }

    public string Diagnostic { get; private set; } = string.Empty;

    public void Dispose()
    {
        lock (@lock) {
            if (previousSample != nint.Zero) {
                CoreFoundation.CFRelease(previousSample);
            }

            if (channels != nint.Zero) {
                CoreFoundation.CFRelease(channels);
            }

            // The IOReportSubscriptionRef is private API and is not safely CFReleasable, so it is left
            // to be reclaimed at process exit (one per service lifetime).
            previousSample  = nint.Zero;
            channels        = nint.Zero;
            subscription    = nint.Zero;
            subscribeFailed = false;
        }
    }

    public bool EnsureSubscribed()
    {
        lock (@lock) {
            if (subscription != nint.Zero) {
                return true;
            }

            if (subscribeFailed) {
                return false;
            }

            nint         merged  = nint.Zero;
            List<string> missing = [];

            foreach ((string group, string? subGroup) in groups) {
                using CFScope available = new(CopyGroup(group, subGroup));

                if (available.IsNull || CountChannels(available) == 0) {
                    missing.Add(subGroup is null ? group : $"{group}/{subGroup}");
                    continue;
                }

                merged = Merge(merged, available);
            }

            if (extraChannels?.Invoke() is { } extra && extra != nint.Zero) {
                using CFScope extraScope = new(extra);

                merged = Merge(merged, extraScope);
            }

            if (merged == nint.Zero) {
                Diagnostic      = "NOT FOUND, none of the IOReport channel groups";
                subscribeFailed = true;
                return false;
            }

            nint created = IOReport.IOReportCreateSubscription(
                nint.Zero,
                merged,
                out _,
                0,
                nint.Zero);

            if (created == nint.Zero) {
                CoreFoundation.CFRelease(merged);
                Diagnostic      = "FAILED, IOReportCreateSubscription returned no subscription";
                subscribeFailed = true;
                return false;
            }

            channels     = merged;
            subscription = created;
            Diagnostic   = missing.Count == 0 ? "OK" : $"OK, missing {string.Join(", ", missing)}";
            return true;
        }
    }

    private static nint Filter(nint available, Func<string, string, string, bool> keep)
    {
        using CFScope key = new(CFConvert.CreateString(ChannelsKey));

        nint all = CoreFoundation.CFDictionaryGetValue(available, key);

        if (all == nint.Zero) {
            return nint.Zero;
        }

        using CFScope items = new(CoreFoundation.CFArrayCreateMutableCopy(nint.Zero, 0, all));

        for (long i = CoreFoundation.CFArrayGetCount(items) - 1; i >= 0; i--) {
            nint item = CoreFoundation.CFArrayGetValueAtIndex(items, i);

            bool kept = keep(
                CFConvert.GetString(IOReport.IOReportChannelGetGroup(item)) ?? string.Empty,
                CFConvert.GetString(IOReport.IOReportChannelGetSubGroup(item)) ?? string.Empty,
                CFConvert.GetString(IOReport.IOReportChannelGetChannelName(item)) ?? string.Empty);

            if (!kept) {
                CoreFoundation.CFArrayRemoveValueAtIndex(items, i);
            }
        }

        if (CoreFoundation.CFArrayGetCount(items) == 0) {
            return nint.Zero;
        }

        nint filtered = CoreFoundation.CFDictionaryCreateMutableCopy(nint.Zero, 0, available);

        CoreFoundation.CFDictionarySetValue(filtered, key, items);

        return filtered;
    }

    private static nint Merge(nint merged, nint available)
    {
        if (merged == nint.Zero) {
            return CoreFoundation.CFDictionaryCreateMutableCopy(nint.Zero, 0, available);
        }

        IOReport.IOReportMergeChannels(merged, available, nint.Zero);

        return merged;
    }

    private static List<IOReportChannelSample> ReadChannels(nint delta)
    {
        List<IOReportChannelSample> samples = new();

        if (!CFConvert.ToDictionary(delta).TryGetValue(ChannelsKey, out nint items)) {
            return samples;
        }

        long count = CoreFoundation.CFArrayGetCount(items);

        for (long i = 0; i < count; i++) {
            nint item  = CoreFoundation.CFArrayGetValueAtIndex(items, i);
            int format = IOReport.IOReportChannelGetFormat(item);

            List<(string Name, long Residency)> states = new();
            long value                                 = 0;

            if (format == IOReport.FormatState) {
                int stateCount = IOReport.IOReportStateGetCount(item);

                for (int state = 0; state < stateCount; state++) {
                    states.Add((
                        CFConvert.GetString(IOReport.IOReportStateGetNameForIndex(item, state))?.Trim() ?? string.Empty,
                        IOReport.IOReportStateGetResidency(item, state)));
                }
            }
            else {
                value = IOReport.IOReportSimpleGetIntegerValue(item, 0);
            }

            samples.Add(new IOReportChannelSample(
                CFConvert.GetString(IOReport.IOReportChannelGetGroup(item)) ?? string.Empty,
                CFConvert.GetString(IOReport.IOReportChannelGetSubGroup(item)) ?? string.Empty,
                CFConvert.GetString(IOReport.IOReportChannelGetChannelName(item)) ?? string.Empty,
                value,
                states,
                CFConvert.GetString(IOReport.IOReportChannelGetUnitLabel(item))));
        }

        return samples;
    }

    public List<IOReportChannelSample>? Sample(out double seconds)
    {
        seconds = 0;

        lock (@lock) {
            if (subscription == nint.Zero) {
                return null;
            }

            nint sample    = IOReport.IOReportCreateSamples(subscription, channels, nint.Zero);
            long timestamp = Stopwatch.GetTimestamp();

            if (sample == nint.Zero) {
                TraceEx.WriteLineOnce(
                    $"{nameof(IOReportSampler)} {owner}",
                    $"{owner}: IOReportCreateSamples returned no sample");

                return null;
            }

            nint previous = previousSample;

            previousSample    = sample;
            seconds           = Stopwatch.GetElapsedTime(previousTimestamp, timestamp).TotalSeconds;
            previousTimestamp = timestamp;

            if (previous == nint.Zero) {
                return null;
            }

            using CFScope previousScope = new(previous);
            using CFScope delta         = new(IOReport.IOReportCreateSamplesDelta(previous, sample, nint.Zero));

            return delta.IsNull ? null : ReadChannels(delta);
        }
    }

    public List<IOReportChannelSample>? Sample() => Sample(out _);
}
#endif
