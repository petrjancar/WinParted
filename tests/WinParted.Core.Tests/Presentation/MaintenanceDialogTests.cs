using System.Globalization;
using WinParted.Core.Model;
using WinParted.Core.Operations;
using WinParted.Core.Presentation;
using WinParted.Core.Tests.Builders;
using static WinParted.Core.Tests.Builders.DiskBuilder;

namespace WinParted.Core.Tests.Presentation;

/// <summary>Spec volume-maintenance: dialog and result wording (design D8).</summary>
public class MaintenanceDialogTests
{
    public MaintenanceDialogTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    private static Disk Data(FileSystemKind fs = FileSystemKind.Ntfs, MediaType media = MediaType.Unknown, BusType bus = BusType.Sata) =>
        new DiskBuilder(1) { MediaType = media, Bus = bus }.Vol(500 * GB, label: "Data", letter: 'D', fs: fs).Build();

    [Fact]
    public void Ntfs_check_runs_online()
    {
        var disk = Data();
        var model = new CheckDialogModel(Layouts.Snapshot(disk), disk.Partitions[0]);

        Assert.False(model.TakesVolumeOffline);
        Assert.Equal("Check Data (D:) for errors?", model.Title);
        Assert.Equal("Check", model.PrimaryText);
        Assert.Contains("Data (D:) stays usable", model.Body, StringComparison.Ordinal);
        Assert.Contains("fixes the errors it can right away", model.Body, StringComparison.Ordinal);
        Assert.Null(model.ProgramsWarning);
        Assert.True(model.EnterConfirms);
        Assert.IsType<CheckVolumeRequest>(model.Request());
    }

    [Fact]
    public void Exfat_check_takes_the_volume_offline_and_warns()
    {
        var disk = new DiskBuilder(2).Vol(57 * GB, label: "STICK", letter: 'E', fs: FileSystemKind.ExFat).Build();
        var model = new CheckDialogModel(Layouts.Snapshot(disk), disk.Partitions[0]);

        Assert.True(model.TakesVolumeOffline);
        Assert.Contains("in one step", model.Body, StringComparison.Ordinal);
        Assert.Contains("STICK (E:) is unavailable", model.Body, StringComparison.Ordinal);
        Assert.Equal("Programs using STICK (E:) will lose access to it and may lose unsaved work. Close them first.", model.ProgramsWarning);
    }

    [Fact]
    public void Found_errors_offers_repair_now_or_not_now()
    {
        var disk = Data();
        var model = new CheckFoundErrorsDialogModel(Layouts.Snapshot(disk), disk.Partitions[0]);

        Assert.Equal("Windows found errors on Data (D:)", model.Title);
        Assert.Equal("Repair now", model.PrimaryText);
        Assert.Equal("Not now", model.CloseText);
        Assert.Contains("need a repair", model.NotNowMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Repair_of_a_data_volume_runs_now()
    {
        var disk = Data();
        var model = new RepairDialogModel(Layouts.Snapshot(disk), disk.Partitions[0]);

        Assert.False(model.AtRestart);
        Assert.Equal("Repair Data (D:)?", model.Title);
        Assert.Contains("unavailable while Windows repairs it", model.Body, StringComparison.Ordinal);
        Assert.NotNull(model.ProgramsWarning);
        Assert.False(Assert.IsType<RepairVolumeRequest>(model.Request()).AtRestart);
    }

    [Fact]
    public void Repair_of_the_windows_volume_is_scheduled_for_restart()
    {
        var disk = Layouts.Windows11Default();
        var model = new RepairDialogModel(Layouts.Snapshot(disk), disk.Partitions[2]);

        Assert.True(model.AtRestart);
        Assert.Equal("Repair C: at the next restart?", model.Title);
        Assert.Equal("Repair at restart", model.PrimaryText);
        Assert.Contains("can't repair C: while it's running", model.Body, StringComparison.Ordinal);
        Assert.Null(model.ProgramsWarning);
        Assert.True(Assert.IsType<RepairVolumeRequest>(model.Request()).AtRestart);
    }

    [Theory]
    [InlineData(MediaType.Ssd, BusType.Nvme, "Windows will trim Data (D:), which tells the SSD")]
    [InlineData(MediaType.Hdd, BusType.Sata, "Windows will defragment Data (D:)")]
    [InlineData(MediaType.Unknown, BusType.Virtual, "can make the virtual disk file smaller")]
    [InlineData(MediaType.Unknown, BusType.Usb, "the method that suits the drive")]
    public void Optimize_says_which_method_windows_uses(MediaType media, BusType bus, string expected)
    {
        var disk = Data(media: media, bus: bus);
        var model = new OptimizeDialogModel(Layouts.Snapshot(disk), disk.Partitions[0], disk);

        Assert.Equal("Optimize Data (D:)?", model.Title);
        Assert.Equal("Optimize", model.PrimaryText);
        Assert.Contains(expected, model.Body, StringComparison.Ordinal);
        Assert.IsType<OptimizeVolumeRequest>(model.Request());
    }

    [Fact]
    public void Hard_drive_optimize_says_it_cant_be_stopped()
    {
        var disk = Data(media: MediaType.Hdd);
        var model = new OptimizeDialogModel(Layouts.Snapshot(disk), disk.Partitions[0], disk);

        Assert.Contains("can take a long time and can't be stopped once it has started", model.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CheckOutcome.NoErrors, "No errors found on Data (D:).")]
    [InlineData(CheckOutcome.ErrorsFixed, "Errors were found on Data (D:) and fixed.")]
    public void Check_results(CheckOutcome outcome, string expected)
    {
        var disk = Data();
        var snapshot = Layouts.Snapshot(disk);
        var request = new CheckDialogModel(snapshot, disk.Partitions[0]).Request();

        Assert.Equal(expected, OperationTexts.Done(snapshot, request, new CheckResult(outcome)));
    }

    [Fact]
    public void Busy_and_done_texts()
    {
        var disk = Data(media: MediaType.Hdd);
        var windows = Layouts.Windows11Default(2);
        var snapshot = Layouts.Snapshot(disk, windows);
        var d = disk.Partitions[0];

        Assert.Equal("Checking Data (D:)", OperationTexts.Busy(snapshot, new CheckDialogModel(snapshot, d).Request()));
        Assert.Equal("Optimizing Data (D:)", OperationTexts.Busy(snapshot, new OptimizeDialogModel(snapshot, d, disk).Request()));
        Assert.Equal("Data (D:) was optimized.", OperationTexts.Done(snapshot, new OptimizeDialogModel(snapshot, d, disk).Request()));

        var repair = new RepairDialogModel(snapshot, d).Request();
        Assert.Equal("Repairing Data (D:)", OperationTexts.Busy(snapshot, repair));
        Assert.Equal("Windows repaired Data (D:).", OperationTexts.Done(snapshot, repair));

        var atRestart = new RepairDialogModel(snapshot, windows.Partitions[2]).Request();
        Assert.Equal("Scheduling a repair of C:", OperationTexts.Busy(snapshot, atRestart));
        Assert.Equal("Windows will repair C: the next time the computer restarts. Restart when it suits you.", OperationTexts.Done(snapshot, atRestart));
    }
}
