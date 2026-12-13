using System.Buffers.Binary;
using System.Text;
using WinParted.Core.Actions;
using WinParted.Core.Model;
using WinParted.Core.Operations;
using WinParted.Storage;

namespace WinParted.Storage.IntegrationTests;

/// <summary>Change volume-maintenance, task 3.3: check, repair and optimize on throwaway virtual disks. Needs elevation.</summary>
public sealed class MaintenanceTests : IDisposable
{
    private const ulong MB = 1024UL * 1024;
    private const string CorruptName = "corrupt-me.txt";

    private readonly SmpStorageProvider _provider = new();
    private readonly List<TestVhd> _disks = [];

    public void Dispose()
    {
        foreach (var vhd in _disks)
        {
            vhd.Dispose();
        }

        _provider.Dispose();
    }

    private async Task<TestVhd> NewVolume(FileSystemKind fs, int sizeMb = 512, bool fixedVhd = false)
    {
        var vhd = TestVhd.Create($"maint-{fs}", sizeMb, _provider, fixedVhd: fixedVhd);
        _disks.Add(vhd);
        await vhd.Execute(s => new InitializeDiskRequest(new DiskTarget(vhd.Id), TestVhd.Fingerprint(s, new DiskTarget(vhd.Id)), PartitionStyle.Gpt));
        await vhd.Execute(s =>
        {
            var region = s.FindDisk(vhd.Id)!.UnallocatedSegments.First();
            var target = new UnallocatedTarget(vhd.Id, region.Offset);
            return new CreatePartitionRequest(target, TestVhd.Fingerprint(s, target), region.Size / MB * MB, new FormatOptions(fs, "MAINT"), null);
        });
        return vhd;
    }

    private static async Task<Partition> Data(TestVhd vhd) =>
        (await vhd.DiskAsync()).Partitions.Last(p => p.Content == PartitionContent.Volume);

    private static async Task<CheckOutcome> Check(TestVhd vhd)
    {
        var output = await vhd.Execute(s =>
        {
            var target = new PartitionTarget(s.FindDisk(vhd.Id)!.Partitions.Last(p => p.Content == PartitionContent.Volume).Id);
            return new CheckVolumeRequest(target, TestVhd.Fingerprint(s, target));
        });
        return Assert.IsType<CheckResult>(output).Outcome;
    }

    private static Task<OperationOutput?> Repair(TestVhd vhd, bool atRestart) => vhd.Execute(s =>
    {
        var target = new PartitionTarget(s.FindDisk(vhd.Id)!.Partitions.Last(p => p.Content == PartitionContent.Volume).Id);
        return new RepairVolumeRequest(target, TestVhd.Fingerprint(s, target), atRestart);
    });

    private static Task<OperationOutput?> Optimize(TestVhd vhd) => vhd.Execute(s =>
    {
        var target = new PartitionTarget(s.FindDisk(vhd.Id)!.Partitions.Last(p => p.Content == PartitionContent.Volume).Id);
        return new OptimizeVolumeRequest(target, TestVhd.Fingerprint(s, target));
    });

    [AdminFact]
    public async Task Ntfs_check_finds_fixes_and_repairs()
    {
        var vhd = await NewVolume(FileSystemKind.Ntfs, fixedVhd: true);
        var root = (await Data(vhd)).Volume!.Id.Value;
        await File.WriteAllTextAsync(Path.Combine(root, CorruptName), "This file's MFT record gets corrupted by the test.");
        Assert.Equal(CheckOutcome.NoErrors, await Check(vhd));

        // A torn MFT record: the online scan fixes it (spike: Output 5).
        var offset = (await Data(vhd)).Offset;
        vhd.EditDetached(file => Assert.True(CorruptMftRecord(file, offset), "MFT record not found."));
        Assert.Equal(CheckOutcome.ErrorsFixed, await Check(vhd));
        Assert.Equal(CheckOutcome.NoErrors, await Check(vhd));

        // Repair at restart marks the volume dirty; a check then asks for a repair, and Repair clears it.
        await Repair(vhd, atRestart: true);
        Assert.Equal(CheckOutcome.ErrorsNeedRepair, await Check(vhd));
        await Repair(vhd, atRestart: false);
        Assert.Equal(CheckOutcome.NoErrors, await Check(vhd));
    }

    [AdminFact]
    public async Task Fat32_and_exfat_are_checked_and_fixed_in_one_step()
    {
        foreach (var fs in new[] { FileSystemKind.Fat32, FileSystemKind.ExFat })
        {
            var vhd = await NewVolume(fs);
            Assert.Equal(CheckOutcome.NoErrors, await Check(vhd));

            // A dirty FAT volume is fixed by the check itself.
            await Repair(vhd, atRestart: true);
            await Check(vhd);
            Assert.Equal(CheckOutcome.NoErrors, await Check(vhd));
        }
    }

    [AdminFact]
    public async Task Ntfs_optimizes_and_fat32_is_refused()
    {
        var ntfs = await NewVolume(FileSystemKind.Ntfs);
        Assert.Null(await Optimize(ntfs));

        var fat = await NewVolume(FileSystemKind.Fat32);
        var snapshot = await fat.SnapshotAsync();
        var target = new PartitionTarget((await Data(fat)).Id);
        Assert.Equal(ReasonCode.OptimizeUnsupportedFileSystem, ActionAvailability.Evaluate(snapshot, ActionKind.OptimizeVolume, target, false).DisabledReason?.Code);

        // Should availability ever let it through, Windows' refusal reads as "nothing was changed".
        var error = await Assert.ThrowsAsync<StorageOperationException>(() => Optimize(fat));
        Assert.Equal(StorageErrorMapper.Message(StorageErrorKind.OptimizeFailed), error.Error.Message);
        Assert.False(error.Error.MayHaveChanged);
    }

    /// <summary>Breaks the update sequence of <see cref="CorruptName"/>'s MFT record in the detached image.</summary>
    private static bool CorruptMftRecord(FileStream image, ulong partitionOffset)
    {
        var boot = new byte[512];
        image.Position = (long)partitionOffset;
        image.ReadExactly(boot);
        var clusterBytes = BinaryPrimitives.ReadUInt16LittleEndian(boot.AsSpan(0x0B)) * boot[0x0D];
        var mftStart = (long)partitionOffset + (BinaryPrimitives.ReadInt64LittleEndian(boot.AsSpan(0x30)) * clusterBytes);
        var perRecord = (sbyte)boot[0x40];
        var recordBytes = perRecord < 0 ? 1 << -perRecord : perRecord * clusterBytes;

        var name = Encoding.Unicode.GetBytes(CorruptName);
        var record = new byte[recordBytes];
        for (var i = 0; i < 4096; i++)
        {
            image.Position = mftStart + ((long)i * recordBytes);
            image.ReadExactly(record);
            if (Encoding.ASCII.GetString(record, 0, 4) != "FILE" || record.AsSpan().IndexOf(name) < 0)
            {
                continue;
            }

            var usaOffset = BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(0x04));
            var usn = BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(usaOffset));
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(usaOffset), (ushort)(usn + 0x1111));
            image.Position = mftStart + ((long)i * recordBytes);
            image.Write(record);
            return true;
        }

        return false;
    }
}
