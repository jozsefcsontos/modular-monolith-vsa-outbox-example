namespace Billable.Modules.TimeTracking.Domain;

/// <summary>
/// A block of work. Editable while unbilled; locked once an invoice reserves it.
/// </summary>
/// <remarks>
/// Billing has two steps, because Invoicing reserves the time before it issues, in its own transaction:
/// <list type="bullet">
/// <item><b>Reserved</b>: <see cref="InvoiceId"/> and <see cref="ReservedUntil"/> set. Confirmed when the invoice is
/// issued, released when the reservation expires and the invoice was not issued.</item>
/// <item><b>Billed</b>: <see cref="InvoiceId"/> set, <see cref="ReservedUntil"/> null.</item>
/// </list>
/// </remarks>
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

    /// <summary>The invoice this entry is reserved for or billed on, if any.</summary>
    public Guid? InvoiceId { get; private set; }

    /// <summary>Set while the entry is only reserved: the invoice has not been confirmed as issued yet.</summary>
    public DateTimeOffset? ReservedUntil { get; private set; }

    public bool IsLocked => InvoiceId is not null;

    public bool IsReserved => InvoiceId is not null && ReservedUntil is not null;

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

    /// <summary>
    /// Reserves the entry for an invoice until <paramref name="until"/>. Idempotent for the same invoice: a pending
    /// reservation is extended (issuing again after a failure), a confirmed one stays as it is.
    /// </summary>
    public Result Reserve(Guid invoiceId, DateTimeOffset until)
    {
        if (InvoiceId == invoiceId)
        {
            if (ReservedUntil is not null)
            {
                ReservedUntil = until;
            }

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
        ReservedUntil = until;
        return Result.Success();
    }

    /// <summary>
    /// The invoice was issued: the reservation becomes final. Only an entry still reserved for this invoice is
    /// confirmed. A released entry is not taken again: the release may have come from a later void.
    /// </summary>
    /// <returns><c>false</c> if the entry is no longer reserved for the invoice.</returns>
    public bool ConfirmBilled(Guid invoiceId)
    {
        if (InvoiceId != invoiceId)
        {
            return false;
        }

        ReservedUntil = null;
        return true;
    }

    /// <summary>Makes the entry billable again, whether it was reserved for or billed on the invoice.</summary>
    public void ReleaseFrom(Guid invoiceId)
    {
        if (InvoiceId == invoiceId)
        {
            InvoiceId = null;
            ReservedUntil = null;
        }
    }

    private static Result ValidateHours(decimal hours) =>
        hours is <= 0 or > MaxHoursPerEntry || hours % Increment != 0
            ? TimeTrackingErrors.InvalidHours
            : Result.Success();
}
