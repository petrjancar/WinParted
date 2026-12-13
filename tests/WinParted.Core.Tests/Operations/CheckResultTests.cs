using WinParted.Core.Model;
using WinParted.Core.Operations;

namespace WinParted.Core.Tests.Operations;

/// <summary>Change volume-maintenance, design D1: reading Windows' check results (values from the spike).</summary>
public class CheckResultTests
{
    [Theory]
    [InlineData(0u, false, CheckOutcome.NoErrors)]
    [InlineData(null, false, CheckOutcome.NoErrors)]
    [InlineData(5u, false, CheckOutcome.ErrorsFixed)]
    [InlineData(13u, false, CheckOutcome.ErrorsNeedRepair)]
    [InlineData(8u, false, CheckOutcome.ErrorsNeedRepair)]
    [InlineData(1u, false, CheckOutcome.ErrorsFixed)]
    [InlineData(0u, true, CheckOutcome.ErrorsNeedRepair)]
    [InlineData(5u, true, CheckOutcome.ErrorsNeedRepair)]
    public void Ntfs_scan(uint? output, bool dirty, CheckOutcome expected) =>
        Assert.Equal(expected, CheckResult.FromScan(output, dirty));

    [Theory]
    [InlineData(0u, CheckOutcome.NoErrors)]
    [InlineData(null, CheckOutcome.NoErrors)]
    [InlineData(1u, CheckOutcome.ErrorsFixed)]
    [InlineData(5u, CheckOutcome.ErrorsFixed)]
    public void Fat_offline_scan_and_fix(uint? output, CheckOutcome expected) =>
        Assert.Equal(expected, CheckResult.FromOfflineFix(output));

    [Theory]
    [InlineData(FileSystemKind.Ntfs, false)]
    [InlineData(FileSystemKind.Fat32, true)]
    [InlineData(FileSystemKind.ExFat, true)]
    public void Only_ntfs_is_checked_online(FileSystemKind fs, bool offline) =>
        Assert.Equal(offline, CheckResult.CheckTakesVolumeOffline(fs));

    [Fact]
    public void Windows_and_pagefile_volumes_are_repaired_at_restart()
    {
        var id = new VolumeId("v");
        Assert.True(RepairVolumeRequest.NeedsRestart(new Volume { Id = id, IsWindowsVolume = true }));
        Assert.True(RepairVolumeRequest.NeedsRestart(new Volume { Id = id, HasPagefileOrDump = true }));
        Assert.True(RepairVolumeRequest.NeedsRestart(new Volume { Id = id, HasPagefileOrDump = null }));
        Assert.False(RepairVolumeRequest.NeedsRestart(new Volume { Id = id }));
    }
}
