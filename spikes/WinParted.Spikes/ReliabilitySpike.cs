using System.Diagnostics;
using Microsoft.Management.Infrastructure;

namespace WinParted.Spikes;

/// <summary>
/// disk-health-details, task 1.1: what <c>MSFT_PhysicalDisk.GetReliabilityCounter</c> returns for
/// each disk on this PC and for a virtual disk, how long it takes, and whether it works for an
/// offline disk. The real disks are only read; the one change is a temporary VHDX of its own.
/// </summary>
internal static class ReliabilitySpike
{
    public static void Run(Smp smp)
    {
        SpikeVhd.Section("Physical disks (read only)", () => PhysicalDisks(smp));
        SpikeVhd.Section("Virtual disk, online and offline", () => VirtualDisk(smp));
        Log.Section("Compare by hand");
        Log.Line("Open Settings > System > Storage > Advanced storage settings > Disks & volumes > (disk) > Properties.");
        Log.Line("Note 'Estimated remaining life', 'Temperature' and 'Available spare' there and tell Claude, so Wear can be matched.");
    }

    private static void PhysicalDisks(Smp smp)
    {
        Log.Section("MSFT_Disk (number, serial) for matching");
        foreach (var d in smp.Query("SELECT * FROM MSFT_Disk"))
        {
            Log.Line($"    Disk Number={Smp.Prop(d, "Number")} BusType={Smp.Prop(d, "BusType")} IsOffline={Smp.Prop(d, "IsOffline")} Health={Smp.Prop(d, "HealthStatus")} Serial={Log.Format(Smp.Prop(d, "SerialNumber"))} Name={Log.Format(Smp.Prop(d, "FriendlyName"))}");
        }

        foreach (var pd in smp.Query("SELECT * FROM MSFT_PhysicalDisk"))
        {
            Read(smp, pd);
        }

        Log.Section("All MSFT_StorageReliabilityCounter instances (direct query)");
        var sw = Stopwatch.StartNew();
        var all = smp.Query("SELECT * FROM MSFT_StorageReliabilityCounter");
        Log.Line($"    {all.Count} instance(s), {sw.ElapsedMilliseconds} ms");
        foreach (var c in all)
        {
            Log.Line($"    DeviceId={Log.Format(Smp.Prop(c, "DeviceId"))} ObjectId={Log.Format(Smp.Prop(c, "ObjectId"))}");
        }
    }

    private static void VirtualDisk(Smp smp)
    {
        using var vhd = SpikeVhd.Create(smp, "reliability", 256);
        var number = Smp.Prop(vhd.Disk(), "Number")?.ToString();
        Log.Line($"Spike VHDX is disk {number}.");
        Read(smp, PhysicalDisk(smp, number));

        Log.Line("-- Offline");
        smp.Call(vhd.Disk(), "Offline");
        Read(smp, PhysicalDisk(smp, number));
        smp.Call(vhd.Disk(), "Online");
    }

    private static CimInstance? PhysicalDisk(Smp smp, string? number) =>
        smp.Query("SELECT * FROM MSFT_PhysicalDisk").FirstOrDefault(p => (string?)Smp.Prop(p, "DeviceId") == number);

    /// <summary>Reads the counters twice (cold, then warm) and logs every property.</summary>
    private static void Read(Smp smp, CimInstance? pd)
    {
        if (pd is null)
        {
            Log.Line("    No MSFT_PhysicalDisk with that DeviceId.");
            return;
        }

        Log.Section($"PhysicalDisk DeviceId={Log.Format(Smp.Prop(pd, "DeviceId"))} {Log.Format(Smp.Prop(pd, "FriendlyName"))}");
        Log.Line($"    BusType={Smp.Prop(pd, "BusType")} MediaType={Smp.Prop(pd, "MediaType")} HealthStatus={Smp.Prop(pd, "HealthStatus")} OperationalStatus={Log.Format(Smp.Prop(pd, "OperationalStatus"))} Serial={Log.Format(Smp.Prop(pd, "SerialNumber"))}");
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            // MSFT_PhysicalDisk has no GetReliabilityCounter method (first run: "not found");
            // Get-StorageReliabilityCounter follows this association instead.
            var sw = Stopwatch.StartNew();
            try
            {
                var counters = smp.Session.EnumerateAssociatedInstances(
                    Smp.Ns, pd, "MSFT_PhysicalDiskToStorageReliabilityCounter", "MSFT_StorageReliabilityCounter", null, null).ToList();
                Log.Line($"    attempt {attempt}: {counters.Count} counter object(s), {sw.ElapsedMilliseconds} ms");
                if (attempt == 1)
                {
                    foreach (var counter in counters)
                    {
                        Log.Instance(counter, "MSFT_StorageReliabilityCounter");
                    }
                }
            }
            catch (CimException ex)
            {
                Smp.LogCimException($"    attempt {attempt}: associators ({sw.ElapsedMilliseconds} ms)", ex);
            }
        }
    }
}
