using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using WinParted.Core.Operations;

namespace WinParted.Storage;

/// <summary>
/// The NTFS/FAT "dirty" flag (change volume-maintenance, design D1). A dirty volume is checked and
/// repaired by autochk at the next boot; a scan that leaves it dirty means an offline repair is needed.
/// </summary>
internal static partial class VolumeDirtyBit
{
    private const uint FsctlMarkVolumeDirty = 0x00090030;
    private const uint FsctlIsVolumeDirty = 0x00090078;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint ShareReadWrite = 3;
    private const uint OpenExisting = 3;
    private const uint VolumeIsDirty = 1;

    /// <summary>Whether the volume is marked dirty; false if it can't be read.</summary>
    /// <param name="volumePath">MSFT_Volume.Path, e.g. <c>\\?\Volume{…}\</c>.</param>
    public static bool IsDirty(string volumePath)
    {
        using var handle = Open(volumePath, GenericRead);
        if (handle is null)
        {
            return false;
        }

        uint flags = 0;
        return DeviceIoControl(handle, FsctlIsVolumeDirty, IntPtr.Zero, 0, ref flags, sizeof(uint), out _, IntPtr.Zero)
            && (flags & VolumeIsDirty) != 0;
    }

    /// <summary>Marks the volume dirty so Windows repairs it at the next restart, as <c>fsutil dirty set</c> does.</summary>
    public static void Mark(string volumePath)
    {
        using var handle = Open(volumePath, GenericRead | GenericWrite)
            ?? throw Failure("Opening the volume", Marshal.GetLastPInvokeError());
        uint unused = 0;
        if (!DeviceIoControl(handle, FsctlMarkVolumeDirty, IntPtr.Zero, 0, ref unused, 0, out _, IntPtr.Zero))
        {
            throw Failure("FSCTL_MARK_VOLUME_DIRTY", Marshal.GetLastPInvokeError());
        }
    }

    private static SafeFileHandle? Open(string volumePath, uint access)
    {
        // CreateFile opens the volume device without the trailing backslash.
        var handle = CreateFile(volumePath.TrimEnd('\\'), access, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        return handle;
    }

    private static StorageOperationException Failure(string step, int win32Error) =>
        new(StorageErrorMapper.Create(
            StorageErrorKind.Unknown,
            (uint)win32Error,
            $"{step} failed: {win32Error}",
            new Win32Exception(win32Error).Message) with { MayHaveChanged = false });

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, IntPtr inBuffer, uint inSize, ref uint outBuffer, uint outSize, out uint returned, IntPtr overlapped);
}
