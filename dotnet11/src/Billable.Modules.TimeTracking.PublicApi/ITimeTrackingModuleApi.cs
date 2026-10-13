namespace Billable.Modules.TimeTracking.PublicApi;

public interface ITimeTrackingModuleApi
{
    /// <summary>Billable, not yet invoiced time of a client in a period (inclusive).</summary>
    Task<IReadOnlyList<UnbilledTimeEntry>> GetUnbilledTimeAsync(
        Guid clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>Returns those of the given entries that are already billed on a different invoice.</summary>
    Task<IReadOnlyList<Guid>> GetBilledElsewhereAsync(
        IReadOnlyCollection<Guid> timeEntryIds, Guid invoiceId, CancellationToken cancellationToken = default);
}

public sealed record UnbilledTimeEntry(
    Guid TimeEntryId,
    string ProjectName,
    DateOnly Date,
    decimal Hours,
    string Description);
