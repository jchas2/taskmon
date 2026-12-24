#if __LINUX__
using System.Buffers.Text;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Network;

public partial class NetworkService
{
    private const string InterfaceCounters   = "/proc/net/dev";
    private const int    MaxInterfaceName    = 64;

    // After the "name:" on each line come 8 receive counters, then 8 transmit counters.
    private const int CounterFields       = 16;
    private const int ReceiveBytesField   = 0;
    private const int ReceivePacketsField = 1;
    private const int ReceiveErrorsField  = 2;
    private const int ReceiveDropsField   = 3;
    private const int SendBytesField      = 8;
    private const int SendPacketsField    = 9;
    private const int SendErrorsField     = 10;
    private const int SendDropsField      = 11;

    private byte[] interfaceCountersBuffer = new byte[4096];
    private byte[] interfaceIndexBuffer    = new byte[32];
    private int    interfaceCountersError;

    private string InterfaceCountersFailure => ErrorCodes.Describe(interfaceCountersError);

    private ulong ReadInterfaceIndex(ReadOnlySpan<char> name)
    {
        string path   = $"{SysClassNet}/{name}/ifindex";
        int    length = ProcFs.Read(path, ref interfaceIndexBuffer, out _);

        return length > 0 && Utf8Parser.TryParse(interfaceIndexBuffer.AsSpan(0, length), out ulong index, out _)
            ? index
            : 0;
    }

    internal static bool TryParseInterfaceLine(ReadOnlySpan<byte> line, out ReadOnlySpan<byte> name, Span<ulong> counters)
    {
        name = [];

        int colon = line.IndexOf((byte)':');

        if (colon < 0) {
            return false;
        }

        name = line[..colon].Trim((byte)' ');

        ReadOnlySpan<byte> values = line[(colon + 1)..];
        int                field  = 0;

        foreach (Range range in values.Split((byte)' ')) {
            ReadOnlySpan<byte> word = values[range];

            if (word.IsEmpty) {
                continue;
            }

            if (!Utf8Parser.TryParse(word, out counters[field], out int consumed) || consumed != word.Length) {
                return false;
            }

            if (++field == CounterFields) {
                break;
            }
        }

        return field == CounterFields && !name.IsEmpty;
    }

    private bool TryReadInterfaces(Dictionary<ulong, InterfaceSample> samples)
    {
        int length = ProcFs.Read(InterfaceCounters, ref interfaceCountersBuffer, out interfaceCountersError);

        if (length < 0) {
            return false;
        }

        ReadOnlySpan<byte> text = interfaceCountersBuffer.AsSpan(0, length);

        Dictionary<string, ulong>.AlternateLookup<ReadOnlySpan<char>> indexes = interfaceIndexes.GetAlternateLookup<ReadOnlySpan<char>>();

        Span<ulong> counters  = stackalloc ulong[CounterFields];
        Span<char>  nameChars = stackalloc char[MaxInterfaceName];

        foreach (Range range in text.Split((byte)'\n')) {
            if (!TryParseInterfaceLine(text[range], out ReadOnlySpan<byte> nameBytes, counters) ||
                nameBytes.Length > MaxInterfaceName) {

                continue;
            }

            // Interface names are at most 15 bytes and can't hold '/' or spaces; treat them as ASCII.
            for (int i = 0; i < nameBytes.Length; i++) {
                nameChars[i] = (char)nameBytes[i];
            }

            ReadOnlySpan<char> name = nameChars[..nameBytes.Length];

            if (!indexes.TryGetValue(name, out ulong index)) {
                index = ReadInterfaceIndex(name);

                if (index == 0) {
                    continue;
                }

                indexes[name] = index;
            }

            samples[index] = new InterfaceSample(
                BytesSent:       counters[SendBytesField],
                BytesReceived:   counters[ReceiveBytesField],
                PacketsSent:     counters[SendPacketsField],
                PacketsReceived: counters[ReceivePacketsField],
                Errors:          counters[ReceiveErrorsField] + counters[SendErrorsField],
                Discards:        counters[ReceiveDropsField] + counters[SendDropsField]);
        }

        return true;
    }
}
#endif
