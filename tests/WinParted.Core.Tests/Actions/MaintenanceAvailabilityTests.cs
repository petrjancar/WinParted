using WinParted.Core.Actions;
using WinParted.Core.Model;
using WinParted.Core.Presentation;
using WinParted.Core.Selections;
using WinParted.Core.Tests.Builders;
using static WinParted.Core.Tests.Actions.AvailabilityAssert;
using static WinParted.Core.Tests.Builders.DiskBuilder;

namespace WinParted.Core.Tests.Actions;

/// <summary>Spec volume-maintenance: which maintenance actions are available, and why not (design D6).</summary>
public class MaintenanceAvailabilityTests
{
    private static readonly ActionKind[] Listed = [ActionKind.CheckVolume, ActionKind.OptimizeVolume, ActionKind.OpenInExplorer];

    [Fact]
    public void Data_volume_gets_a_maintenance_group_with_everything_enabled()
    {
        var disk = Layouts.DataDiskWithLinux();
        var snapshot = Layouts.Snapshot(disk);
        var selection = Selection.OfPartition(disk.Partitions[0].Id);

        var states = ActionAvailability.ForSelection(snapshot, selection, false);
        Assert.All(Listed, kind => Assert.True(states.Single(s => s.Kind == kind).IsEnabled));
        Assert.DoesNotContain(states, s => s.Kind == ActionKind.RepairVolume);

        var group = Presenter.Actions(snapshot, selection, false)!.Groups.Single(g => g.Name == "Maintenance");
        Assert.Equal(["Check for errors", "Optimize", "Open in File Explorer"], group.Items.Select(i => i.Label));
    }

    [Fact]
    public void Protected_partition_gives_the_protection_reason()
    {
        var disk = Layouts.Windows11Default();
        var snapshot = Layouts.Snapshot(disk);
        var efi = disk.Partitions[0];

        Disabled(Evaluate(snapshot, ActionKind.CheckVolume, efi), ReasonCode.SystemPartition);
        Disabled(Evaluate(snapshot, ActionKind.OptimizeVolume, efi), ReasonCode.SystemPartition);
        Disabled(Evaluate(snapshot, ActionKind.OpenInExplorer, efi), ReasonCode.SystemPartition);
        Disabled(Evaluate(snapshot, ActionKind.OpenInExplorer, disk.Partitions[3]), ReasonCode.RecoveryPartition);
    }

    [Fact]
    public void Unformatted_and_unreadable_partitions()
    {
        var linux = Layouts.DataDiskWithLinux();
        var raw = new DiskBuilder(6).Part(10 * GB).Build();
        var snapshot = Layouts.Snapshot(linux, raw);

        foreach (var kind in Listed)
        {
            Disabled(Evaluate(snapshot, kind, linux.Partitions[1]), ReasonCode.UnreadablePartition);
            Disabled(Evaluate(snapshot, kind, raw.Partitions[0]), ReasonCode.NeedsFormatFirst);
        }
    }

    [Fact]
    public void Windows_volume_can_be_checked_repaired_and_optimized()
    {
        var disk = Layouts.Windows11Default();
        var snapshot = Layouts.Snapshot(disk);
        var c = disk.Partitions[2];

        Enabled(Evaluate(snapshot, ActionKind.CheckVolume, c));
        Enabled(Evaluate(snapshot, ActionKind.RepairVolume, c));
        Enabled(Evaluate(snapshot, ActionKind.OptimizeVolume, c));
        Enabled(Evaluate(snapshot, ActionKind.OpenInExplorer, c));
    }

    [Theory]
    [InlineData(FileSystemKind.Ntfs, null)]
    [InlineData(FileSystemKind.Fat32, null)]
    [InlineData(FileSystemKind.ExFat, null)]
    [InlineData(FileSystemKind.ReFS, ReasonCode.RefsSelfHealing)]
    [InlineData(FileSystemKind.Udf, ReasonCode.CheckUnsupportedFileSystem)]
    public void Check_by_file_system(FileSystemKind fs, ReasonCode? expected)
    {
        var disk = new DiskBuilder(1).Vol(20 * GB, letter: 'D', fs: fs).Build();
        var state = Evaluate(Layouts.Snapshot(disk), ActionKind.CheckVolume, disk.Partitions[0]);

        Assert.Equal(expected, state.DisabledReason?.Code);
    }

    [Theory]
    [InlineData(FileSystemKind.Ntfs, null)]
    [InlineData(FileSystemKind.ReFS, null)]
    [InlineData(FileSystemKind.Fat32, ReasonCode.OptimizeUnsupportedFileSystem)]
    [InlineData(FileSystemKind.ExFat, ReasonCode.OptimizeUnsupportedFileSystem)]
    public void Optimize_by_file_system(FileSystemKind fs, ReasonCode? expected)
    {
        var disk = new DiskBuilder(1).Vol(20 * GB, letter: 'D', fs: fs).Build();
        var state = Evaluate(Layouts.Snapshot(disk), ActionKind.OptimizeVolume, disk.Partitions[0]);

        Assert.Equal(expected, state.DisabledReason?.Code);
    }

    [Fact]
    public void Reason_texts_follow_the_spec()
    {
        var refs = new DiskBuilder(1).Vol(20 * GB, letter: 'D', fs: FileSystemKind.ReFS).Build();
        var fat = new DiskBuilder(2).Vol(20 * GB, letter: 'E', fs: FileSystemKind.ExFat).Build();
        var noLetter = new DiskBuilder(3).Vol(20 * GB).Build();
        var snapshot = Layouts.Snapshot(refs, fat, noLetter);

        Assert.Equal(
            "ReFS checks and repairs itself, so Windows offers no manual check.",
            Evaluate(snapshot, ActionKind.CheckVolume, refs.Partitions[0]).DisabledReason!.Text);
        Assert.Equal(
            "Windows can optimize only NTFS and ReFS volumes here. This volume is exFAT.",
            Evaluate(snapshot, ActionKind.OptimizeVolume, fat.Partitions[0]).DisabledReason!.Text);
        Assert.Equal(
            "This volume has no drive letter. Use Change drive letter to give it one.",
            Evaluate(snapshot, ActionKind.OpenInExplorer, noLetter.Partitions[0]).DisabledReason!.Text);
    }

    [Fact]
    public void Open_in_explorer_stays_available_while_busy_and_on_a_read_only_disk()
    {
        var readOnly = new DiskBuilder(1) { IsReadOnly = true }.Vol(20 * GB, label: "Data", letter: 'D').Build();
        var snapshot = Layouts.Snapshot(readOnly);
        var d = readOnly.Partitions[0];

        Enabled(Evaluate(snapshot, ActionKind.OpenInExplorer, d, isBusy: true));
        Disabled(Evaluate(snapshot, ActionKind.CheckVolume, d, isBusy: true), ReasonCode.OperationInProgress);
        Disabled(Evaluate(snapshot, ActionKind.OptimizeVolume, d, isBusy: true), ReasonCode.OperationInProgress);

        Enabled(Evaluate(snapshot, ActionKind.OpenInExplorer, d));
        Disabled(Evaluate(snapshot, ActionKind.CheckVolume, d), ReasonCode.DiskReadOnly);
    }

    [Fact]
    public void Open_in_explorer_needs_an_unlocked_volume_with_a_letter_on_an_online_disk()
    {
        var locked = Layouts.BitLocker(BitLockerState.Locked);
        var offline = new DiskBuilder(7) { IsOffline = true }.Vol(20 * GB, letter: 'X').Build();
        var noLetter = new DiskBuilder(8).Vol(20 * GB).Build();
        var snapshot = Layouts.Snapshot(locked, offline, noLetter);

        Disabled(Evaluate(snapshot, ActionKind.OpenInExplorer, locked.Partitions[0]), ReasonCode.BitLockerLocked);
        Disabled(Evaluate(snapshot, ActionKind.OpenInExplorer, offline.Partitions[0]), ReasonCode.DiskOffline);
        Disabled(Evaluate(snapshot, ActionKind.OpenInExplorer, noLetter.Partitions[0]), ReasonCode.NoDriveLetter);
    }
}
