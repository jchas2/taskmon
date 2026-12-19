#if __WIN32__
using Task.Monitor.Interop.Win32;

namespace Task.Monitor.System.Native;

public static unsafe class NvmeDrive
{
    private const int HeaderSize       = WinIoCtl.StoragePropertyQueryHeaderSize;
    private const int ProtocolDataSize = WinIoCtl.StorageProtocolSpecificDataSize;

    private static bool TryQuery(
        int        physicalDriveIndex,
        uint       dataType,
        uint       requestValue,
        Span<byte> output)
    {
        if (output.Length == 0) {
            return false;
        }

        using KernelHandleScope handle = new(FileApi.CreateFileW(
            $@"\\.\PhysicalDrive{physicalDriveIndex}",
            0,
            FileApi.FILE_SHARE_READ | FileApi.FILE_SHARE_WRITE,
            nint.Zero,
            FileApi.OPEN_EXISTING,
            0,
            nint.Zero));

        if (handle.IsInvalid) {
            return false;
        }

        int total     = HeaderSize + ProtocolDataSize + output.Length;
        byte[] buffer = new byte[total];

        fixed (byte* p = buffer) {
            *(uint*)p       = WinIoCtl.StorageDeviceProtocolSpecificProperty;
            *(uint*)(p + 4) = WinIoCtl.PropertyStandardQuery;

            byte* proto = p + HeaderSize;
            *(uint*)(proto + WinIoCtl.ProtocolSpecificProtocolTypeOffset) = WinIoCtl.ProtocolTypeNvme;
            *(uint*)(proto + WinIoCtl.ProtocolSpecificDataTypeOffset)     = dataType;
            *(uint*)(proto + WinIoCtl.ProtocolSpecificRequestValueOffset) = requestValue;
            *(uint*)(proto + WinIoCtl.ProtocolSpecificDataOffsetOffset)   = ProtocolDataSize;
            *(uint*)(proto + WinIoCtl.ProtocolSpecificDataLengthOffset)   = (uint)output.Length;

            uint returned = 0;

            bool result = IoApiSet.DeviceIoControl(
                handle,
                WinIoCtl.IOCTL_STORAGE_QUERY_PROPERTY,
                p,
                (uint)total,
                p,
                (uint)total,
                &returned,
                nint.Zero);

            if (!result || returned < HeaderSize + ProtocolDataSize) {
                return false;
            }

            byte* responseProto = p + HeaderSize;
            uint dataOffset     = *(uint*)(responseProto + WinIoCtl.ProtocolSpecificDataOffsetOffset);
            uint dataLength     = *(uint*)(responseProto + WinIoCtl.ProtocolSpecificDataLengthOffset);

            int start          = HeaderSize + ProtocolDataSize;
            long reportedStart = HeaderSize + (long)dataOffset;

            // Honour the data offset the driver reports whenever it lies inside the buffer, even with a
            // short length (anything past it stays zeroed). Some drivers leave the response
            // descriptor empty, in which case the data sits in the standard segment.
            if (dataLength > 0 && reportedStart >= HeaderSize && reportedStart + output.Length <= total) {
                start = (int)reportedStart;
            }

            new ReadOnlySpan<byte>(p + start, output.Length).CopyTo(output);
            return true;
        }
    }

    public static bool TryQueryIdentify(int physicalDriveIndex, uint cns, Span<byte> output) =>
        TryQuery(
            physicalDriveIndex,
            WinIoCtl.NVMeDataTypeIdentify,
            cns,
            output);

    public static bool TryQueryLogPage(int physicalDriveIndex, uint logPageId, Span<byte> output) =>
        TryQuery(
            physicalDriveIndex,
            WinIoCtl.NVMeDataTypeLogPage,
            logPageId,
            output);
}
#endif
