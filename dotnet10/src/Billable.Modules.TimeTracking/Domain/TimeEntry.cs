namespace Billable.Modules.TimeTracking.Domain;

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

    public static Result<TimeEntry> Log(Project project, DateOnly date, decimal hours, string description, bool isBillable)
    {
        if (project.IsArchived)
        {
            return TimeTrackingErrors.ProjectArchived(project.Id);
        }

        var hoursCheck = ValidateHours(hours);
        if (!hoursCheck.IsSuccess)
        {
            return hoursCheck;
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

    public Result Change(DateOnly date, decimal hours, string description, bool isBillable)
    {
        if (IsLocked)
        {
            return TimeTrackingErrors.EntryLocked(Id);
        }

        var hoursCheck = ValidateHours(hours);
        if (!hoursCheck.IsSuccess)
        {
            return hoursCheck;
        }

        Date = date;
        Hours = hours;
        Description = description;
        IsBillable = isBillable;
        return Result.Success();
    }

    public Result EnsureCanBeDeleted() =>
        IsLocked ? TimeTrackingErrors.EntryLocked(Id) : Result.Success();

    /// <summary>Idempotent: billing the same invoice twice is a no-op.</summary>
    public Result MarkBilled(Guid invoiceId)
    {
        if (InvoiceId == invoiceId)
        {
            return Result.Success();
        }

        if (IsLocked)
        {
            return TimeTrackingErrors.EntryLocked(Id);
        }

        if (!IsBillable)
        {
            return TimeTrackingErrors.EntryNotBillable(Id);
        }

        InvoiceId = invoiceId;
        return Result.Success();
    }

    public void ReleaseFrom(Guid invoiceId)
    {
        if (InvoiceId == invoiceId)
        {
            InvoiceId = null;
        }
    }

    private static Result ValidateHours(decimal hours) =>
        hours is <= 0 or > MaxHoursPerEntry || hours % Increment != 0
            ? TimeTrackingErrors.InvalidHours
            : Result.Success();
}
