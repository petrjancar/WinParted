using WinParted.Core.Model;

namespace WinParted.Core.Operations;

/// <summary>What an operation found, beyond success or failure (change volume-maintenance, design D4).</summary>
public abstract record OperationOutput;

public enum CheckOutcome
{
    NoErrors,

    /// <summary>Windows found errors and fixed all of them.</summary>
    ErrorsFixed,

    /// <summary>Errors are left that Windows can fix only with the volume offline: offer a repair.</summary>
    ErrorsNeedRepair,
}

/// <summary>The result of Check for errors.</summary>
public sealed record CheckResult(CheckOutcome Outcome) : OperationOutput
{
    /// <summary>
    /// Interprets <c>MSFT_Volume.Repair(Scan)</c> on NTFS (design D1, spike): <c>Output</c> 0 means no
    /// errors, bit 8 means an offline repair is needed (13 = "must be fixed offline"), any other value
    /// means errors were fixed online (5). A volume that is still dirty afterwards needs a repair in
    /// any case, which backs up the undocumented bits.
    /// </summary>
    public static CheckOutcome FromScan(uint? output, bool dirtyAfterwards)
    {
        var value = output ?? 0;
        if (dirtyAfterwards || (value & 8) != 0)
        {
            return CheckOutcome.ErrorsNeedRepair;
        }

        return value == 0 ? CheckOutcome.NoErrors : CheckOutcome.ErrorsFixed;
    }

    /// <summary><c>MSFT_Volume.Repair(OfflineScanAndFix)</c>, the FAT32/exFAT check: 0 means no errors, anything else that they were fixed.</summary>
    public static CheckOutcome FromOfflineFix(uint? output) => (output ?? 0) == 0 ? CheckOutcome.NoErrors : CheckOutcome.ErrorsFixed;

    /// <summary>
    /// File systems whose check is <c>OfflineScanAndFix</c>, which takes the volume offline
    /// (spike: Scan and SpotFix do nothing on FAT).
    /// </summary>
    public static bool CheckTakesVolumeOffline(FileSystemKind fileSystem) => fileSystem != FileSystemKind.Ntfs;
}
