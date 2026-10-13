namespace Billable.Modules.TimeTracking.Domain;

public sealed record ClientNotFound(Guid ClientId)
    : Error("TimeTracking.ClientNotFound", $"Client '{ClientId}' was not found.");

public sealed record ProjectNotFound(Guid ProjectId)
    : Error("TimeTracking.ProjectNotFound", $"Project '{ProjectId}' was not found.");

public sealed record ProjectArchived(Guid ProjectId)
    : Error("TimeTracking.ProjectArchived", $"Project '{ProjectId}' is archived.");

public sealed record TimeEntryNotFound(Guid TimeEntryId)
    : Error("TimeTracking.EntryNotFound", $"Time entry '{TimeEntryId}' was not found.");

public sealed record TimeEntryLocked(Guid TimeEntryId)
    : Error("TimeTracking.EntryLocked", $"Time entry '{TimeEntryId}' is billed and can no longer change.");

public sealed record TimeEntryNotBillable(Guid TimeEntryId)
    : Error("TimeTracking.EntryNotBillable", $"Time entry '{TimeEntryId}' is not billable.");

public sealed record InvalidHours(decimal Hours)
    : Error("TimeTracking.InvalidHours", $"{Hours} h is invalid: hours must be between 0.25 and 24, in quarter-hour steps.");
