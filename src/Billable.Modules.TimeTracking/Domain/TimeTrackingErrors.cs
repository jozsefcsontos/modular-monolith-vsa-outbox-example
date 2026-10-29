namespace Billable.Modules.TimeTracking.Domain;

internal static class TimeTrackingErrors
{
    public static Result ClientNotFound(Guid clientId) =>
        Result.NotFound($"TimeTracking.ClientNotFound: client '{clientId}' was not found.");

    public static Result ProjectNotFound(Guid projectId) =>
        Result.NotFound($"TimeTracking.ProjectNotFound: project '{projectId}' was not found.");

    public static Result ProjectArchived(Guid projectId) =>
        Result.Conflict($"TimeTracking.ProjectArchived: project '{projectId}' is archived.");

    public static Result EntryNotFound(Guid entryId) =>
        Result.NotFound($"TimeTracking.EntryNotFound: time entry '{entryId}' was not found.");

    public static Result EntryLocked(Guid entryId) =>
        Result.Conflict($"TimeTracking.EntryLocked: time entry '{entryId}' is reserved for or billed on an invoice and can no longer change.");

    public static Result EntryNotBillable(Guid entryId) =>
        Result.Conflict($"TimeTracking.EntryNotBillable: time entry '{entryId}' is not billable.");

    public static Result TimeCannotBeBilled(IEnumerable<Guid> entryIds) =>
        Result.Conflict($"TimeTracking.TimeCannotBeBilled: time entries are on another invoice, not billable or deleted: {string.Join(", ", entryIds)}.");

    public static Result InvalidHours =>
        Result.Invalid(new ValidationError("Hours", "Hours must be between 0.25 and 24, in quarter-hour steps.", "TimeTracking.InvalidHours", ValidationSeverity.Error));
}
