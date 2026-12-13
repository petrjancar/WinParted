using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Management.Infrastructure;
using Microsoft.Win32.SafeHandles;

namespace WinParted.Spikes;

/// <summary>
/// volume-maintenance, tasks 1.1 and 1.2: how <c>MSFT_Volume.Repair</c> and <c>MSFT_Volume.Optimize</c>
/// behave, whether disposing the CIM subscription stops them, and what <c>MSFT_PhysicalDisk.MediaType</c>
/// reports. Every change is made on throwaway VHD/VHDX files; the media type section only reads.
/// </summary>
internal static class MaintenanceSpike
{
    private const ulong MB = 1024 * 1024;
    private const string CorruptName = "corrupt-me.txt";

    public static void Run(Smp smp)
    {
        SpikeVhd.Section("Media type", () => MediaType(smp));
        SpikeVhd.Section("NTFS check and repair", () => NtfsCheckAndRepair(smp));
        SpikeVhd.Section("NTFS in use and dirty bit", () => NtfsInUseAndDirty(smp));
        SpikeVhd.Section("FAT32", () => FatCheck(smp, "FAT32"));
        SpikeVhd.Section("exFAT", () => FatCheck(smp, "exFAT"));
        SpikeVhd.Section("ReFS", () => Refs(smp));
        SpikeVhd.Section("Optimize and cancel", () => OptimizeAndCancel(smp));
    }

    /// <summary>
    /// Second run: the first one's operations finished within one 2.5 s progress tick, so cancelling
    /// proved nothing. This one makes the work long enough to interrupt, and tries ReFS on a disk big
    /// enough for it.
    /// </summary>
    public static void RunCancel(Smp smp)
    {
        SpikeVhd.Section("Long defrag and scan, cancelled", () => LongCancel(smp));
        SpikeVhd.Section("ReFS on 64 GB", () => RefsLarge(smp));
    }

    private static void LongCancel(Smp smp)
    {
        Log.Section("Cancel: defrag and scan that take long enough to interrupt");
        using var vhd = SpikeVhd.Create(smp, "maint-cancel", 65536);
        var volume = NewVolume(smp, vhd, "NTFS");
        var root = VolumePath(volume);
        for (var round = 0; round < 3; round++)
        {
            Fragment(root);
        }

        ManySmallFiles(root, 40000);

        Log.Line("-- Defrag, uncancelled, for timing");
        smp.CallWithProgress(VolumeOfLast(vhd), "Optimize", ("Defrag", true, CimType.Boolean));
        for (var round = 0; round < 3; round++)
        {
            Fragment(VolumePath(VolumeOfLast(vhd)));
        }

        Log.Line("-- Defrag, cancelled after 3 s");
        smp.CallAndCancel(VolumeOfLast(vhd), "Optimize", TimeSpan.FromSeconds(3), ("Defrag", true, CimType.Boolean));
        Log.Line("-- Analyze right after (does Windows say the volume is busy?)");
        smp.CallWithProgress(VolumeOfLast(vhd), "Optimize", ("Analyze", true, CimType.Boolean));

        Log.Line("-- Defrag with RunAsJob, then MSFT_StorageJob.RequestStateChange(Terminate) after 3 s");
        var job = smp.Call(VolumeOfLast(vhd), "Optimize", ("Defrag", true, CimType.Boolean), ("RunAsJob", true, CimType.Boolean));
        if (job?.OutParameters["CreatedStorageJob"]?.Value is CimInstance created)
        {
            Thread.Sleep(3000);
            smp.Call(created, "RequestStateChange", ("RequestedState", (ushort)4, CimType.UInt16));
            Thread.Sleep(3000);
            foreach (var j in smp.Query("SELECT * FROM MSFT_StorageJob"))
            {
                Log.Line($"    JOB Name={Log.Format(Smp.Prop(j, "Name"))} JobState={Smp.Prop(j, "JobState")} PercentComplete={Smp.Prop(j, "PercentComplete")} ErrorCode={Smp.Prop(j, "ErrorCode")}");
            }
        }

        Log.Line("-- Scan, uncancelled, for timing");
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("Scan", true, CimType.Boolean));
        Log.Line("-- Scan, cancelled after 1 s");
        smp.CallAndCancel(VolumeOfLast(vhd), "Repair", TimeSpan.FromSeconds(1), ("Scan", true, CimType.Boolean));
        Log.Line("-- Scan after the cancels (expect no errors)");
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("Scan", true, CimType.Boolean));
    }

    private static void ManySmallFiles(string root, int count)
    {
        var dir = Path.Combine(root, "small");
        for (var i = 0; i < count; i++)
        {
            if (i % 1000 == 0)
            {
                Directory.CreateDirectory(Path.Combine(dir, $"d{i / 1000:D2}"));
            }

            File.WriteAllText(Path.Combine(dir, $"d{i / 1000:D2}", $"f{i:D5}.txt"), "x");
        }

        Log.Line($"Wrote {count} small files");
    }

    private static void RefsLarge(Smp smp)
    {
        Log.Section("ReFS on a 64 GB sparse VHDX: format, scan, optimize");
        using var vhd = SpikeVhd.Create(smp, "maint-refs64", 65536);
        var volume = NewVolume(smp, vhd, "ReFS");
        if ((string?)Smp.Prop(volume, "FileSystem") != "ReFS")
        {
            Log.Line("ReFS format not available on this edition of Windows; skipping.");
            return;
        }

        smp.CallWithProgress(volume, "Repair", ("Scan", true, CimType.Boolean));
        smp.CallWithProgress(VolumeOfLast(vhd), "Optimize");
    }

    // ----- 1.2: media type (read only) ------------------------------------------------------------

    private static void MediaType(Smp smp)
    {
        Log.Section("Media type: MSFT_PhysicalDisk vs MSFT_Disk (read only)");
        foreach (var p in smp.Query("SELECT * FROM MSFT_PhysicalDisk"))
        {
            Log.Line($"    PhysicalDisk DeviceId={Log.Format(Smp.Prop(p, "DeviceId"))} MediaType={Smp.Prop(p, "MediaType")} BusType={Smp.Prop(p, "BusType")} SpindleSpeed={Smp.Prop(p, "SpindleSpeed")} Serial={Log.Format(Smp.Prop(p, "SerialNumber"))} Name={Log.Format(Smp.Prop(p, "FriendlyName"))}");
        }

        foreach (var d in smp.Query("SELECT * FROM MSFT_Disk"))
        {
            Log.Line($"    Disk Number={Smp.Prop(d, "Number")} BusType={Smp.Prop(d, "BusType")} Serial={Log.Format(Smp.Prop(d, "SerialNumber"))} Name={Log.Format(Smp.Prop(d, "FriendlyName"))}");
        }
    }

    // ----- 1.1: check and repair ------------------------------------------------------------------

    private static void NtfsCheckAndRepair(Smp smp)
    {
        Log.Section("NTFS: scan clean, corrupt the MFT record of a file, scan, spot fix, scan");

        // A fixed VHD is a raw image plus a 512-byte footer, so disk offsets are file offsets.
        using var vhd = SpikeVhd.Create(smp, "maint-ntfs", 512, fixedSize: true, extension: "vhd");
        var volume = NewVolume(smp, vhd, "NTFS");
        var root = VolumePath(volume);
        File.WriteAllText(Path.Combine(root, CorruptName), "This file's MFT record gets corrupted by the spike.");
        Directory.CreateDirectory(Path.Combine(root, "folder"));
        for (var i = 0; i < 20; i++)
        {
            File.WriteAllText(Path.Combine(root, "folder", $"file-{i}.txt"), new string('x', 2000));
        }

        smp.CallWithProgress(volume, "Repair", ("Scan", true, CimType.Boolean));
        Log.Line($"    dirty={IsDirty(volume)}");

        var offset = Convert.ToUInt64(Smp.Prop(vhd.Partitions().Last(), "Offset"));
        SpikeVhd.Detach(vhd.FilePath);
        CorruptMftRecord(vhd.FilePath, offset);
        vhd.Reattach();

        volume = VolumeOfLast(vhd);
        Log.Line("-- scan after corruption");
        smp.CallWithProgress(volume, "Repair", ("Scan", true, CimType.Boolean));
        Log.Line($"    dirty={IsDirty(volume)}");
        Log.Line("-- spot fix");
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("SpotFix", true, CimType.Boolean));
        Log.Line("-- scan after spot fix");
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("Scan", true, CimType.Boolean));
        Log.Line($"    dirty={IsDirty(VolumeOfLast(vhd))}");
        Log.Line("-- offline scan and fix on NTFS (for comparison)");
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("OfflineScanAndFix", true, CimType.Boolean));
    }

    private static void NtfsInUseAndDirty(Smp smp)
    {
        Log.Section("NTFS: spot fix with an open file, then the dirty bit");
        using var vhd = SpikeVhd.Create(smp, "maint-inuse", 512);
        var volume = NewVolume(smp, vhd, "NTFS");
        var file = Path.Combine(VolumePath(volume), "open.txt");
        File.WriteAllText(file, "held open");

        using (var held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            smp.CallWithProgress(volume, "Repair", ("SpotFix", true, CimType.Boolean));
            try
            {
                held.Position = 0;
                Log.Line($"    open handle after spot fix: read {held.ReadByte()} (still usable)");
            }
            catch (IOException ex)
            {
                Log.Line($"    open handle after spot fix: {ex.GetType().Name}: {ex.Message} (cut off)");
            }
        }

        Log.Line("-- FSCTL_MARK_VOLUME_DIRTY, then scan, then spot fix");
        MarkDirty(VolumeOfLast(vhd));
        Log.Line($"    dirty={IsDirty(VolumeOfLast(vhd))}");
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("Scan", true, CimType.Boolean));
        Log.Line($"    dirty after scan={IsDirty(VolumeOfLast(vhd))}");
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("SpotFix", true, CimType.Boolean));
        Log.Line($"    dirty after spot fix={IsDirty(VolumeOfLast(vhd))}");
        MarkDirty(VolumeOfLast(vhd));
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("OfflineScanAndFix", true, CimType.Boolean));
        Log.Line($"    dirty after offline scan and fix={IsDirty(VolumeOfLast(vhd))}");
    }

    private static void FatCheck(Smp smp, string fileSystem)
    {
        Log.Section($"{fileSystem}: scan (expect unsupported), offline scan and fix clean and dirty, optimize");
        using var vhd = SpikeVhd.Create(smp, $"maint-{fileSystem.ToLowerInvariant()}", 1024);
        var volume = NewVolume(smp, vhd, fileSystem);
        File.WriteAllText(Path.Combine(VolumePath(volume), "a.txt"), "hello");
        smp.CallWithProgress(volume, "Repair", ("Scan", true, CimType.Boolean));
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("SpotFix", true, CimType.Boolean));
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("OfflineScanAndFix", true, CimType.Boolean));
        MarkDirty(VolumeOfLast(vhd));
        Log.Line($"    dirty={IsDirty(VolumeOfLast(vhd))}");
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("OfflineScanAndFix", true, CimType.Boolean));
        Log.Line($"    dirty after offline scan and fix={IsDirty(VolumeOfLast(vhd))}");
        Log.Line("-- optimize with no flags");
        smp.CallWithProgress(VolumeOfLast(vhd), "Optimize");
    }

    private static void Refs(Smp smp)
    {
        Log.Section("ReFS: repair calls (expect unsupported) and optimize");
        using var vhd = SpikeVhd.Create(smp, "maint-refs", 4096);
        var volume = NewVolume(smp, vhd, "ReFS");
        smp.CallWithProgress(volume, "Repair", ("Scan", true, CimType.Boolean));
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("SpotFix", true, CimType.Boolean));
        smp.CallWithProgress(VolumeOfLast(vhd), "Optimize");
    }

    // ----- 1.2: optimize and cancel ---------------------------------------------------------------

    private static void OptimizeAndCancel(Smp smp)
    {
        Log.Section("Optimize: no flags on NTFS (which method?), analyze, then cancel defrag and scan");
        using var vhd = SpikeVhd.Create(smp, "maint-optimize", 4096);
        var volume = NewVolume(smp, vhd, "NTFS");
        Fragment(VolumePath(volume));

        smp.CallWithProgress(volume, "Optimize", ("Analyze", true, CimType.Boolean));
        Log.Line("-- no flags (Windows' default for this drive)");
        smp.CallWithProgress(VolumeOfLast(vhd), "Optimize");
        Log.Line("-- ReTrim");
        smp.CallWithProgress(VolumeOfLast(vhd), "Optimize", ("ReTrim", true, CimType.Boolean));

        Fragment(VolumePath(VolumeOfLast(vhd)));
        Log.Line("-- Defrag, cancelled after 1.5 s");
        smp.CallAndCancel(VolumeOfLast(vhd), "Optimize", TimeSpan.FromMilliseconds(1500), ("Defrag", true, CimType.Boolean));
        Log.Line("-- scan after the cancelled defrag (expect no errors)");
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("Scan", true, CimType.Boolean));
        Log.Line("-- second optimize right after the cancel (is the volume free again?)");
        smp.CallWithProgress(VolumeOfLast(vhd), "Optimize", ("Analyze", true, CimType.Boolean));

        Log.Line("-- Scan, cancelled after 300 ms");
        smp.CallAndCancel(VolumeOfLast(vhd), "Repair", TimeSpan.FromMilliseconds(300), ("Scan", true, CimType.Boolean));
        smp.CallWithProgress(VolumeOfLast(vhd), "Repair", ("Scan", true, CimType.Boolean));
    }

    /// <summary>Writes many small files, deletes every other one, then writes large files into the gaps.</summary>
    private static void Fragment(string root)
    {
        var dir = Path.Combine(root, $"frag-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var buffer = new byte[2 * MB];
        new Random(2).NextBytes(buffer);
        for (var i = 0; i < 600; i++)
        {
            File.WriteAllBytes(Path.Combine(dir, $"s{i:D4}.bin"), buffer);
        }

        for (var i = 0; i < 600; i += 2)
        {
            File.Delete(Path.Combine(dir, $"s{i:D4}.bin"));
        }

        var big = new byte[16 * MB];
        new Random(3).NextBytes(big);
        for (var i = 0; i < 30; i++)
        {
            File.WriteAllBytes(Path.Combine(dir, $"b{i:D2}.bin"), big);
        }

        Log.Line($"Fragmented {dir}");
    }

    // ----- Helpers --------------------------------------------------------------------------------

    private static CimInstance NewVolume(Smp smp, SpikeVhd vhd, string fileSystem)
    {
        BehaviorSpike.BringUsable(smp, vhd);
        smp.Call(vhd.Disk(), "Initialize", ("PartitionStyle", SmpConst.StyleGpt, CimType.UInt16));
        smp.Call(vhd.Disk(), "CreatePartition", ("UseMaximumSize", true, CimType.Boolean), ("AssignDriveLetter", false, CimType.Boolean));
        smp.Call(VolumeOfLast(vhd), "Format", ("FileSystem", fileSystem, CimType.String), ("Full", false, CimType.Boolean));
        var volume = VolumeOfLast(vhd);
        Log.Line($"    volume FileSystem={Log.Format(Smp.Prop(volume, "FileSystem"))} Path={Log.Format(Smp.Prop(volume, "Path"))}");
        return volume;
    }

    private static CimInstance VolumeOfLast(SpikeVhd vhd) =>
        vhd.VolumeOf(vhd.Partitions().Last()) ?? throw new InvalidOperationException("No volume on the spike disk.");

    private static string VolumePath(CimInstance volume) =>
        (string?)Smp.Prop(volume, "Path") ?? throw new InvalidOperationException("Volume has no path.");

    /// <summary>
    /// Finds the MFT record of <see cref="CorruptName"/> in the detached fixed VHD and breaks its update
    /// sequence (the check value at the end of each sector), so NTFS sees a torn record.
    /// </summary>
    private static void CorruptMftRecord(string vhdPath, ulong partitionOffset)
    {
        using var f = new FileStream(vhdPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var boot = new byte[512];
        f.Position = (long)partitionOffset;
        f.ReadExactly(boot);
        var bytesPerSector = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(0x0B));
        var clusterBytes = bytesPerSector * boot[0x0D];
        var mftLcn = BinaryPrimitives.ReadInt64LittleEndian(boot.AsSpan(0x30));
        var perRecord = (sbyte)boot[0x40];
        var recordBytes = perRecord < 0 ? 1 << -perRecord : perRecord * clusterBytes;
        var mftStart = (long)partitionOffset + (mftLcn * clusterBytes);
        Log.Line($"    NTFS: {bytesPerSector} B/sector, {clusterBytes} B/cluster, MFT at LCN {mftLcn}, {recordBytes} B/record");

        var name = Encoding.Unicode.GetBytes(CorruptName);
        var record = new byte[recordBytes];
        for (var i = 0; i < 4096; i++)
        {
            f.Position = mftStart + ((long)i * recordBytes);
            f.ReadExactly(record);
            if (Encoding.ASCII.GetString(record, 0, 4) != "FILE" || record.AsSpan().IndexOf(name) < 0)
            {
                continue;
            }

            var usaOffset = BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(0x04));
            var usn = BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(usaOffset));
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(usaOffset), (ushort)(usn + 0x1111));
            f.Position = mftStart + ((long)i * recordBytes);
            f.Write(record);
            Log.Line($"    Corrupted MFT record {i} (update sequence {usn:X4} -> {usn + 0x1111:X4}).");
            return;
        }

        Log.Line("    MFT record not found; nothing was corrupted.");
    }

    private const uint FsctlMarkVolumeDirty = 0x00090030;
    private const uint FsctlIsVolumeDirty = 0x00090078;

    private static void MarkDirty(CimInstance volume)
    {
        using var h = OpenVolume(volume);
        var ok = DeviceIoControl(h, FsctlMarkVolumeDirty, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);
        Log.Line($"    FSCTL_MARK_VOLUME_DIRTY -> {(ok ? "ok" : new Win32Exception(Marshal.GetLastWin32Error()).Message)}");
    }

    private static string IsDirty(CimInstance volume)
    {
        using var h = OpenVolume(volume);
        var buffer = Marshal.AllocHGlobal(4);
        try
        {
            return DeviceIoControl(h, FsctlIsVolumeDirty, IntPtr.Zero, 0, buffer, 4, out _, IntPtr.Zero)
                ? $"0x{Marshal.ReadInt32(buffer):X}"
                : $"error {new Win32Exception(Marshal.GetLastWin32Error()).Message}";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static SafeFileHandle OpenVolume(CimInstance volume)
    {
        var path = VolumePath(volume).TrimEnd('\\');
        var h = CreateFile(path, 0xC0000000 /* read | write */, 3 /* share read | write */, IntPtr.Zero, 3 /* open existing */, 0, IntPtr.Zero);
        return h.IsInvalid ? throw new Win32Exception(Marshal.GetLastWin32Error(), $"Open {path}") : h;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, IntPtr inBuffer, uint inSize, IntPtr outBuffer, uint outSize, out uint returned, IntPtr overlapped);
}
