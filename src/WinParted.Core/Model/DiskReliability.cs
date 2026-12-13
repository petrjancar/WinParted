namespace WinParted.Core.Model;

/// <summary>
/// Health counters Windows reports for a disk (<c>MSFT_StorageReliabilityCounter</c>). Every value is
/// null when the drive doesn't report it; NVMe drives report only temperature and wear (change
/// disk-health-details, D2).
/// </summary>
/// <param name="WearPercent">Percentage of the drive's rated life used (SSDs only).</param>
public sealed record DiskReliability(
    int? TemperatureCelsius = null,
    int? WearPercent = null,
    ulong? PowerOnHours = null,
    ulong? ReadErrorsUncorrected = null,
    ulong? WriteErrorsUncorrected = null)
{
    public bool HasAnyValue =>
        TemperatureCelsius is not null || WearPercent is not null || PowerOnHours is not null
        || ReadErrorsUncorrected is not null || WriteErrorsUncorrected is not null;

    /// <summary>
    /// Applies the placeholder rules from the spike: temperature 0 isn't a reading, and wear means
    /// something only for a real SSD (a virtual disk reports 0, a hard drive has none).
    /// </summary>
    public static DiskReliability FromCounters(
        int? temperature, int? wear, ulong? powerOnHours, ulong? readErrorsUncorrected, ulong? writeErrorsUncorrected,
        MediaType media, BusType bus) =>
        new(
            temperature is > 0 ? temperature : null,
            media == MediaType.Ssd && bus != BusType.Virtual && wear is >= 0 and <= 100 ? wear : null,
            powerOnHours,
            readErrorsUncorrected,
            writeErrorsUncorrected);
}

/// <summary>Where reading a disk's health details stands (change disk-health-details, D5).</summary>
public abstract record ReliabilityState
{
    public static readonly ReliabilityState Loading = new LoadingState();

    public static readonly ReliabilityState Failed = new FailedState();

    public static ReliabilityState Loaded(DiskReliability? reliability) => new LoadedState(reliability);

    public sealed record LoadingState : ReliabilityState;

    public sealed record FailedState : ReliabilityState;

    /// <param name="Reliability">Null when Windows returned no counters for the disk.</param>
    public sealed record LoadedState(DiskReliability? Reliability) : ReliabilityState;
}
