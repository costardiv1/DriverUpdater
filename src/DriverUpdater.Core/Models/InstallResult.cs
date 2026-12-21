namespace DriverUpdater.Core.Models;

public sealed record InstallResult(DriverUpdate Update, InstallOutcome Outcome, bool RebootRequired, string? Error = null);
