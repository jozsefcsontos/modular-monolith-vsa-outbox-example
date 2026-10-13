namespace Billable.Modules.TimeTracking.Domain;

public union LogTimeOutcome(TimeEntry, ProjectArchived, InvalidHours);

public union ChangeTimeEntryRejection(TimeEntryLocked, InvalidHours);

public union MarkBilledRejection(TimeEntryLocked, TimeEntryNotBillable);

/// <summary>
/// A block of work. Editable while unbilled; locked once it appears on an issued invoice.
/// </summary>
public sealed class TimeEntry : Entity
{
    private const decimal MaxHoursPerEntry = 24m;
    private const decimal Increment = 0.25m;

    private TimeEntry()
    {
    }

    public Guid ProjectId { get; private set; }

    /// <summary>Copied from the project so invoicing can query a client's time directly.</summary>
    public Guid ClientId { get; private set; }

    public DateOnly Date { get; private set; }

    public decimal Hours { get; private set; }

    public string Description { get; private set; } = null!;

    public bool IsBillable { get; private set; }

    /// <summary>The issued invoice this entry is billed on, if any.</summary>
    public Guid? InvoiceId { get; private set; }

    public bool IsLocked => InvoiceId is not null;

    public static LogTimeOutcome Log(Project project, DateOnly date, decimal hours, string description, bool isBillable)
    {
        if (project.IsArchived)
        {
            return new ProjectArchived(project.Id);
        }

        if (CheckHours(hours) is { } invalid)
        {
            return invalid;
        }

        return new TimeEntry
        {
            Id = Guid.CreateVersion7(),
            ProjectId = project.Id,
            ClientId = project.ClientId,
            Date = date,
            Hours = hours,
            Description = description,
            IsBillable = isBillable,
        };
    }

    // State changes return null when they succeed, or the reason they were rejected.

    public ChangeTimeEntryRejection? Change(DateOnly date, decimal hours, string description, bool isBillable)
    {
        if (IsLocked)
        {
            return new TimeEntryLocked(Id);
        }

        if (CheckHours(hours) is { } invalid)
        {
            return invalid;
        }

        Date = date;
        Hours = hours;
        Description = description;
        IsBillable = isBillable;
        return null;
    }

    public TimeEntryLocked? EnsureCanBeDeleted() =>
        IsLocked ? new TimeEntryLocked(Id) : null;

    /// <summary>Idempotent: billing the same invoice twice is a no-op.</summary>
    public MarkBilledRejection? MarkBilled(Guid invoiceId)
    {
        if (InvoiceId == invoiceId)
        {
            return null;
        }

        if (IsLocked)
        {
            return new TimeEntryLocked(Id);
        }

        if (!IsBillable)
        {
            return new TimeEntryNotBillable(Id);
        }

        InvoiceId = invoiceId;
        return null;
    }

    public void ReleaseFrom(Guid invoiceId)
    {
        if (InvoiceId == invoiceId)
        {
            InvoiceId = null;
        }
    }

    private static InvalidHours? CheckHours(decimal hours) =>
        hours is <= 0 or > MaxHoursPerEntry || hours % Increment != 0
            ? new InvalidHours(hours)
            : null;
}
