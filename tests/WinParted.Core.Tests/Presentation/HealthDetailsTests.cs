using System.Globalization;
using WinParted.Core.Model;
using WinParted.Core.Presentation;
using WinParted.Core.Samples;
using WinParted.Core.Selections;
using WinParted.Core.Tests.Builders;
using static WinParted.Core.Tests.Builders.DiskBuilder;

namespace WinParted.Core.Tests.Presentation;

/// <summary>Spec disk-inventory "Disk health details" and "Reading health details" (change disk-health-details).</summary>
public class HealthDetailsTests
{
    public HealthDetailsTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }

    private static Dictionary<string, string> Rows(Disk disk, ReliabilityState? state) =>
        Presenter.Details(Layouts.Snapshot(disk), Selection.OfDisk(disk.Id), state)!.Rows.ToDictionary(r => r.Label, r => r.Value);

    private static Disk Ssd() => new DiskBuilder(0) { Bus = BusType.Nvme, MediaType = MediaType.Ssd }.Vol(400 * GB, letter: 'D').Build();

    [Fact]
    public void Ssd_with_full_counters()
    {
        var rows = Rows(Ssd(), ReliabilityState.Loaded(new DiskReliability(41, 3, 1234, 0, 0)));

        Assert.Equal("Healthy", rows["Health"]);
        Assert.Equal("41 °C", rows["Temperature"]);
        Assert.Equal("97%", rows["Estimated remaining life"]);
        Assert.Equal("1,234 hours", rows["Powered on"]);
        Assert.Equal("0", rows["Uncorrected read errors"]);
        Assert.Equal("0", rows["Uncorrected write errors"]);
        Assert.DoesNotContain("Health details", rows.Keys);
    }

    [Fact]
    public void Rows_follow_the_health_row_in_order()
    {
        var disk = Ssd();
        var labels = Presenter.Details(Layouts.Snapshot(disk), Selection.OfDisk(disk.Id), ReliabilityState.Loaded(new DiskReliability(41, 3)))!
            .Rows.Select(r => r.Label).ToList();
        var health = labels.IndexOf("Health");

        Assert.Equal(["Temperature", "Estimated remaining life"], labels.Skip(health + 1).Take(2));
    }

    [Fact]
    public void Hard_drive_without_wear()
    {
        var hdd = new DiskBuilder(1) { MediaType = MediaType.Hdd }.Vol(1800 * GB, letter: 'D').Build();
        var rows = Rows(hdd, ReliabilityState.Loaded(new DiskReliability(TemperatureCelsius: 36, PowerOnHours: 21480, ReadErrorsUncorrected: 0, WriteErrorsUncorrected: 0)));

        Assert.Equal("36 °C", rows["Temperature"]);
        Assert.Equal("21,480 hours", rows["Powered on"]);
        Assert.DoesNotContain("Estimated remaining life", rows.Keys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Drive_reports_nothing(bool counterObjectExists)
    {
        var state = ReliabilityState.Loaded(counterObjectExists ? new DiskReliability() : null);

        Assert.Equal("Not reported by this drive", Rows(Ssd(), state)["Health details"]);
    }

    [Fact]
    public void Details_still_being_read()
    {
        var rows = Rows(Ssd(), ReliabilityState.Loading);

        Assert.Equal("Reading…", rows["Health details"]);
        Assert.Equal("Healthy", rows["Health"]);
        Assert.Contains("Partitions", rows.Keys);
    }

    [Fact]
    public void Details_cant_be_read()
    {
        Assert.Equal("Couldn't be read", Rows(Ssd(), ReliabilityState.Failed)["Health details"]);
    }

    [Fact]
    public void Drive_without_media_shows_no_health_details()
    {
        var slot = new DiskBuilder(6) { Bus = BusType.Usb, HasNoMedia = true, IsOffline = true }.Build();

        var rows = Rows(slot, ReliabilityState.Loading);

        Assert.DoesNotContain("Health details", rows.Keys);
        Assert.DoesNotContain("Temperature", rows.Keys);
    }

    [Fact]
    public void Healthy_disk_with_uncorrected_errors_keeps_windows_verdict()
    {
        var disk = Ssd();
        var details = Presenter.Details(Layouts.Snapshot(disk), Selection.OfDisk(disk.Id), ReliabilityState.Loaded(new DiskReliability(ReadErrorsUncorrected: 2)))!;
        var rows = details.Rows.ToDictionary(r => r.Label, r => r.Value);

        Assert.Equal("Healthy", rows["Health"]);
        Assert.Equal("2", rows["Uncorrected read errors"]);
        Assert.DoesNotContain(details.Rows, r => r.Value.Contains("warning", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void No_state_means_no_rows_and_partitions_get_none()
    {
        var disk = Ssd();
        Assert.DoesNotContain("Health details", Rows(disk, null).Keys);

        var partition = Presenter.Details(Layouts.Snapshot(disk), Selection.OfPartition(disk.Partitions[0].Id), ReliabilityState.Loading)!;
        Assert.DoesNotContain(partition.Rows, r => r.Label == "Health details");
    }

    [Theory]
    [InlineData(0, 3, MediaType.Ssd, BusType.Nvme, null, 3)]
    [InlineData(37, 0, MediaType.Ssd, BusType.Nvme, 37, 0)]
    [InlineData(0, 0, MediaType.Ssd, BusType.Virtual, null, null)]
    [InlineData(35, 0, MediaType.Hdd, BusType.Sata, 35, null)]
    [InlineData(35, 5, MediaType.Unknown, BusType.Usb, 35, null)]
    public void Placeholder_values_from_windows_are_dropped(int temperature, int wear, MediaType media, BusType bus, int? expectedTemperature, int? expectedWear)
    {
        // docs/spikes/smp-behavior.md, "Reliability counters": a VHDX reports zeros, NVMe reports only these two.
        var r = DiskReliability.FromCounters(temperature, wear, null, null, null, media, bus);

        Assert.Equal(expectedTemperature, r.TemperatureCelsius);
        Assert.Equal(expectedWear, r.WearPercent);
    }

    [Fact]
    public void Virtual_disk_placeholders_mean_nothing_reported()
    {
        Assert.False(DiskReliability.FromCounters(0, 0, null, null, null, MediaType.Ssd, BusType.Virtual).HasAnyValue);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(2, false)]
    [InlineData(4, false)]
    public async Task Sample_mode_reports_health_details_for_internal_disks_only(int number, bool reports)
    {
        var provider = new SampleStorageProvider();
        var disk = SampleStorageProvider.Snapshot().Disks.Single(d => d.Number == number);

        var r = await provider.GetReliabilityAsync(disk.Id);

        Assert.Equal(reports, r?.HasAnyValue == true);
    }
}
