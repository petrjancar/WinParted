using Microsoft.Management.Infrastructure;
using Microsoft.Management.Infrastructure.Options;
using WinParted.Core.Model;
using WinParted.Storage.Cim;

namespace WinParted.Storage;

/// <summary>
/// Reads a disk's <c>MSFT_StorageReliabilityCounter</c> (change disk-health-details, D2 and D4). There's
/// no method for it on <c>MSFT_PhysicalDisk</c>; the counters are an associated instance, as
/// <c>Get-StorageReliabilityCounter</c> reads them (docs/spikes/smp-behavior.md).
/// </summary>
internal static class ReliabilityReader
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static DiskReliability? Read(Smp smp, CimInstance disk)
    {
        var number = Smp.Prop(disk, "Number") is { } n ? Convert.ToUInt32(n, System.Globalization.CultureInfo.InvariantCulture).ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        var serial = Smp.Str(disk, "SerialNumber")?.Trim();
        var physical = smp.Query("MSFT_PhysicalDisk").FirstOrDefault(pd =>
            Smp.Str(pd, "DeviceId") == number
            && (string.IsNullOrWhiteSpace(serial) || string.IsNullOrWhiteSpace(Smp.Str(pd, "SerialNumber"))
                || string.Equals(Smp.Str(pd, "SerialNumber")!.Trim(), serial, StringComparison.OrdinalIgnoreCase)));
        if (physical is null)
        {
            return null;
        }

        using var options = new CimOperationOptions { Timeout = Timeout };
        var counter = smp.Session.EnumerateAssociatedInstances(
                Smp.StorageNamespace, physical, "MSFT_PhysicalDiskToStorageReliabilityCounter", "MSFT_StorageReliabilityCounter", null, null, options)
            .FirstOrDefault();
        if (counter is null)
        {
            return null;
        }

        var bus = SnapshotReader.MapBus(Smp.U16(disk, "BusType"));
        var media = SystemFacts.MapMediaType(Smp.U16(physical, "MediaType"));
        var reliability = DiskReliability.FromCounters(
            Int(counter, "Temperature"),
            Int(counter, "Wear"),
            ULong(counter, "PowerOnHours"),
            ULong(counter, "ReadErrorsUncorrected"),
            ULong(counter, "WriteErrorsUncorrected"),
            media,
            bus);
        return reliability.HasAnyValue ? reliability : null;
    }

    private static int? Int(CimInstance i, string name) =>
        Smp.Prop(i, name) is { } v ? Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    private static ulong? ULong(CimInstance i, string name) =>
        Smp.Prop(i, name) is { } v ? Convert.ToUInt64(v, System.Globalization.CultureInfo.InvariantCulture) : null;
}
